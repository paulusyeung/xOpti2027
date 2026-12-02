using Microsoft.EntityFrameworkCore;
using xOpti.Application.Reference;
using xOpti.Infrastructure.Persistence;
using xOpti.Infrastructure.Persistence.Entities;

namespace xOpti.Infrastructure.Repositories;

/// <summary>Read-only reference directory over the migrated public tables.</summary>
public sealed class EfReferenceDirectory(XOptiDbContext context) : IReferenceDirectory
{
    public async Task<(IReadOnlyList<ReferenceItemDto> Rows, int? TotalCount)> PageAsync(
        ReferenceKind kind,
        string? search,
        string? afterKey,
        int limit,
        string? country,
        bool includeRetired,
        int? page,
        string? sortBy,
        string? sortDirection,
        CancellationToken cancellationToken)
    {
        var retired = await context.EntityRetirements.AsNoTracking()
            .Where(row => row.EntityType == kind.ToString())
            .Select(row => row.EntityKey)
            .ToListAsync(cancellationToken);
        var retiredSet = retired.ToHashSet(StringComparer.Ordinal);

        IReadOnlyList<ReferenceItemDto> Mark(IReadOnlyList<ReferenceItemDto> rows) => rows
            .Select(row => row with { Retired = retiredSet.Contains(row.Key) })
            .Where(row => includeRetired || !row.Retired)
            .ToList();

        if (page.HasValue)
        {
            var all = await FetchAsync(kind, search, null, int.MaxValue, country, cancellationToken);
            var sorted = Sort(Mark(all), sortBy, sortDirection);
            var total = sorted.Count;
            return (sorted.Skip((page.Value - 1) * limit).Take(limit).ToList(), total);
        }

        var fetched = await FetchAsync(
            kind, search, afterKey, limit + retired.Count + 1, country, cancellationToken);
        return (Mark(fetched), null);
    }

    private static IReadOnlyList<ReferenceItemDto> Sort(
        IReadOnlyList<ReferenceItemDto> rows, string? sortBy, string? sortDirection)
    {
        var key = (sortBy ?? "Key").ToLowerInvariant();
        Func<ReferenceItemDto, object?> selector = key switch
        {
            "name" => row => row.Name,
            "parent" => row => row.Parent,
            "detail" => row => row.Detail,
            "phonecode" => row => row.PhoneCode,
            "departmentname" => row => row.DepartmentName,
            "classname" => row => row.ClassName,
            "costingmethod" => row => row.CostingMethod,
            "inventorymethod" => row => row.InventoryMethod,
            "taxmethod" => row => row.TaxMethod,
            "retired" => row => row.Retired,
            _ => row => row.Key,
        };
        var comparer = Comparer<object?>.Create((left, right) =>
            string.CompareOrdinal(left?.ToString() ?? string.Empty, right?.ToString() ?? string.Empty));
        var descending = string.Equals(sortDirection, "desc", StringComparison.OrdinalIgnoreCase);
        var ordered = descending
            ? rows.OrderByDescending(selector, comparer)
            : rows.OrderBy(selector, comparer);
        return ordered.ThenBy(row => row.Key, StringComparer.Ordinal).ToList();
    }

