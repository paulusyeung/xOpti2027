using Microsoft.EntityFrameworkCore;
using xOpti.Application.Inventory.StockTake;
using xOpti.Infrastructure.Persistence;
using xOpti.Infrastructure.Persistence.Entities;

namespace xOpti.Infrastructure.Repositories;

/// <summary>
/// Legacy Inventory Control > Stock Take worksheet store. Reads and writes the
/// original invt_st_header / invt_st_details / invt_st_import tables and joins
/// descriptive columns live from inventory master data, like qryInvtSTDetails.
/// </summary>
public sealed class EfStockTakeWorksheetStore(XOptiDbContext context)
    : IStockTakeWorksheetStore
{
    public async Task<StockTakeWorksheetListPage> ListWorksheetsAsync(
        string? search, int page, int pageSize, string? sortBy, string? sortDirection,
        CancellationToken ct)
    {
        var descending = string.Equals(sortDirection, "desc", StringComparison.OrdinalIgnoreCase);
        var term = search?.Trim();
        IQueryable<InvtSTHeader> query = context.StockTakeHeaders.AsNoTracking();
        if (!string.IsNullOrEmpty(term))
        {
            var pattern = "%" + term.Replace('*', '%') + "%";
            query = int.TryParse(term, out var id)
                ? query.Where(row => EF.Functions.Like(row.Name, pattern) || row.Id == id)
                : query.Where(row => EF.Functions.Like(row.Name, pattern));
        }

        var total = await query.CountAsync(ct);
        // Rows sorting needs counts for every header; otherwise only the page's
        // headers are counted so huge worksheets do not slow down normal browsing.
        var allCounts = sortBy == "rows"
            ? await context.StockTakeDetails.AsNoTracking()
                .GroupBy(row => row.HeaderId)
                .Select(group => new { HeaderId = group.Key, Count = group.Count() })
                .ToDictionaryAsync(row => row.HeaderId, row => row.Count, ct)
            : null;

        if (allCounts is not null)
        {
            // Sort across all headers by their row counts, then page in memory.
            var allHeaders = await query
                .Select(row => new
                {
                    row.Id, row.Name, row.Status,
                    row.DateOfCreation, row.DateOfUpdate, row.DateOfPurge,
                }).ToListAsync(ct);
            var allItems = allHeaders.Select(row => new StockTakeWorksheetDto(
                row.Id, row.Name, row.Status ?? 0,
                StockTakeWorksheetStatus.Label(row.Status ?? 0),
                row.DateOfCreation, row.DateOfUpdate, row.DateOfPurge,
                allCounts.GetValueOrDefault(row.Id)));
            allItems = descending
                ? allItems.OrderByDescending(row => row.RowCount).ThenBy(row => row.Name)
                : allItems.OrderBy(row => row.RowCount).ThenBy(row => row.Name);
            return new StockTakeWorksheetListPage(
                allItems.Skip((page - 1) * pageSize).Take(pageSize).ToList(), total);
        }

        var headers = await ApplySort(query, sortBy, descending)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(row => new
            {
                row.Id, row.Name, row.Status,
                row.DateOfCreation, row.DateOfUpdate, row.DateOfPurge,
            }).ToListAsync(ct);
        var ids = headers.Select(row => row.Id).ToList();
        var pageCounts = await context.StockTakeDetails.AsNoTracking()
            .Where(row => ids.Contains(row.HeaderId))
            .GroupBy(row => row.HeaderId)
            .Select(group => new { HeaderId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(row => row.HeaderId, row => row.Count, ct);
        var items = headers.Select(row => new StockTakeWorksheetDto(
            row.Id, row.Name, row.Status ?? 0,
            StockTakeWorksheetStatus.Label(row.Status ?? 0),
            row.DateOfCreation, row.DateOfUpdate, row.DateOfPurge,
            pageCounts.GetValueOrDefault(row.Id))).ToList();
        return new StockTakeWorksheetListPage(items, total);
    }

    private static IQueryable<InvtSTHeader> ApplySort(
        IQueryable<InvtSTHeader> query, string? sortBy, bool descending) =>
        sortBy switch
        {
            "id" => descending ? query.OrderByDescending(row => row.Id) : query.OrderBy(row => row.Id),
            "status" => descending
                ? query.OrderByDescending(row => row.Status).ThenBy(row => row.Name)
                : query.OrderBy(row => row.Status).ThenBy(row => row.Name),
            "dateOfCreation" => descending
                ? query.OrderByDescending(row => row.DateOfCreation).ThenBy(row => row.Name)
                : query.OrderBy(row => row.DateOfCreation).ThenBy(row => row.Name),
            "dateOfUpdate" => descending
                ? query.OrderByDescending(row => row.DateOfUpdate).ThenBy(row => row.Name)
                : query.OrderBy(row => row.DateOfUpdate).ThenBy(row => row.Name),
            "dateOfPurge" => descending
                ? query.OrderByDescending(row => row.DateOfPurge).ThenBy(row => row.Name)
                : query.OrderBy(row => row.DateOfPurge).ThenBy(row => row.Name),
            "rows" => descending
                ? query.OrderByDescending(row => row.Id) : query.OrderBy(row => row.Id),
            _ => descending
                ? query.OrderByDescending(row => row.Name) : query.OrderBy(row => row.Name),
        };

    public async Task<StockTakeWorksheetDto?> GetWorksheetAsync(
        int headerId, CancellationToken ct)
    {
        var header = await context.StockTakeHeaders.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == headerId, ct);
        if (header is null) return null;
        var rowCount = await context.StockTakeDetails.AsNoTracking()
            .CountAsync(row => row.HeaderId == headerId, ct);
        return new StockTakeWorksheetDto(header.Id, header.Name, header.Status ?? 0,
            StockTakeWorksheetStatus.Label(header.Status ?? 0),
            header.DateOfCreation, header.DateOfUpdate, header.DateOfPurge, rowCount);
    }

    public async Task<StockTakeWorksheetPageDto> GetRowsAsync(
        int headerId, string? search, string? findBy, bool diffOnly,
        int skip, int take, CancellationToken ct)
    {
        var header = await GetWorksheetAsync(headerId, ct)
            ?? throw StockTakeWorksheetValidation.Error("HeaderId", "not-found",
                "Stock take worksheet was not found.");
        var query = context.StockTakeDetails.AsNoTracking()
            .Where(row => row.HeaderId == headerId);
        if (diffOnly)
            query = query.Where(row => row.DiffQty != null && row.DiffQty != 0);

        var term = search?.Trim();
        if (!string.IsNullOrEmpty(term))
        {
            if (string.Equals(findBy, "model", StringComparison.OrdinalIgnoreCase))
            {
                var pattern = "%" + term.Replace('*', '%') + "%";
                var skus = await context.InventoryItems.AsNoTracking()
                    .Where(item => item.Model != null && EF.Functions.Like(item.Model, pattern))
                    .Select(item => item.Sku).ToListAsync(ct);
                query = query.Where(row => skus.Contains(row.Sku));
            }
            else if (term.Contains('*'))
            {
                var pattern = term.Replace('*', '%');
                query = query.Where(row => EF.Functions.Like(row.Sku, pattern));
            }
            else
            {
                query = query.Where(row => row.Sku.Contains(term));
            }
        }

        var total = await query.CountAsync(ct);
        var details = await query.OrderBy(row => row.Sku)
            .Skip(skip).Take(take).ToListAsync(ct);
        var rows = await HydrateAsync(details, ct);
        return new StockTakeWorksheetPageDto(header.Id, header.Name, header.Status,
            header.StatusText, total, skip, rows);
    }

    public async Task<int> CreateWorksheetAsync(string name, DateTime now, CancellationToken ct)
    {
        var exists = await context.StockTakeHeaders.AnyAsync(row => row.Name == name, ct);
        if (exists)
            throw StockTakeWorksheetValidation.Error("Name", "duplicate",
                "Name already in use.");

        var nextId = (await context.StockTakeHeaders.MaxAsync(row => (int?)row.Id, ct) ?? 0) + 1;
        context.StockTakeHeaders.Add(new InvtSTHeader
        {
            Id = nextId, Name = name, Status = StockTakeWorksheetStatus.Empty,
            DateOfCreation = now,
        });
        await context.SaveChangesAsync(ct);
        return nextId;
    }

    public async Task<int> AddSkusAsync(
        int headerId, StockTakeSkuFilter filter, CancellationToken ct)
    {
        var department = NullIfBlank(filter.DepartmentCode) ?? string.Empty;
        var classCode = NullIfBlank(filter.ClassCode) ?? string.Empty;
        var classCode2 = NullIfBlank(filter.ClassCode2) ?? string.Empty;
        var category = NullIfBlank(filter.CategoryCode) ?? string.Empty;
        var supplier = NullIfBlank(filter.SupplierCode) ?? string.Empty;
        var brand = NullIfBlank(filter.BrandCode) ?? string.Empty;
        var model = NullIfBlank(filter.Model) ?? string.Empty;

        // Mirrors the legacy action query in cmdAddSKU_OK_Click:
        // inserted SKUs start with PhysicalQty 0 and DiffQty -ComputerQty.
        // Use COALESCE on nullable columns so every inventory SKU is inserted.
        var added = await context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO public.invt_st_details
                (header_id, sku, computer_qty, physical_qty, diff_qty, average_cost)
            SELECT {headerId}, i.sku,
                COALESCE(i.qty_total_on_hand, 0), 0,
                -COALESCE(i.qty_total_on_hand, 0), COALESCE(i.average_cost, 0)
            FROM public.inventory AS i
            WHERE NOT EXISTS (
                SELECT 1 FROM public.invt_st_details AS d
                WHERE d.header_id = {headerId} AND d.sku = i.sku)
              AND ({department} = '' OR i.department_code = {department})
              AND ({classCode} = '' OR i.class_code = {classCode})
              AND ({classCode2} = '' OR i.class_code = {classCode2})
              AND ({category} = '' OR i.category_code = {category})
              AND ({supplier} = '' OR i.supplier_code = {supplier})
              AND ({brand} = '' OR i.brand_code = {brand})
              AND ({model} = '' OR i.model = {model})
            """, ct);
        return added;
    }

    public async Task<StockTakeWorksheetRowDto?> SetPhysicalQtyAsync(
        int headerId, string sku, double physicalQty, CancellationToken ct)
    {
        var detail = await context.StockTakeDetails.SingleOrDefaultAsync(row =>
            row.HeaderId == headerId && row.Sku == sku, ct);
        if (detail is null) return null;
        detail.PhysicalQty = physicalQty;
        detail.DiffQty = physicalQty - (detail.ComputerQty ?? 0);
        await context.SaveChangesAsync(ct);
        return (await HydrateAsync(new[] { detail }, ct)).Single();
    }

    public async Task SetStatusAsync(
        int headerId, short status, DateTime now, CancellationToken ct)
    {
        var header = await context.StockTakeHeaders.SingleAsync(row => row.Id == headerId, ct);
        header.Status = status;
        if (status == StockTakeWorksheetStatus.Deleted) header.DateOfPurge = now;
        else header.DateOfUpdate = now;
        await context.SaveChangesAsync(ct);
    }

    public async Task<StockTakeImportSelectResult> SelectImportFileAsync(
        int headerId, string content, CancellationToken ct)
    {
        await context.StockTakeImports
            .Where(row => row.HeaderId == headerId).ExecuteDeleteAsync(ct);

        var counts = new List<(string Sku, int Qty)>();
        var seen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var badLines = 0;
        foreach (var raw in content.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
        {
            if (string.IsNullOrWhiteSpace(raw)) continue;
            var comma = raw.IndexOf(',');
            if (comma <= 0)
            {
                badLines++;
                continue;
            }
            var sku = raw[..comma].Trim();
            if (sku.Length == 0)
            {
                badLines++;
                continue;
            }
            if (seen.TryGetValue(sku, out var qty)) seen[sku] = qty + 1;
            else seen[sku] = 1;
        }
        counts.AddRange(seen.Select(pair => (pair.Key, pair.Value)));

        var knownSkus = await context.InventoryItems.AsNoTracking()
            .Where(item => seen.Keys.Contains(item.Sku))
            .Select(item => item.Sku).ToHashSetAsync(StringComparer.OrdinalIgnoreCase, ct);
        var worksheetSkus = await context.StockTakeDetails.AsNoTracking()
            .Where(row => row.HeaderId == headerId && seen.Keys.Contains(row.Sku))
            .Select(row => row.Sku).ToHashSetAsync(StringComparer.OrdinalIgnoreCase, ct);

        var importRows = new List<InvtSTImport>(counts.Count);
        foreach (var (sku, qty) in counts)
        {
            var status = !knownSkus.Contains(sku) ? 1
                : !worksheetSkus.Contains(sku) ? 2
                : 0;
            importRows.Add(new InvtSTImport
            {
                HeaderId = headerId, Sku = sku, Qty = qty, Status = status,
            });
        }
        context.StockTakeImports.AddRange(importRows);
        await context.SaveChangesAsync(ct);

        var errors = await GetImportErrorsAsync(headerId, ct);
        return new StockTakeImportSelectResult(headerId, counts.Count + badLines,
            counts.Count - errors.Count, errors.Count, errors);
    }

    public async Task<IReadOnlyList<StockTakeImportErrorDto>> GetImportErrorsAsync(
        int headerId, CancellationToken ct)
    {
        var rows = await context.StockTakeImports.AsNoTracking()
            .Where(row => row.HeaderId == headerId && row.Status != 0)
            .OrderBy(row => row.Sku).ToListAsync(ct);
        return rows.Select(row => new StockTakeImportErrorDto(
            0, row.Sku, row.Qty ?? 0, row.Status ?? 0,
            (row.Status ?? 0) == 1
                ? "No such SKU in book"
                : "Worksheet does not include such SKU")).ToList();
    }

    public async Task<StockTakeImportWriteResult> WriteImportAsync(
        int headerId, CancellationToken ct)
    {
        var valid = await context.StockTakeImports.AsNoTracking()
            .Where(row => row.HeaderId == headerId && row.Status == 0)
            .ToListAsync(ct);
        var totalCounted = valid.Sum(row => row.Qty ?? 0);
        if (valid.Count > 0)
        {
            // Legacy increments PhysicalQty by counted qty and recomputes DiffQty.
            await context.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE public.invt_st_details AS d
                SET physical_qty = COALESCE(d.physical_qty, 0) + imp.qty,
                    diff_qty = COALESCE(d.physical_qty, 0) + imp.qty - COALESCE(d.computer_qty, 0)
                FROM public.invt_st_import AS imp
                WHERE d.header_id = {headerId} AND imp.header_id = {headerId}
                  AND d.sku = imp.sku AND imp.status = 0
                """, ct);
        }
        await context.StockTakeImports
            .Where(row => row.HeaderId == headerId).ExecuteDeleteAsync(ct);
        return new StockTakeImportWriteResult(headerId, valid.Count, totalCounted);
    }

    public async Task<IReadOnlyList<StockTakeVarianceLine>> VarianceLinesAsync(
        int headerId, CancellationToken ct)
    {
        var rows = await context.StockTakeDetails.AsNoTracking()
            .Where(row => row.HeaderId == headerId
                && row.DiffQty != null && row.DiffQty != 0)
            .OrderBy(row => row.Sku).ToListAsync(ct);
        return rows.Select(row => new StockTakeVarianceLine(row.Sku, (int)(row.DiffQty ?? 0)))
            .ToList();
    }

    public async Task<IReadOnlyList<StockTakeReportRowDto>> ReportRowsAsync(
        int headerId, string report, CancellationToken ct)
    {
        var query = context.StockTakeDetails.AsNoTracking()
            .Where(row => row.HeaderId == headerId);
        if (StockTakeReportKind.Normalize(report) == StockTakeReportKind.Exceptional)
        {
            query = query.Where(row => row.PhysicalQty != null
                && row.ComputerQty != row.PhysicalQty);
        }
        var details = await query.ToListAsync(ct);
        var rows = await HydrateAsync(details, ct);
        var ordered = rows.OrderBy(row => row.Department)
            .ThenBy(row => row.Class).ThenBy(row => row.Category)
            .ThenBy(row => row.Brand).ThenBy(row => row.Model)
            .ThenBy(row => row.Supplier).ThenBy(row => row.Sphere)
            .ThenBy(row => row.Cylinder).ThenBy(row => row.BaseCurve)
            .ThenBy(row => row.Diameter).ThenBy(row => row.Color)
            .ThenBy(row => row.Size).ThenBy(row => row.Sku).ToList();
        return ordered.Select(row => new StockTakeReportRowDto(
            row.Sku, row.Department, row.ClassCode, row.Class, row.Category, row.Supplier,
            row.Brand, row.Material, row.Model, row.Color, row.Size,
            row.Sphere, row.Cylinder, row.BaseCurve, row.Diameter,
            row.RetailPrice, row.AverageCost,
            row.ComputerQty, row.PhysicalQty, row.DiffQty)).ToList();
    }

    public async Task<IReadOnlyList<StockTakeFilterOption>> FilterOptionsAsync(
        string kind, StockTakeSkuFilter filter, CancellationToken ct)
    {
        var normalized = kind.Trim().ToLowerInvariant();
        if (normalized == "department")
        {
            return await context.Departments.AsNoTracking()
                .OrderBy(row => row.DepartmentName)
                .Select(row => new StockTakeFilterOption(row.DepartmentCode, row.DepartmentName ?? row.DepartmentCode))
                .Take(2000).ToListAsync(ct);
        }

        var department = NullIfBlank(filter.DepartmentCode);
        var classCode = NullIfBlank(filter.ClassCode);
        var classCode2 = NullIfBlank(filter.ClassCode2);
        var category = NullIfBlank(filter.CategoryCode);
        var supplier = NullIfBlank(filter.SupplierCode);

        // Child lists ripple from the parent selections using live inventory
        // membership, so only meaningful combinations are offered.
        IQueryable<Inventory> inventory = context.InventoryItems.AsNoTracking();
        if (department is not null)
            inventory = inventory.Where(item => item.DepartmentCode == department);
        if (normalized is "category" or "supplier" or "brand")
        {
            if (classCode is not null && classCode2 is not null)
                inventory = inventory.Where(item => item.ClassCode == classCode || item.ClassCode == classCode2);
            else if (classCode is not null)
                inventory = inventory.Where(item => item.ClassCode == classCode);
            else if (classCode2 is not null)
                inventory = inventory.Where(item => item.ClassCode == classCode2);
        }
        if (normalized is "supplier" or "brand" && category is not null)
            inventory = inventory.Where(item => item.CategoryCode == category);
        if (normalized == "brand" && supplier is not null)
            inventory = inventory.Where(item => item.SupplierCode == supplier);

        return normalized switch
        {
            "class" => await (from item in inventory
                              join cls in context.Classes.AsNoTracking()
                                  on new { item.DepartmentCode, item.ClassCode }
                                  equals new { DepartmentCode = cls.Department, cls.ClassCode }
                              select new { cls.ClassCode, cls.ClassName })
                .Distinct().OrderBy(row => row.ClassName)
                .Select(row => new StockTakeFilterOption(row.ClassCode, row.ClassName ?? row.ClassCode))
                .Take(2000).ToListAsync(ct),
            "category" => await (from item in inventory
                                 join cat in context.Categories.AsNoTracking()
                                     on new { item.DepartmentCode, item.ClassCode, item.CategoryCode }
                                     equals new { cat.DepartmentCode, cat.ClassCode, cat.CategoryCode }
                                 select new { cat.CategoryCode, cat.CategoryName })
                .Distinct().OrderBy(row => row.CategoryName)
                .Select(row => new StockTakeFilterOption(row.CategoryCode, row.CategoryName ?? row.CategoryCode))
                .Take(2000).ToListAsync(ct),
            "supplier" => await (from item in inventory
                                 join sup in context.Suppliers.AsNoTracking()
                                     on item.SupplierCode equals sup.SupplierCode
                                 select new { sup.SupplierCode, sup.SupplierName })
                .Distinct().OrderBy(row => row.SupplierName)
                .Select(row => new StockTakeFilterOption(row.SupplierCode, row.SupplierName ?? row.SupplierCode))
                .Take(2000).ToListAsync(ct),
            "brand" => await (from item in inventory
                              join brand in context.Brands.AsNoTracking()
                                  on item.BrandCode equals brand.BrandCode
                              select new { brand.BrandCode, brand.BrandDescription })
                .Distinct().OrderBy(row => row.BrandDescription)
                .Select(row => new StockTakeFilterOption(row.BrandCode, row.BrandDescription ?? row.BrandCode))
                .Take(2000).ToListAsync(ct),
            _ => Array.Empty<StockTakeFilterOption>(),
        };
    }

    private async Task<IReadOnlyList<StockTakeWorksheetRowDto>> HydrateAsync(
        IReadOnlyList<InvtSTDetail> details, CancellationToken ct)
    {
        if (details.Count == 0) return Array.Empty<StockTakeWorksheetRowDto>();
        var skus = details.Select(row => row.Sku).Distinct().ToList();
        var inventory = await context.InventoryItems.AsNoTracking()
            .Where(row => skus.Contains(row.Sku)).ToListAsync(ct);
        var bySku = inventory.ToDictionary(row => row.Sku);
        var deptCodes = inventory.Select(row => row.DepartmentCode).Distinct().ToList();
        var classKeys = inventory.Select(row => (row.DepartmentCode, row.ClassCode)).Distinct().ToList();
        var categoryKeys = inventory.Select(row =>
            (row.DepartmentCode, row.ClassCode, row.CategoryCode)).Distinct().ToList();
        var supplierCodes = inventory.Select(row => row.SupplierCode).Distinct().ToList();
        var brandCodes = inventory.Select(row => row.BrandCode).Distinct().ToList();
        var materialCodes = inventory.Where(row => row.MaterialCode != null)
            .Select(row => row.MaterialCode!).Distinct().ToList();

        var departments = (await context.Departments.AsNoTracking()
            .Where(row => deptCodes.Contains(row.DepartmentCode)).ToListAsync(ct))
            .ToDictionary(row => row.DepartmentCode, row => row.DepartmentName);
        var classes = (await context.Classes.AsNoTracking().ToListAsync(ct))
            .ToDictionary(row => (row.Department, row.ClassCode), row => row.ClassName);
        var categories = (await context.Categories.AsNoTracking().ToListAsync(ct))
            .ToDictionary(row => (row.DepartmentCode, row.ClassCode, row.CategoryCode),
                row => row.CategoryName);
        var suppliers = (await context.Suppliers.AsNoTracking()
            .Where(row => supplierCodes.Contains(row.SupplierCode)).ToListAsync(ct))
            .ToDictionary(row => row.SupplierCode, row => row.SupplierName);
        var brands = (await context.Brands.AsNoTracking()
            .Where(row => brandCodes.Contains(row.BrandCode)).ToListAsync(ct))
            .ToDictionary(row => row.BrandCode, row => row.BrandDescription);
        var materials = (await context.Materials.AsNoTracking()
            .Where(row => materialCodes.Contains(row.MaterialCode)).ToListAsync(ct))
            .ToDictionary(row => row.MaterialCode, row => row.MaterialDescription);
        var prices = (await context.RetailPrices.AsNoTracking()
            .Where(row => skus.Contains(row.Sku)).ToListAsync(ct))
            .ToDictionary(row => row.Sku, row => row.RetailPriceValue ?? 0m);

        return details.Select(detail =>
        {
            bySku.TryGetValue(detail.Sku, out var inv);
            var departmentCode = inv?.DepartmentCode ?? string.Empty;
            var classCode = inv?.ClassCode ?? string.Empty;
            var categoryCode = inv?.CategoryCode ?? string.Empty;
            var supplierCode = inv?.SupplierCode ?? string.Empty;
            var brandCode = inv?.BrandCode ?? string.Empty;
            var materialCode = inv?.MaterialCode;
            departments.TryGetValue(departmentCode, out var department);
            classes.TryGetValue((departmentCode, classCode), out var className);
            categories.TryGetValue((departmentCode, classCode, categoryCode), out var category);
            suppliers.TryGetValue(supplierCode, out var supplier);
            brands.TryGetValue(brandCode, out var brand);
            var material = materialCode is not null && materials.TryGetValue(materialCode, out var m)
                ? m : null;
            prices.TryGetValue(detail.Sku, out var retailPrice);
            return new StockTakeWorksheetRowDto(
                detail.Sku,
                department ?? string.Empty, classCode, className ?? string.Empty, category ?? string.Empty,
                supplier ?? string.Empty, brand ?? string.Empty,
                inv?.Model ?? string.Empty, inv?.Color ?? string.Empty, inv?.Size ?? string.Empty,
                inv?.Bridge, inv?.Temple, inv?.Sphere, inv?.Cylinder, inv?.BaseCurve,
                inv?.Diameter, material ?? string.Empty, retailPrice,
                detail.ComputerQty ?? 0, detail.PhysicalQty, detail.DiffQty,
                detail.AverageCost ?? 0m);
        }).ToList();
    }

    private static string? NullIfBlank(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
