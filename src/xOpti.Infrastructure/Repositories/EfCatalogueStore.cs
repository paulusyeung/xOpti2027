using Microsoft.EntityFrameworkCore;
using xOpti.Application.Inventory.Catalogue;
using xOpti.Infrastructure.Persistence;
using xOpti.Infrastructure.Persistence.Entities;

namespace xOpti.Infrastructure.Repositories;

public sealed class EfCatalogueStore(XOptiDbContext context) : ICatalogueStore
{
    public async Task<CatalogueItemDto?> FindAsync(string sku, CancellationToken ct)
    {
        var row = await context.InventoryItems.AsNoTracking().SingleOrDefaultAsync(x => x.Sku == sku, ct);
        return row is null ? null : Map(row, await NamesAsync(ct));
    }

    public async Task<CatalogueItemDto?> FindForSelectionAsync(string sku, CancellationToken ct)
    {
        var retired = await context.EntityRetirements.AnyAsync(
            row => row.EntityType == "Inventory" && row.EntityKey == sku, ct);
        return retired ? null : await FindAsync(sku, ct);
    }

    public async Task<(IReadOnlyList<CatalogueItemDto> Items, bool HasMore, int TotalCount)> PageAsync(
        string? search, string? afterSku, int limit, int? page, string? sortBy,
        string? sortDirection, CancellationToken ct,
        string? departmentCode = null, string? classCode = null, string? categoryCode = null,
        string? supplierCode = null, string? brandCode = null, string? model = null,
        string? size = null)
    {
        var retired = context.EntityRetirements
            .Where(row => row.EntityType == "Inventory")
            .Select(row => row.EntityKey);
        var names = await NamesAsync(ct);
        var query = context.InventoryItems.AsNoTracking().Where(row => !retired.Contains(row.Sku));
        if (!string.IsNullOrWhiteSpace(departmentCode))
            query = query.Where(row => row.DepartmentCode == departmentCode);
        if (!string.IsNullOrWhiteSpace(classCode))
            query = query.Where(row => row.ClassCode == classCode);
        if (!string.IsNullOrWhiteSpace(categoryCode))
            query = query.Where(row => row.CategoryCode == categoryCode);
        if (!string.IsNullOrWhiteSpace(supplierCode))
            query = query.Where(row => row.SupplierCode == supplierCode);
        if (!string.IsNullOrWhiteSpace(brandCode))
            query = query.Where(row => row.BrandCode == brandCode);
        if (!string.IsNullOrWhiteSpace(model))
        {
            var modelTerm = $"%{model.Trim()}%";
            query = query.Where(row => EF.Functions.ILike(row.Model ?? string.Empty, modelTerm));
        }
        if (!string.IsNullOrWhiteSpace(size))
            query = query.Where(row => row.Size == size.Trim());
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = $"%{search.Trim()}%";
            query = query.Where(row =>
                EF.Functions.ILike(row.Name ?? string.Empty, term)
                || EF.Functions.ILike(row.Sku, term)
                || EF.Functions.ILike(row.Model ?? string.Empty, term)
                || EF.Functions.ILike(row.BrandCode, term)
                || EF.Functions.ILike(row.SupplierCode, term));
        }

        if (page.HasValue)
        {
            var total = await query.CountAsync(ct);
            var descending = string.Equals(sortDirection, "desc", StringComparison.OrdinalIgnoreCase);
            var pageRows = await OrderBy(query, sortBy, descending)
                .ThenBy(row => row.Sku)
                .Skip((page.Value - 1) * limit)
                .Take(limit)
                .ToListAsync(ct);
            return (pageRows.Select(row => Map(row, names)).ToList(), false, total);
        }

        if (!string.IsNullOrEmpty(afterSku))
        {
            query = query.Where(row => row.Sku.CompareTo(afterSku) > 0);
        }

