using System.Globalization;
using Microsoft.EntityFrameworkCore;
using xOpti.Application.Reporting;
using xOpti.Domain.Values;
using xOpti.Infrastructure.Persistence;
using xOpti.Infrastructure.Persistence.Entities;

namespace xOpti.Infrastructure.Repositories;

/// <summary>
/// Builds the legacy Report &gt; Inventory &gt; Inventory Ledger: a parent row
/// per SKU with the transaction movements and running on-hand balance as
/// expandable children. The on-hand and sale-order figures are current values;
/// movements come from the migrated transaction tables.
/// </summary>
public sealed class EfInventoryLedgerStore(XOptiDbContext context) : IInventoryLedgerStore
{
    private const string OnOrderJoin = """
        LEFT JOIN (
            SELECT d.sku, SUM(d.qty)::int AS qty
            FROM public.tx_details AS d
            JOIN public.tx_header AS h
              ON h.tx_type = d.tx_type AND h.tx_number = d.tx_number
            WHERE h.tx_type = 'SA' AND h.status IN ('0', '1')
            GROUP BY d.sku
        ) AS o ON o.sku = i.sku
        """;

    private const string FromClause = """
        FROM public.inventory AS i
        LEFT JOIN public.department AS dep ON dep.department_code = i.department_code
        LEFT JOIN public.class AS cl
          ON cl.department = i.department_code AND cl.class_code = i.class_code
        LEFT JOIN public.category AS cat
          ON cat.department_code = i.department_code
         AND cat.class_code = i.class_code
         AND cat.category_code = i.category_code
        LEFT JOIN public.brand AS b ON b.brand_code = i.brand_code
        LEFT JOIN public.supplier AS sup ON sup.supplier_code = i.supplier_code
        LEFT JOIN public.material AS mat ON mat.material_code = i.material_code
        """;

    private const string SelectClause = """
        SELECT i.sku AS "sku",
               COALESCE(dep.department_name, i.department_code) AS "department_name",
               COALESCE(cl.class_name, i.class_code) AS "class_name",
               COALESCE(cat.category_name, i.category_code) AS "category_name",
               COALESCE(sup.supplier_name, i.supplier_code) AS "supplier_name",
               COALESCE(b.brand_description, i.brand_code) AS "brand_description",
               i.model AS "model",
               i.color AS "color",
               i.size AS "size",
               COALESCE(mat.material_description, i.material_code) AS "material_description",
               i.description AS "description",
               i.qty_total_on_hand AS "qty_on_hand",
               i.average_cost AS "average_cost",
               i.re_order_level AS "reorder_level",
               i.re_order_qty AS "reorder_qty",
               COALESCE(o.qty, 0) AS "sale_order_qty",
               i.qty_holded AS "hold_qty",
               i.date_last_issued AS "last_issued",
               i.date_last_received AS "last_received"
        """;

    public async Task<InventoryLedgerPageDto> QueryAsync(
        string? department,
        string? classCode,
        string? category,
        bool excludeZero,
        string? lastReceivedBefore,
        int page,
        int pageSize,
        string? sortBy,
        string? sortDirection,
        CancellationToken cancellationToken)
    {
        var (where, filters) = BuildWhere(
            department, classCode, category, excludeZero, lastReceivedBefore);
        var countSql = $"SELECT COUNT(*) AS \"Value\"\nFROM public.inventory AS i\n{where}";
        var total = await context.Database
            .SqlQueryRaw<int>(countSql, filters)
            .SingleAsync(cancellationToken);

        var direction = string.Equals(sortDirection, "desc", StringComparison.OrdinalIgnoreCase)
            ? "DESC" : "ASC";
        var orderColumn = SortColumn(sortBy);
        var rowsSql = SelectClause + "\n" + FromClause + "\n" + OnOrderJoin + "\n" + where + "\n"
            + $"ORDER BY {orderColumn} {direction}, i.sku ASC\n"
            + $"LIMIT {{{filters.Length}}} OFFSET {{{filters.Length + 1}}}";
        var parameters = filters.Concat<object>(new object[] { pageSize, (page - 1) * pageSize }).ToArray();
        var rows = await context.Database
            .SqlQueryRaw<LedgerRow>(rowsSql, parameters)
            .ToListAsync(cancellationToken);

        return new InventoryLedgerPageDto(rows.Select(Map).ToList(), total);
    }