    private Task<IReadOnlyList<ReferenceItemDto>> FetchAsync(
        ReferenceKind kind,
        string? search,
        string? afterKey,
        int limit,
        string? country,
        CancellationToken cancellationToken) =>
        kind switch
        {
            ReferenceKind.City => CitiesAsync(search, afterKey, limit, cancellationToken),
            ReferenceKind.Province => ProvincesAsync(search, afterKey, limit, country, cancellationToken),
            ReferenceKind.Country => CountriesAsync(search, afterKey, limit, cancellationToken),
            ReferenceKind.Department => DepartmentsAsync(search, afterKey, limit, cancellationToken),
            ReferenceKind.Class => ClassesAsync(search, afterKey, limit, cancellationToken),
            ReferenceKind.Category => CategoriesAsync(search, afterKey, limit, cancellationToken),
            ReferenceKind.Brand => BrandsAsync(search, afterKey, limit, cancellationToken),
            ReferenceKind.Material => MaterialsAsync(search, afterKey, limit, cancellationToken),
            ReferenceKind.TaxMethod => TaxMethodsAsync(search, afterKey, limit, cancellationToken),
            ReferenceKind.CostingMethod => CostingMethodsAsync(search, afterKey, limit, cancellationToken),
            ReferenceKind.InventoryMethod => InventoryMethodsAsync(search, afterKey, limit, cancellationToken),
            ReferenceKind.PaymentMethod => PaymentMethodsAsync(search, afterKey, limit, cancellationToken),
            ReferenceKind.Add => AddCodesAsync(search, afterKey, limit, cancellationToken),
            ReferenceKind.Doctor => DoctorsAsync(search, afterKey, limit, cancellationToken),
            ReferenceKind.Branch => BranchesAsync(search, afterKey, limit, cancellationToken),
            ReferenceKind.JobTitle => JobTitlesAsync(search, afterKey, limit, cancellationToken),
            ReferenceKind.JobNature => JobNaturesAsync(search, afterKey, limit, cancellationToken),
            ReferenceKind.Salutation => SalutationsAsync(search, afterKey, limit, cancellationToken),
            _ => Task.FromResult<IReadOnlyList<ReferenceItemDto>>(Array.Empty<ReferenceItemDto>()),
        };

    private async Task<IReadOnlyList<ReferenceItemDto>> CitiesAsync(
        string? search, string? afterKey, int limit, CancellationToken ct)
    {
        var query = context.Cities.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = $"%{search.Trim()}%";
            query = query.Where(city => EF.Functions.ILike(city.CityName, term)
                || EF.Functions.ILike(city.Code.ToString(), term)
                || EF.Functions.ILike(city.ProvinceCode, term)
                || EF.Functions.ILike(city.CountryCode, term)
                || (city.CityPhoneCode != null && EF.Functions.ILike(city.CityPhoneCode, term)));
        }

        if (int.TryParse(afterKey, out var afterCode))
        {
            query = query.Where(city => city.Code > afterCode);
        }

