using System.Globalization;
using Microsoft.EntityFrameworkCore;
using xOpti.Application.Reporting;
using xOpti.Infrastructure.Persistence;

namespace xOpti.Infrastructure.Repositories;

/// <summary>
/// Builds the legacy Report &gt; Inventory &gt; Inventory Listing (By LSP):
/// on-hand items with their least selling price and extended value.
/// </summary>
public sealed class EfInventoryLspReportStore(XOptiDbContext context) : IInventoryLspReportStore
{
    private const string FromClause = """
        FROM public.inventory AS i
        LEFT JOIN public.department AS dep ON dep.department_code = i.department_code
        LEFT JOIN public.class AS cl
          ON cl.department = i.department_code AND cl.class_code = i.class_code
        LEFT JOIN public.category AS cat
          ON cat.department_code = i.department_code
         AND cat.class_code = i.class_code
         AND cat.category_code = i.category_code
        LEFT JOIN public.supplier AS sup ON sup.supplier_code = i.supplier_code
        LEFT JOIN public.material AS mat ON mat.material_code = i.material_code
        LEFT JOIN public.retail_price AS rp ON rp.sku = i.sku
        """;

    private const string SelectClause = """
        SELECT i.sku AS "sku",
               COALESCE(dep.department_name, i.department_code) AS "department_name",
               COALESCE(cl.class_name, i.class_code) AS "class_name",
               COALESCE(cat.category_name, i.category_code) AS "category_name",
               i.brand_code AS "brand_code",
               i.model AS "model",
               COALESCE(sup.supplier_name, i.supplier_code) AS "supplier_name",
               i.color AS "color",
               i.size AS "size",
               COALESCE(mat.material_description, i.material_code) AS "material_description",
               i.date_last_received AS "last_received",
               i.qty_total_on_hand AS "qty_on_hand",
               COALESCE(rp.least_selling_price, 0) AS "unit_lsp"
        """;

    public async Task<InventoryLspPageDto> QueryAsync(
        string? department, string? classCode, string? category,
        bool excludeZero, string? lastReceivedBefore,
        int page, int pageSize, string? sortBy, string? sortDirection,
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
        var rowsSql = SelectClause + "\n" + FromClause + "\n" + where + "\n"
            + $"ORDER BY {SortColumn(sortBy)} {direction}, i.sku ASC\n"
            + $"LIMIT {{{filters.Length}}} OFFSET {{{filters.Length + 1}}}";
        var parameters = filters.Concat<object>(new object[] { pageSize, (page - 1) * pageSize }).ToArray();
        var rows = await context.Database
            .SqlQueryRaw<LspRow>(rowsSql, parameters)
            .ToListAsync(cancellationToken);
        return new InventoryLspPageDto(rows.Select(Map).ToList(), total);
    }

    public async Task<IReadOnlyList<InventoryLspRowDto>> QueryAllAsync(
        string? department, string? classCode, string? category,
        bool excludeZero, string? lastReceivedBefore,
        string? sortBy, string? sortDirection,
        CancellationToken cancellationToken)
    {
        var (where, filters) = BuildWhere(
            department, classCode, category, excludeZero, lastReceivedBefore);
        var direction = string.Equals(sortDirection, "desc", StringComparison.OrdinalIgnoreCase)
            ? "DESC" : "ASC";
        var rowsSql = SelectClause + "\n" + FromClause + "\n" + where + "\n"
            + $"ORDER BY {SortColumn(sortBy)} {direction}, i.sku ASC";
        var rows = await context.Database
            .SqlQueryRaw<LspRow>(rowsSql, filters)
            .ToListAsync(cancellationToken);
        return rows.Select(Map).ToList();
    }

    public async Task<InventoryLspSelectionNamesDto> GetSelectionNamesAsync(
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

        return new InventoryLspSelectionNamesDto(departmentName, className, categoryName);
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
        "brand" or "brandcode" => "i.brand_code",
        "model" => "i.model",
        "supplier" or "suppliername" => "COALESCE(sup.supplier_name, i.supplier_code)",
        "color" => "i.color",
        "size" => "i.size",
        "material" or "materialdescription" => "COALESCE(mat.material_description, i.material_code)",
        "lastreceived" or "lrdates" => "i.date_last_received",
        "qtyonhand" or "quantity" => "i.qty_total_on_hand",
        "unitlsp" => "COALESCE(rp.least_selling_price, 0)",
        "totallsp" => "COALESCE(rp.least_selling_price, 0) * i.qty_total_on_hand",
        _ => "i.sku",
    };

    private static InventoryLspRowDto Map(LspRow row) => new(
        row.Sku,
        row.DepartmentName,
        row.ClassName,
        row.CategoryName,
        row.BrandCode,
        row.Model,
        row.SupplierName,
        row.Color,
        row.Size,
        row.MaterialDescription,
        row.LastReceived?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        row.QtyOnHand,
        row.UnitLsp,
        decimal.Round(row.UnitLsp * row.QtyOnHand, 2));

    private sealed class LspRow
    {
        public string Sku { get; set; } = string.Empty;
        public string? DepartmentName { get; set; }
        public string? ClassName { get; set; }
        public string? CategoryName { get; set; }
        public string? BrandCode { get; set; }
        public string? Model { get; set; }
        public string? SupplierName { get; set; }
        public string? Color { get; set; }
        public string? Size { get; set; }
        public string? MaterialDescription { get; set; }
        public DateTime? LastReceived { get; set; }
        public int QtyOnHand { get; set; }
        public decimal UnitLsp { get; set; }
    }
}