    public async Task<IReadOnlyList<(InventoryLedgerRowDto Parent, IReadOnlyList<InventoryLedgerLineDto> Lines)>>
        QueryWithLinesAsync(
            string? department,
            string? classCode,
            string? category,
            bool excludeZero,
            string? lastReceivedBefore,
            string? sortBy,
            string? sortDirection,
            int maxSkus,
            CancellationToken cancellationToken)
    {
        var (where, filters) = BuildWhere(
            department, classCode, category, excludeZero, lastReceivedBefore);
        var direction = string.Equals(sortDirection, "desc", StringComparison.OrdinalIgnoreCase)
            ? "DESC" : "ASC";
        var rowsSql = SelectClause + "\n" + FromClause + "\n" + OnOrderJoin + "\n" + where + "\n"
            + $"ORDER BY {SortColumn(sortBy)} {direction}, i.sku ASC\n"
            + $"LIMIT {{{filters.Length}}}";
        var rows = (await context.Database
                .SqlQueryRaw<LedgerRow>(rowsSql,
                    filters.Concat<object>(new object[] { maxSkus }).ToArray())
                .ToListAsync(cancellationToken))
            .Select(Map)
            .ToList();

        var lineMap = await BuildLinesAsync(
            rows.Select(row => row.Sku).ToList(), cancellationToken);
        var result = new List<(InventoryLedgerRowDto, IReadOnlyList<InventoryLedgerLineDto>)>();
        foreach (var row in rows)
        {
            result.Add((row, lineMap.TryGetValue(row.Sku, out var lines)
                ? lines
                : Array.Empty<InventoryLedgerLineDto>()));
        }

        return result;
    }

    public async Task<InventoryLedgerDetailDto?> GetLinesAsync(
        string sku, CancellationToken cancellationToken)
    {
        var row = await context.Database
            .SqlQueryRaw<LedgerRow>(SelectClause + "\n" + FromClause + "\n" + OnOrderJoin
                + $"\nWHERE i.sku = {{0}}", sku)
            .SingleOrDefaultAsync(cancellationToken);
        return row is null ? null : new InventoryLedgerDetailDto(row.Sku, await BuildLinesAsync(sku, cancellationToken));
    }

    private static (string Where, object[] Values) BuildWhere(
        string? department, string? classCode, string? category,
        bool excludeZero, string? lastReceivedBefore)
    {
        var values = new List<object>();
        var conditions = new List<string>();

        void Equal(string column, string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return;
            values.Add(value.Trim());
            conditions.Add($"{column} = {{{values.Count - 1}}}");
        }

        Equal("i.department_code", department);
        Equal("i.class_code", classCode);
        Equal("i.category_code", category);

        if (excludeZero)
        {
            values.Add(0);
            conditions.Add($"i.qty_total_on_hand <> {{{values.Count - 1}}}");
        }

        if (!string.IsNullOrWhiteSpace(lastReceivedBefore)
            && DateTime.TryParseExact(lastReceivedBefore, "yyyy-MM-dd",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var received))
        {
            values.Add(DateTime.SpecifyKind(received.Date, DateTimeKind.Utc));
            conditions.Add($"i.date_last_received <= {{{values.Count - 1}}}");
        }

        return (conditions.Count == 0
            ? string.Empty
            : "WHERE " + string.Join("\n  AND ", conditions), values.ToArray());
    }

    private static string SortColumn(string? sortBy) => (sortBy ?? "sku").ToLowerInvariant() switch
    {
        "department" or "departmentname" => "COALESCE(dep.department_name, i.department_code)",
        "class" or "classname" => "COALESCE(cl.class_name, i.class_code)",
        "category" or "categoryname" => "COALESCE(cat.category_name, i.category_code)",
        "supplier" or "suppliername" => "COALESCE(sup.supplier_name, i.supplier_code)",
        "brand" or "branddescription" => "COALESCE(b.brand_description, i.brand_code)",
        "model" => "i.model",
        "qtyonhand" => "i.qty_total_on_hand",
        "averagecost" => "i.average_cost",
        "lastissued" => "i.date_last_issued",
        "lastreceived" => "i.date_last_received",
        _ => "i.sku",
    };