        var rows = await query.OrderBy(row => row.Sku).Take(limit + 1).ToListAsync(ct);
        var hasMore = rows.Count > limit;
        return (rows.Take(limit).Select(row => Map(row, names)).ToList(), hasMore, 0);
    }


    private static IOrderedQueryable<Inventory> OrderBy(
        IQueryable<Inventory> query, string? sortBy, bool descending)
    {
        var key = (sortBy ?? "sku").ToLowerInvariant();
        return key switch
        {
            "departmentcode" => descending
                ? query.OrderByDescending(row => row.DepartmentCode)
                : query.OrderBy(row => row.DepartmentCode),
            "classcode" => descending
                ? query.OrderByDescending(row => row.ClassCode)
                : query.OrderBy(row => row.ClassCode),
            "categorycode" => descending
                ? query.OrderByDescending(row => row.CategoryCode)
                : query.OrderBy(row => row.CategoryCode),
            "suppliercode" => descending
                ? query.OrderByDescending(row => row.SupplierCode)
                : query.OrderBy(row => row.SupplierCode),
            "brandcode" => descending
                ? query.OrderByDescending(row => row.BrandCode)
                : query.OrderBy(row => row.BrandCode),
            "model" => descending
                ? query.OrderByDescending(row => row.Model)
                : query.OrderBy(row => row.Model),
            "materialcode" => descending
                ? query.OrderByDescending(row => row.MaterialCode)
                : query.OrderBy(row => row.MaterialCode),
            "name" => descending
                ? query.OrderByDescending(row => row.Name)
                : query.OrderBy(row => row.Name),
            _ => descending
                ? query.OrderByDescending(row => row.Sku)
                : query.OrderBy(row => row.Sku),
        };
    }

    public Task<bool> SkuExistsAsync(string sku, CancellationToken ct) =>
        context.InventoryItems.AnyAsync(row => row.Sku == sku, ct);

    public Task<bool> CategoryExistsAsync(string department, string @class, string category, CancellationToken ct) =>
        context.Categories.AnyAsync(row =>
            row.DepartmentCode == department && row.ClassCode == @class && row.CategoryCode == category, ct);

    public Task<bool> SupplierExistsAsync(string code, CancellationToken ct) =>
        context.Suppliers.AnyAsync(row => row.SupplierCode == code, ct);

    public Task<bool> BrandExistsAsync(string code, CancellationToken ct) =>
        context.Brands.AnyAsync(row => row.BrandCode == code, ct);

    public async Task<SkuGenerationResult> GenerateNextSkuAsync(CancellationToken ct)
    {
        for (var attempt = 0; attempt < 100; attempt++)
        {
            var preference = await context.Preferences.AsNoTracking()
                .OrderBy(row => row.SerialNumber)
                .Select(row => new { row.SerialNumber, row.CountryCode, row.NextInvtSku })
                .FirstOrDefaultAsync(ct);
            if (preference is null)
                return new SkuGenerationResult(null, "Inventory SKU numbering is not configured.");

            if (preference.CountryCode is not { Length: 2 } countryCode
                || countryCode.Any(character => character is < '0' or > '9'))
            {
                return new SkuGenerationResult(null,
                    "Set the two-digit Country Code in preferences before generating inventory SKUs.");
            }

            if (preference.NextInvtSku is < 0 or > 99999)
                return new SkuGenerationResult(null,
                    "The next inventory SKU counter is outside the legacy five-digit range.");

            var sku = ComputeLegacySku(countryCode, preference.NextInvtSku);
            var incremented = await context.Preferences
                .Where(row => row.SerialNumber == preference.SerialNumber
                    && row.CountryCode == countryCode
                    && row.NextInvtSku == preference.NextInvtSku)
                .ExecuteUpdateAsync(update => update
                    .SetProperty(row => row.NextInvtSku, preference.NextInvtSku + 1), ct);
            if (incremented == 0)
                continue;

            if (!await context.InventoryItems.AnyAsync(row => row.Sku == sku, ct))
                return new SkuGenerationResult(sku, null);
        }

        return new SkuGenerationResult(null,
            "Could not reserve a unique inventory SKU. Try generating one again.");
    }

    private static string ComputeLegacySku(string countryCode, int nextNumber)
    {
        var sevenDigits = countryCode + nextNumber.ToString("D5", System.Globalization.CultureInfo.InvariantCulture);
        var oddSum = 0;
        var evenSum = 0;
        for (var index = 0; index < sevenDigits.Length; index++)
        {
            var digit = sevenDigits[index] - '0';
            if (index % 2 == 0) oddSum += digit;
            else evenSum += digit;
        }

        var checkDigit = (10 - ((oddSum * 3 + evenSum) % 10)) % 10;
        return sevenDigits + checkDigit;
    }

    public async Task CreateAsync(CatalogueItemDto item, CancellationToken ct)
    {
        var row = new Inventory { Sku = item.Sku, QtyTotalOnHand = item.QtyOnHand };
        Apply(row, item);
        context.InventoryItems.Add(row);
        await context.SaveChangesAsync(ct);
    }

    public async Task UpdateAsync(CatalogueItemDto item, CancellationToken ct)
    {
        var row = await context.InventoryItems.SingleAsync(x => x.Sku == item.Sku, ct);
        Apply(row, item);
        await context.SaveChangesAsync(ct);
    }

    private static void Apply(Inventory row, CatalogueItemDto item)
    {
        row.Name = item.Name;
        row.DepartmentCode = item.DepartmentCode;
        row.ClassCode = item.ClassCode;
        row.CategoryCode = item.CategoryCode;
        row.SupplierCode = item.SupplierCode;
        row.BrandCode = item.BrandCode;
        row.MaterialCode = item.MaterialCode;
        row.Model = item.Model;
        row.Color = item.Color;
        row.Size = item.Size;
        row.Bridge = item.Bridge ?? 0;
        row.Temple = item.Temple ?? 0;
        row.Sphere = item.Sphere ?? 0;
        row.Cylinder = item.Cylinder ?? 0;
        row.Diameter = item.Diameter ?? 0;
        row.BaseCurve = item.BaseCurve ?? 0;
        row.Remarks = item.Remarks;
        row.ReorderLevel = item.ReorderLevel ?? 0;
        row.ReorderQty = item.ReorderQty ?? 0;
        row.InventoryLotFlag = item.LotTracked;
        row.RetailPriceFlag = item.RetailPriceFlag;
        row.WholesalePriceFlag = item.WholesalePriceFlag;
    }

    public async Task RetireAsync(string sku, string reason, string? actor, CancellationToken ct)
    {
        var existing = await context.EntityRetirements.FindAsync(new object[] { "Inventory", sku }, ct);
        if (existing is null)
        {
            context.EntityRetirements.Add(new EntityRetirement
            {
                EntityType = "Inventory", EntityKey = sku, Reason = reason,
                RetiredBy = actor, RetiredAt = DateTimeOffset.UtcNow,
            });
        }
        else
        {
            existing.Reason = reason;
            existing.RetiredBy = actor;
            existing.RetiredAt = DateTimeOffset.UtcNow;
        }

        await context.SaveChangesAsync(ct);
    }

    public async Task<SkuPricesDto> GetPricesAsync(string sku, CancellationToken ct)
    {
        var retail = await context.RetailPrices.AsNoTracking().SingleOrDefaultAsync(x => x.Sku == sku, ct);
        var wholesale = await context.WholesalePrices.AsNoTracking().SingleOrDefaultAsync(x => x.Sku == sku, ct);
        return new SkuPricesDto(sku,
            retail?.RetailPriceValue, retail?.LeastSellingPrice, retail?.RetailMarkdownAmount,
            retail?.RetailMarkdownPercent, wholesale?.SuggestedRetailPrice,
            wholesale?.GradeA, wholesale?.GradeB, wholesale?.GradeC);
    }

    public async Task SetPricesAsync(SkuPricesDto prices, CancellationToken ct)
    {
        var retail = await context.RetailPrices.SingleOrDefaultAsync(x => x.Sku == prices.Sku, ct);
        if (retail is null)
        {
            context.RetailPrices.Add(new RetailPrice
            {
                Sku = prices.Sku, RetailPriceValue = prices.RetailPrice,
                LeastSellingPrice = prices.LeastSellingPrice,
                RetailMarkdownAmount = prices.RetailMarkdownAmount,
                RetailMarkdownPercent = prices.RetailMarkdownPercent,
            });
        }
        else
        {
            retail.RetailPriceValue = prices.RetailPrice;
            retail.LeastSellingPrice = prices.LeastSellingPrice;
            retail.RetailMarkdownAmount = prices.RetailMarkdownAmount;
            retail.RetailMarkdownPercent = prices.RetailMarkdownPercent;
        }

        var wholesale = await context.WholesalePrices.SingleOrDefaultAsync(x => x.Sku == prices.Sku, ct);
        if (wholesale is null)
        {
            context.WholesalePrices.Add(new WholesalePrice
            {
                Sku = prices.Sku, SuggestedRetailPrice = prices.SuggestedRetailPrice,
                GradeA = prices.GradeA, GradeB = prices.GradeB, GradeC = prices.GradeC,
            });
        }
        else
        {
            wholesale.SuggestedRetailPrice = prices.SuggestedRetailPrice;
            wholesale.GradeA = prices.GradeA;
            wholesale.GradeB = prices.GradeB;
            wholesale.GradeC = prices.GradeC;
        }

        await context.SaveChangesAsync(ct);
    }

    public async Task<BarcodeTagDto?> FindTagAsync(string sku, CancellationToken ct)
    {
        var row = await context.BarCodePool.AsNoTracking()
            .Where(x => x.Sku == sku).OrderByDescending(x => x.Id).FirstOrDefaultAsync(ct);
        return row is null ? null : new BarcodeTagDto(row.TxNumber, row.Sku, row.TxNumber, false);
    }

    public async Task<BarcodeTagDto> CreateTagAsync(string sku, CancellationToken ct)
    {
        var next = (await context.BarCodePool.MaxAsync(row => (int?)row.Id, ct) ?? 0) + 1;
        var barcode = sku;
        context.BarCodePool.Add(new BarCodePool
        {
            Id = next, TxNumber = barcode, Sku = sku,
            DateOfEntry = DateTime.UtcNow, Qty = 1,
        });
        await context.SaveChangesAsync(ct);
        return new BarcodeTagDto(barcode, sku, barcode, false);
    }

    private async Task<SkuNames> NamesAsync(CancellationToken ct)
    {
        var departments = await context.Departments.AsNoTracking()
            .ToDictionaryAsync(row => row.DepartmentCode, row => row.DepartmentName, ct);
        var classes = await context.Classes.AsNoTracking()
            .ToDictionaryAsync(row => $"{row.Department}/{row.ClassCode}", row => row.ClassName, ct);
        var categories = await context.Categories.AsNoTracking()
            .ToDictionaryAsync(row => $"{row.DepartmentCode}/{row.ClassCode}/{row.CategoryCode}",
                row => row.CategoryName, ct);
        var suppliers = await context.Suppliers.AsNoTracking()
            .ToDictionaryAsync(row => row.SupplierCode, row => row.SupplierName, ct);
        var brands = await context.Brands.AsNoTracking()
            .ToDictionaryAsync(row => row.BrandCode, row => row.BrandDescription, ct);
        var materials = await context.Materials.AsNoTracking()
            .ToDictionaryAsync(row => row.MaterialCode ?? string.Empty, row => row.MaterialDescription, ct);
        return new SkuNames(departments, classes, categories, suppliers, brands, materials);
    }

    private static CatalogueItemDto Map(Inventory row, SkuNames names) => new(
        row.Sku, row.Name, row.DepartmentCode, row.ClassCode, row.CategoryCode,
        row.SupplierCode, row.BrandCode, row.MaterialCode, row.InventoryLotFlag ?? false,
        row.RetailPriceFlag ?? false, row.WholesalePriceFlag ?? false, row.QtyTotalOnHand,
        row.Model, row.Color, row.Size, row.Bridge, row.Temple, row.Sphere,
        row.Cylinder, row.Diameter, row.BaseCurve, row.Remarks, row.ReorderLevel, row.ReorderQty,
        names.Departments.GetValueOrDefault(row.DepartmentCode),
        names.Classes.GetValueOrDefault($"{row.DepartmentCode}/{row.ClassCode}"),
        names.Categories.GetValueOrDefault($"{row.DepartmentCode}/{row.ClassCode}/{row.CategoryCode}"),
        names.Suppliers.GetValueOrDefault(row.SupplierCode),
        names.Brands.GetValueOrDefault(row.BrandCode),
        names.Materials.GetValueOrDefault(row.MaterialCode ?? string.Empty),
        row.QtySaleOrder ?? 0, row.QtyPurchaseOrder ?? 0, row.QtyHolded ?? 0,
        row.AverageCost.Amount, row.DateLastIssued, row.DateLastReceived);

    private sealed record SkuNames(
        Dictionary<string, string?> Departments,
        Dictionary<string, string?> Classes,
        Dictionary<string, string?> Categories,
        Dictionary<string, string?> Suppliers,
        Dictionary<string, string?> Brands,
        Dictionary<string, string?> Materials);
}