        var rows = await query.OrderBy(city => city.Code).Take(limit).ToListAsync(ct);
        return rows.Select(city => new ReferenceItemDto(
            nameof(ReferenceKind.City),
            city.Code.ToString(),
            city.CityName,
            $"{city.ProvinceCode}/{city.CountryCode}",
            PhoneCode: city.CityPhoneCode)).ToList();
    }

    private async Task<IReadOnlyList<ReferenceItemDto>> ProvincesAsync(
        string? search, string? afterKey, int limit, string? country, CancellationToken ct)
    {
        var query = context.Provinces.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(country))
        {
            var countryCode = country.Trim().ToUpperInvariant();
            query = query.Where(row => context.Cities.Any(city =>
                city.CountryCode == countryCode && city.ProvinceCode == row.ProvinceCode));
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = $"%{search.Trim()}%";
            query = query.Where(row => EF.Functions.ILike(row.ProvinceName, term)
                || EF.Functions.ILike(row.ProvinceCode, term));
        }

        if (!string.IsNullOrEmpty(afterKey))
        {
            query = query.Where(row => row.ProvinceCode.CompareTo(afterKey) > 0);
        }

        var rows = await query.OrderBy(row => row.ProvinceCode).Take(limit).ToListAsync(ct);
        return rows.Select(row => new ReferenceItemDto(
            nameof(ReferenceKind.Province), row.ProvinceCode, row.ProvinceName)).ToList();
    }

    private async Task<IReadOnlyList<ReferenceItemDto>> CountriesAsync(
        string? search, string? afterKey, int limit, CancellationToken ct)
    {
        var query = context.Countries.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = $"%{search.Trim()}%";
            query = query.Where(row => EF.Functions.ILike(row.CountryName, term)
                || EF.Functions.ILike(row.CountryCode, term)
                || (row.CountryPhoneCode != null && EF.Functions.ILike(row.CountryPhoneCode, term)));
        }

        if (!string.IsNullOrEmpty(afterKey))
        {
            query = query.Where(row => row.CountryCode.CompareTo(afterKey) > 0);
        }

        var rows = await query.OrderBy(row => row.CountryCode).Take(limit).ToListAsync(ct);
        return rows.Select(row => new ReferenceItemDto(
            nameof(ReferenceKind.Country), row.CountryCode, row.CountryName,
            PhoneCode: row.CountryPhoneCode)).ToList();
    }

    private async Task<IReadOnlyList<ReferenceItemDto>> DepartmentsAsync(
        string? search, string? afterKey, int limit, CancellationToken ct)
    {
        var query = context.Departments.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = $"%{search.Trim()}%";
            query = query.Where(row => EF.Functions.ILike(row.DepartmentName ?? string.Empty, term)
                || EF.Functions.ILike(row.DepartmentCode, term));
        }

        if (!string.IsNullOrEmpty(afterKey))
        {
            query = query.Where(row => row.DepartmentCode.CompareTo(afterKey) > 0);
        }

        var rows = await query.OrderBy(row => row.DepartmentCode).Take(limit).ToListAsync(ct);
        return rows.Select(row => new ReferenceItemDto(
            nameof(ReferenceKind.Department), row.DepartmentCode, row.DepartmentName ?? row.DepartmentCode)).ToList();
    }

    private async Task<IReadOnlyList<ReferenceItemDto>> ClassesAsync(
        string? search, string? afterKey, int limit, CancellationToken ct)
    {
        var (afterDepartment, afterClass) = Split(afterKey);
        var query = context.Classes.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = $"%{search.Trim()}%";
            query = query.Where(row => EF.Functions.ILike(row.ClassName ?? string.Empty, term)
                || EF.Functions.ILike(row.ClassCode, term)
                || EF.Functions.ILike(row.Department, term));
        }

        if (afterDepartment is not null)
        {
            query = query.Where(row =>
                row.Department.CompareTo(afterDepartment) > 0
                || (row.Department == afterDepartment && row.ClassCode.CompareTo(afterClass) > 0));
        }

        var rows = await query
            .OrderBy(row => row.Department).ThenBy(row => row.ClassCode)
            .Take(limit).ToListAsync(ct);
        var departments = await context.Departments.AsNoTracking()
            .ToDictionaryAsync(row => row.DepartmentCode, row => row.DepartmentName, ct);
        return rows.Select(row => new ReferenceItemDto(
            nameof(ReferenceKind.Class),
            $"{row.Department}/{row.ClassCode}",
            row.ClassName ?? row.ClassCode,
            row.Department,
            departments.TryGetValue(row.Department, out var departmentName) && !string.IsNullOrWhiteSpace(departmentName)
                ? departmentName
                : null)).ToList();
    }

    private async Task<IReadOnlyList<ReferenceItemDto>> CategoriesAsync(
        string? search, string? afterKey, int limit, CancellationToken ct)
    {
        var parts = (afterKey ?? string.Empty).Split('/');
        string? afterDepartment = parts.Length == 3 ? parts[0] : null;
        string? afterClass = parts.Length == 3 ? parts[1] : null;
        string? afterCategory = parts.Length == 3 ? parts[2] : null;

        var query = context.Categories.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = $"%{search.Trim()}%";
            query = query.Where(row => EF.Functions.ILike(row.CategoryName ?? string.Empty, term)
                || EF.Functions.ILike(row.CategoryCode, term)
                || EF.Functions.ILike(row.DepartmentCode, term)
                || EF.Functions.ILike(row.ClassCode, term));
        }

        if (afterDepartment is not null)
        {
            query = query.Where(row =>
                row.DepartmentCode.CompareTo(afterDepartment) > 0
                || (row.DepartmentCode == afterDepartment && row.ClassCode.CompareTo(afterClass) > 0)
                || (row.DepartmentCode == afterDepartment && row.ClassCode == afterClass
                    && row.CategoryCode.CompareTo(afterCategory) > 0));
        }

        var rows = await query
            .OrderBy(row => row.DepartmentCode).ThenBy(row => row.ClassCode).ThenBy(row => row.CategoryCode)
            .Take(limit).ToListAsync(ct);
        var departments = await context.Departments.AsNoTracking()
            .ToDictionaryAsync(row => row.DepartmentCode, row => row.DepartmentName, ct);
        var classes = await context.Classes.AsNoTracking()
            .ToDictionaryAsync(row => $"{row.Department}/{row.ClassCode}", row => row.ClassName, ct);
        var costingNames = await context.Set<CostingMethod>().AsNoTracking()
            .ToDictionaryAsync(row => row.CostingCode, row => row.CostingName, ct);
        var inventoryNames = await context.Set<InventoryMethod>().AsNoTracking()
            .ToDictionaryAsync(row => row.InventoryMethodCode, row => row.InventoryMethodName, ct);
        var taxNames = await context.TaxMethods.AsNoTracking()
            .ToDictionaryAsync(row => row.TaxCode, row => row.TaxName, ct);
        return rows.Select(row => new ReferenceItemDto(
            nameof(ReferenceKind.Category),
            $"{row.DepartmentCode}/{row.ClassCode}/{row.CategoryCode}",
            row.CategoryName ?? row.CategoryCode,
            $"{row.DepartmentCode}/{row.ClassCode}",
            CostingMethod: costingNames.GetValueOrDefault(row.CostingMethod),
            InventoryMethod: inventoryNames.GetValueOrDefault(row.InventoryMethod),
            TaxMethod: taxNames.GetValueOrDefault(row.TaxMethod),
            DepartmentName: departments.GetValueOrDefault(row.DepartmentCode),
            ClassName: classes.GetValueOrDefault($"{row.DepartmentCode}/{row.ClassCode}"))).ToList();
    }

    private async Task<IReadOnlyList<ReferenceItemDto>> BrandsAsync(
        string? search, string? afterKey, int limit, CancellationToken ct)
    {
        var query = context.Brands.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = $"%{search.Trim()}%";
            query = query.Where(row => EF.Functions.ILike(row.BrandDescription ?? string.Empty, term)
                || EF.Functions.ILike(row.BrandCode, term));
        }

        if (!string.IsNullOrEmpty(afterKey))
        {
            query = query.Where(row => row.BrandCode.CompareTo(afterKey) > 0);
        }

        var rows = await query.OrderBy(row => row.BrandCode).Take(limit).ToListAsync(ct);
        return rows.Select(row => new ReferenceItemDto(
            nameof(ReferenceKind.Brand), row.BrandCode, row.BrandDescription ?? row.BrandCode)).ToList();
    }

    private async Task<IReadOnlyList<ReferenceItemDto>> MaterialsAsync(
        string? search, string? afterKey, int limit, CancellationToken ct)
    {
        var query = context.Materials.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = $"%{search.Trim()}%";
            query = query.Where(row => EF.Functions.ILike(row.MaterialDescription ?? string.Empty, term)
                || EF.Functions.ILike(row.MaterialCode, term));
        }

        if (!string.IsNullOrEmpty(afterKey))
        {
            query = query.Where(row => row.MaterialCode.CompareTo(afterKey) > 0);
        }

        var rows = await query.OrderBy(row => row.MaterialCode).Take(limit).ToListAsync(ct);
        return rows.Select(row => new ReferenceItemDto(
            nameof(ReferenceKind.Material), row.MaterialCode, row.MaterialDescription ?? row.MaterialCode)).ToList();
    }

    private async Task<IReadOnlyList<ReferenceItemDto>> TaxMethodsAsync(
        string? search, string? afterKey, int limit, CancellationToken ct)
    {
        var query = context.TaxMethods.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = $"%{search.Trim()}%";
            query = query.Where(row => EF.Functions.ILike(row.TaxName, term)
                || EF.Functions.ILike(row.TaxCode, term));
        }

        if (!string.IsNullOrEmpty(afterKey))
        {
            query = query.Where(row => row.TaxCode.CompareTo(afterKey) > 0);
        }

        var rows = await query.OrderBy(row => row.TaxCode).Take(limit).ToListAsync(ct);
        return rows.Select(row => new ReferenceItemDto(
            nameof(ReferenceKind.TaxMethod), row.TaxCode, row.TaxName)).ToList();
    }

    private async Task<IReadOnlyList<ReferenceItemDto>> CostingMethodsAsync(
        string? search, string? afterKey, int limit, CancellationToken ct)
    {
        var query = context.Set<CostingMethod>().AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = $"%{search.Trim()}%";
            query = query.Where(row => EF.Functions.ILike(row.CostingName, term)
                || EF.Functions.ILike(row.CostingCode, term));
        }

        if (!string.IsNullOrEmpty(afterKey))
        {
            query = query.Where(row => row.CostingCode.CompareTo(afterKey) > 0);
        }

        var rows = await query.OrderBy(row => row.CostingCode).Take(limit).ToListAsync(ct);
        return rows.Select(row => new ReferenceItemDto(
            nameof(ReferenceKind.CostingMethod), row.CostingCode, row.CostingName)).ToList();
    }

    private async Task<IReadOnlyList<ReferenceItemDto>> InventoryMethodsAsync(
        string? search, string? afterKey, int limit, CancellationToken ct)
    {
        var query = context.Set<InventoryMethod>().AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = $"%{search.Trim()}%";
            query = query.Where(row => EF.Functions.ILike(row.InventoryMethodName, term)
                || EF.Functions.ILike(row.InventoryMethodCode, term));
        }

        if (!string.IsNullOrEmpty(afterKey))
        {
            query = query.Where(row => row.InventoryMethodCode.CompareTo(afterKey) > 0);
        }

        var rows = await query.OrderBy(row => row.InventoryMethodCode).Take(limit).ToListAsync(ct);
        return rows.Select(row => new ReferenceItemDto(
            nameof(ReferenceKind.InventoryMethod), row.InventoryMethodCode, row.InventoryMethodName)).ToList();
    }

    private async Task<IReadOnlyList<ReferenceItemDto>> PaymentMethodsAsync(
        string? search, string? afterKey, int limit, CancellationToken ct)
    {
        var query = context.PaymentMethods.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = $"%{search.Trim()}%";
            query = query.Where(row =>
                EF.Functions.ILike(row.PaymentNameLong, term)
                || EF.Functions.ILike(row.PaymentNameShort, term)
                || EF.Functions.ILike(row.PaymentCode, term));
        }

        if (!string.IsNullOrEmpty(afterKey))
        {
            query = query.Where(row => row.PaymentCode.CompareTo(afterKey) > 0);
        }

        var rows = await query.OrderBy(row => row.PaymentCode).Take(limit).ToListAsync(ct);
        return rows.Select(row => new ReferenceItemDto(
            nameof(ReferenceKind.PaymentMethod),
            row.PaymentCode,
            row.PaymentNameLong,
            Detail: $"{row.PaymentNameShort} rate {row.ExchangeRate}")).ToList();
    }

    private async Task<IReadOnlyList<ReferenceItemDto>> AddCodesAsync(
        string? search, string? afterKey, int limit, CancellationToken ct)
    {
        var query = context.AddCodes.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = $"%{search.Trim()}%";
            query = query.Where(row => EF.Functions.ILike(row.AddDescription ?? string.Empty, term)
                || EF.Functions.ILike(row.AddCodeValue, term));
        }

        if (!string.IsNullOrEmpty(afterKey))
        {
            query = query.Where(row => row.AddCodeValue.CompareTo(afterKey) > 0);
        }

        var rows = await query.OrderBy(row => row.AddCodeValue).Take(limit).ToListAsync(ct);
        return rows.Select(row => new ReferenceItemDto(
            nameof(ReferenceKind.Add), row.AddCodeValue, row.AddDescription ?? row.AddCodeValue)).ToList();
    }

    private async Task<IReadOnlyList<ReferenceItemDto>> DoctorsAsync(
        string? search, string? afterKey, int limit, CancellationToken ct)
    {
        var query = context.Doctors.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = $"%{search.Trim()}%";
            query = query.Where(row => EF.Functions.ILike(row.DoctorName ?? string.Empty, term)
                || EF.Functions.ILike(row.Id.ToString(), term)
                || EF.Functions.ILike(row.Address ?? string.Empty, term));
        }

        if (int.TryParse(afterKey, out var afterId))
        {
            query = query.Where(row => row.Id > afterId);
        }

        var rows = await query.OrderBy(row => row.Id).Take(limit).ToListAsync(ct);
        return rows.Select(row => new ReferenceItemDto(
            nameof(ReferenceKind.Doctor), row.Id.ToString(),
            row.DoctorName ?? row.Id.ToString(), Detail: row.Address)).ToList();
    }

    private async Task<IReadOnlyList<ReferenceItemDto>> BranchesAsync(
        string? search, string? afterKey, int limit, CancellationToken ct)
    {
        var query = context.Branches.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = $"%{search.Trim()}%";
            query = query.Where(row => EF.Functions.ILike(row.BranchName, term)
                || EF.Functions.ILike(row.BranchCode, term)
                || EF.Functions.ILike(row.City ?? string.Empty, term)
                || EF.Functions.ILike(row.Phone ?? string.Empty, term));
        }

        if (!string.IsNullOrEmpty(afterKey))
        {
            query = query.Where(row => row.BranchCode.CompareTo(afterKey) > 0);
        }

        var rows = await query.OrderBy(row => row.BranchCode).Take(limit).ToListAsync(ct);
        return rows.Select(row => new ReferenceItemDto(
            nameof(ReferenceKind.Branch), row.BranchCode, row.BranchName,
            row.City, row.Phone)).ToList();
    }

    private async Task<IReadOnlyList<ReferenceItemDto>> JobTitlesAsync(
        string? search, string? afterKey, int limit, CancellationToken ct)
    {
        var query = context.JobTitles.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = $"%{search.Trim()}%";
            query = query.Where(row => EF.Functions.ILike(row.JobTitleName, term)
                || EF.Functions.ILike(row.JobTitleCode, term));
        }

        if (!string.IsNullOrEmpty(afterKey))
        {
            query = query.Where(row => row.JobTitleCode.CompareTo(afterKey) > 0);
        }

        var rows = await query.OrderBy(row => row.JobTitleCode).Take(limit).ToListAsync(ct);
        return rows.Select(row => new ReferenceItemDto(
            nameof(ReferenceKind.JobTitle), row.JobTitleCode, row.JobTitleName)).ToList();
    }

    private async Task<IReadOnlyList<ReferenceItemDto>> JobNaturesAsync(
        string? search, string? afterKey, int limit, CancellationToken ct)
    {
        var query = context.JobNatures.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = $"%{search.Trim()}%";
            query = query.Where(row => EF.Functions.ILike(row.Name, term)
                || EF.Functions.ILike(row.Code, term));
        }

        if (!string.IsNullOrEmpty(afterKey))
        {
            query = query.Where(row => row.Code.CompareTo(afterKey) > 0);
        }

        var rows = await query.OrderBy(row => row.Code).Take(limit).ToListAsync(ct);
        return rows.Select(row => new ReferenceItemDto(
            nameof(ReferenceKind.JobNature), row.Code, row.Name)).ToList();
    }

    private async Task<IReadOnlyList<ReferenceItemDto>> SalutationsAsync(
        string? search, string? afterKey, int limit, CancellationToken ct)
    {
        var query = context.Salutations.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = $"%{search.Trim()}%";
            query = query.Where(row => EF.Functions.ILike(row.Value, term));
        }

        if (!string.IsNullOrEmpty(afterKey))
        {
            query = query.Where(row => row.Value.CompareTo(afterKey) > 0);
        }

        var rows = await query.OrderBy(row => row.Value).Take(limit).ToListAsync(ct);
        return rows.Select(row => new ReferenceItemDto(
            nameof(ReferenceKind.Salutation), row.Value, row.Value)).ToList();
    }

    private static (string? Department, string Class) Split(string? key)
    {
        if (string.IsNullOrEmpty(key))
        {
            return (null, string.Empty);
        }

        var parts = key.Split('/', 2);
        return parts.Length == 2 ? (parts[0], parts[1]) : (null, string.Empty);
    }
}