    private static InventoryLedgerRowDto Map(LedgerRow row) => new(
        row.Sku,
        row.DepartmentName,
        row.ClassName,
        row.CategoryName,
        row.SupplierName,
        row.BrandDescription,
        row.Model,
        row.Color,
        row.Size,
        row.MaterialDescription,
        row.Description,
        row.QtyOnHand,
        row.AverageCost,
        decimal.Round(row.AverageCost * row.QtyOnHand, 2),
        row.ReorderLevel,
        row.ReorderQty,
        row.SaleOrderQty,
        row.HoldQty,
        FormatDate(row.LastIssued),
        FormatDate(row.LastReceived));

    private static string? FormatDate(DateTime? value) =>
        value?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public async Task<InventoryLedgerSelectionNamesDto> GetSelectionNamesAsync(
        string? department, string? classCode, string? category,
        CancellationToken cancellationToken)
    {
        var departmentName = string.IsNullOrWhiteSpace(department)
            ? null
            : await context.Departments.AsNoTracking()
                .Where(row => row.DepartmentCode == department.Trim())
                .Select(row => row.DepartmentName)
                .FirstOrDefaultAsync(cancellationToken);

        string? className = null;
        if (!string.IsNullOrWhiteSpace(classCode))
        {
            var code = classCode.Trim();
            className = await context.Classes.AsNoTracking()
                .Where(row => row.ClassCode == code
                    && (department == null || row.Department == department.Trim()))
                .Select(row => row.ClassName)
                .FirstOrDefaultAsync(cancellationToken);
        }

        string? categoryName = null;
        if (!string.IsNullOrWhiteSpace(category))
        {
            var code = category.Trim();
            categoryName = await context.Categories.AsNoTracking()
                .Where(row => row.CategoryCode == code
                    && (department == null || row.DepartmentCode == department.Trim())
                    && (classCode == null || row.ClassCode == classCode.Trim()))
                .Select(row => row.CategoryName)
                .FirstOrDefaultAsync(cancellationToken);
        }

        return new InventoryLedgerSelectionNamesDto(departmentName, className, categoryName);
    }

    private async Task<IReadOnlyList<InventoryLedgerLineDto>> BuildLinesAsync(
        string sku, CancellationToken cancellationToken)
    {
        var result = await BuildLinesAsync(new[] { sku }, cancellationToken);
        return result.TryGetValue(sku, out var lines)
            ? lines
            : Array.Empty<InventoryLedgerLineDto>();
    }

    /// <summary>
    /// Loads all movements for a set of SKUs in two queries rather than one
    /// query per SKU, which is essential for the whole-result PDF export.
    /// </summary>
    private async Task<IReadOnlyDictionary<string, IReadOnlyList<InventoryLedgerLineDto>>> BuildLinesAsync(
        IReadOnlyCollection<string> skus, CancellationToken cancellationToken)
    {
        if (skus.Count == 0) return new Dictionary<string, IReadOnlyList<InventoryLedgerLineDto>>();

        var skuSet = skus.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var inventories = await context.InventoryItems.AsNoTracking()
            .Where(row => skuSet.Contains(row.Sku))
            .ToListAsync(cancellationToken);
        var movements = await (from detail in context.TxDetails.AsNoTracking()
                               join header in context.TxHeaders.AsNoTracking()
                                   on new { detail.TxType, detail.TxNumber }
                                   equals new { header.TxType, header.TxNumber } into headers
                               from header in headers.DefaultIfEmpty()
                               where skuSet.Contains(detail.Sku)
                                     && detail.TxType != TransactionType.SalesOrder
                               orderby detail.Sku, detail.DateOfEntry, detail.RowNo, detail.TxNumber
                               select new LedgerMovement(
                                   detail.Sku, detail.DateOfEntry, detail.TxType, detail.TxNumber,
                                   header == null ? null : header.RefNumber, detail.Qty,
                                   detail.UnitAmount.Amount, detail.UnitCost.Amount,
                                   detail.MarkDownAmount.Amount))
            .ToListAsync(cancellationToken);
        var bySku = movements.GroupBy(movement => movement.Sku)
            .ToDictionary(group => group.Key, group => group.ToList(), StringComparer.OrdinalIgnoreCase);

        return inventories.ToDictionary(
            row => row.Sku,
            row => BuildLines(row, bySku.TryGetValue(row.Sku, out var lines)
                ? lines
                : new List<LedgerMovement>()),
            StringComparer.OrdinalIgnoreCase);
    }

    private static IReadOnlyList<InventoryLedgerLineDto> BuildLines(
        Inventory inventory, IReadOnlyList<LedgerMovement> movements)
    {
        // Mirrors the legacy GetTransQty/GetTransCost formulas. The displayed
        // quantity is the signed on-hand movement; net cost is the purchase
        // cost for receiving/adjustment types and the invoice unit amount
        // otherwise, both net of markdown.
        var lines = movements.Select(movement =>
        {
            var quantity = TransactionQty(movement.TxType, movement.Qty);
            var cost = TransactionCost(movement.TxType, movement.UnitAmount, movement.UnitCost,
                movement.Markdown);
            return (Movement: movement, Quantity: quantity,
                Amount: decimal.Round(Math.Abs(cost) * quantity, 2));
        }).ToList();

        // Opening balance makes the running on-hand column end at the current
        // quantity/value, even when legacy movements do not tie exactly.
        var openingQty = inventory.QtyTotalOnHand - lines.Sum(line => line.Quantity);
        var currentValue = inventory.AverageCost.Amount * inventory.QtyTotalOnHand;
        var openingAmount = decimal.Round(currentValue - lines.Sum(line => line.Amount), 2);
        var openingAverage = openingQty == 0
            ? 0m
            : decimal.Round(Math.Abs(openingAmount) / Math.Abs(openingQty), 2);

        var result = new List<InventoryLedgerLineDto>
        {
            new(string.Empty, "B/F Balance", string.Empty, null,
                openingQty, openingAverage, openingAmount,
                openingQty, openingAverage, openingAmount),
        };

        var runningQty = openingQty;
        var runningAmount = openingAmount;
        foreach (var line in lines)
        {
            runningQty += line.Quantity;
            runningAmount = decimal.Round(runningAmount + line.Amount, 2);
            var average = runningQty == 0
                ? 0m
                : decimal.Round(Math.Abs(runningAmount) / Math.Abs(runningQty), 2);
            result.Add(new InventoryLedgerLineDto(
                line.Movement.DateOfEntry.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                line.Movement.TxType.ToLegacyCode(),
                line.Movement.TxNumber?.Trim() ?? string.Empty,
                string.IsNullOrWhiteSpace(line.Movement.Reference) ? null : line.Movement.Reference.Trim(),
                line.Quantity,
                line.Amount / (line.Quantity == 0 ? 1 : line.Quantity),
                line.Amount,
                runningQty,
                average,
                runningAmount));
        }

        return result;
    }

    private static int TransactionQty(TransactionType type, int qty) =>
        type is TransactionType.RetailInvoice
            or TransactionType.RetailRefund
            or TransactionType.WholesaleInvoice
            ? -qty
            : qty;

    private static decimal TransactionCost(
        TransactionType type, decimal unitAmount, decimal unitCost, decimal markdown) =>
        (type is TransactionType.StockRejected
            or TransactionType.StockAdjustment
            or TransactionType.StockReceived
            ? unitCost
            : unitAmount) - markdown;

    private sealed record LedgerMovement(
        string Sku,
        DateTimeOffset DateOfEntry,
        TransactionType TxType,
        string TxNumber,
        string? Reference,
        int Qty,
        decimal UnitAmount,
        decimal UnitCost,
        decimal Markdown);

    private sealed class LedgerRow
    {
        public string Sku { get; set; } = string.Empty;
        public string? DepartmentName { get; set; }
        public string? ClassName { get; set; }
        public string? CategoryName { get; set; }
        public string? SupplierName { get; set; }
        public string? BrandDescription { get; set; }
        public string? Model { get; set; }
        public string? Color { get; set; }
        public string? Size { get; set; }
        public string? MaterialDescription { get; set; }
        public string? Description { get; set; }
        public int QtyOnHand { get; set; }
        public decimal AverageCost { get; set; }
        public int ReorderLevel { get; set; }
        public int ReorderQty { get; set; }
        public int SaleOrderQty { get; set; }
        public int HoldQty { get; set; }
        public DateTime? LastIssued { get; set; }
        public DateTime? LastReceived { get; set; }
    }
}
