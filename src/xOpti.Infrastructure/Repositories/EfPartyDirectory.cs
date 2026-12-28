using Microsoft.EntityFrameworkCore;
using xOpti.Application.Reference;
using xOpti.Infrastructure.Persistence;
using xOpti.Infrastructure.Persistence.Entities;

namespace xOpti.Infrastructure.Repositories;

public sealed class EfPartyDirectory(XOptiDbContext context) : IPartyDirectory
{
    public async Task<(IReadOnlyList<SupplierDto> Items, bool HasMore, int TotalCount)> PageSuppliersAsync(
        string? search, string? afterKey, int limit, int? page, string? sortBy,
        string? sortDirection, CancellationToken ct)
    {
        var retired = context.EntityRetirements
            .Where(row => row.EntityType == "Supplier").Select(row => row.EntityKey);
        var query = context.Suppliers.AsNoTracking().Where(row => !retired.Contains(row.SupplierCode));
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = $"%{search.Trim()}%";
            query = query.Where(row =>
                EF.Functions.ILike(row.SupplierName ?? string.Empty, term)
                || EF.Functions.ILike(row.SupplierCode, term)
                || EF.Functions.ILike(row.Phone ?? string.Empty, term)
                || EF.Functions.ILike(row.TollFreePhone1 ?? string.Empty, term)
                || EF.Functions.ILike(row.TollFreePhone2 ?? string.Empty, term));
        }

        var (cities, provinces, countries) = await LookupsAsync(ct);
        if (page.HasValue)
        {
            var all = await query.ToListAsync(ct);
            var mapped = all.Select(row => ToDto(row, cities, provinces, countries)).ToList();
            var key = (sortBy ?? "code").ToLowerInvariant();
            Func<SupplierDto, object?> selector = key switch
            {
                "name" => row => row.Name,
                "mainphonefax" => row => row.MainPhoneFax,
                "tollfreenumbers" => row => row.TollFreeNumbers,
                "contactperson" => row => row.ContactPerson,
                _ => row => row.SupplierCode,
            };
            var comparer = Comparer<object?>.Create((left, right) =>
                string.CompareOrdinal(left?.ToString() ?? string.Empty, right?.ToString() ?? string.Empty));
            var ordered = string.Equals(sortDirection, "desc", StringComparison.OrdinalIgnoreCase)
                ? mapped.OrderByDescending(selector, comparer)
                : mapped.OrderBy(selector, comparer);
            var sorted = ordered.ThenBy(row => row.SupplierCode, StringComparer.Ordinal).ToList();
            var total = sorted.Count;
            return (sorted.Skip((page.Value - 1) * limit).Take(limit).ToList(), false, total);
        }

        if (!string.IsNullOrEmpty(afterKey))
        {
            query = query.Where(row => row.SupplierCode.CompareTo(afterKey) > 0);
        }

        var rows = await query.OrderBy(row => row.SupplierCode).Take(limit + 1).ToListAsync(ct);
        var hasMore = rows.Count > limit;
        return (rows.Take(limit).Select(row => ToDto(row, cities, provinces, countries)).ToList(), hasMore, 0);
    }

    public async Task<SupplierDto?> GetSupplierAsync(string code, CancellationToken ct)
    {
        var row = await context.Suppliers.AsNoTracking()
            .SingleOrDefaultAsync(entry => entry.SupplierCode == code, ct);
        if (row is null) return null;
        var (cities, provinces, countries) = await LookupsAsync(ct);
        return ToDto(row, cities, provinces, countries);
    }

    private async Task<(Dictionary<int, City> Cities, Dictionary<string, Province> Provinces, Dictionary<string, Country> Countries)> LookupsAsync(CancellationToken ct)
    {
        var cities = await context.Cities.AsNoTracking().ToDictionaryAsync(row => row.Code, ct);
        var provinces = await context.Provinces.AsNoTracking().ToDictionaryAsync(row => row.ProvinceCode, ct);
        var countries = await context.Countries.AsNoTracking().ToDictionaryAsync(row => row.CountryCode, ct);
        return (cities, provinces, countries);
    }

    private static SupplierDto ToDto(
        Supplier row, Dictionary<int, City> cities, Dictionary<string, Province> provinces,
        Dictionary<string, Country> countries)
    {
        cities.TryGetValue(row.CityCode ?? 0, out var city);
        provinces.TryGetValue(row.Province ?? string.Empty, out var province);
        countries.TryGetValue(row.Country ?? string.Empty, out var country);
        return new SupplierDto(
            row.SupplierCode, row.SupplierName, row.CityCode, row.Province, row.Country,
            row.Phone, row.ContactPerson, row.CreditLimit, row.PaymentTerms,
            row.Address, row.PostCode, row.PhoneGenFax, row.PhoneAcDeptExt, row.PhoneAcDeptFax,
            row.PhoneSaleExt, row.PhoneSaleFax, row.PhoneServiceExt, row.PhoneServiceFax,
            row.AccountNo, row.DateStarted, row.Remarks, row.GstNumber, row.PstNumber,
            row.TollFreePhone1, row.TollFreePhone2, row.TollFreeFax1, row.TollFreeFax2,
            city?.CityName, province?.ProvinceName, country?.CountryName,
            country?.CountryPhoneCode, city?.CityPhoneCode);
    }

    public async Task<IReadOnlyList<DoctorDto>> PageDoctorsAsync(
        string? search, string? afterKey, int limit, bool includeRetired, CancellationToken ct)
    {
        var retiredKeys = await context.EntityRetirements.AsNoTracking()
            .Where(row => row.EntityType == "Doctor")
            .Select(row => row.EntityKey)
            .ToListAsync(ct);
        var retired = retiredKeys.ToHashSet(StringComparer.Ordinal);
        var query = context.Doctors.AsNoTracking().AsQueryable();
        if (!includeRetired)
            query = query.Where(row => !retired.Contains(row.Id.ToString()));
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = $"%{search.Trim()}%";
            query = query.Where(row => EF.Functions.ILike(row.DoctorName ?? string.Empty, term));
        }

        if (int.TryParse(afterKey, out var afterId))
        {
            query = query.Where(row => row.Id > afterId);
        }

        var rows = await query.OrderBy(row => row.Id).Take(limit).ToListAsync(ct);
        return rows.Select(row => Map(row, retired.Contains(row.Id.ToString()))).ToList();
    }

    public async Task<DoctorDto?> GetDoctorAsync(int id, CancellationToken ct)
    {
        var row = await context.Doctors.AsNoTracking()
            .SingleOrDefaultAsync(entry => entry.Id == id, ct);
        if (row is null) return null;
        var isRetired = await context.EntityRetirements.AnyAsync(entry =>
            entry.EntityType == "Doctor" && entry.EntityKey == id.ToString(), ct);
        return Map(row, isRetired);
    }

    private static DoctorDto Map(Doctor row, bool retired = false) => new(
        row.Id, row.DoctorName, row.Address, row.CityCode,
        row.Province, row.Country, row.Phone, row.PostalCode,
        row.Fax, row.Emergency, retired);

    public async Task<IReadOnlyList<SupplierContactDto>> ContactsAsync(string supplierCode, CancellationToken ct)
    {
        var rows = await context.SupplierContacts.AsNoTracking()
            .Where(row => row.SupCode == supplierCode)
            .OrderBy(row => row.LastName).ThenBy(row => row.FirstName)
            .ToListAsync(ct);
        return rows.Select(row => new SupplierContactDto(row.SupCode, row.FirstName, row.Initial,
            row.LastName, row.FullName, row.JobTitle, row.PhoneGeneralVoice, row.PhoneMobile)).ToList();
    }

    public Task<bool> SupplierExistsAsync(string code, CancellationToken ct) =>
        context.Suppliers.AnyAsync(row => row.SupplierCode == code, ct);

    public Task<bool> ContactExistsAsync(
        string code, string first, string initial, string last, CancellationToken ct) =>
        context.SupplierContacts.AnyAsync(row =>
            row.SupCode == code && row.FirstName == first && row.Initial == initial && row.LastName == last, ct);

    public async Task CreateSupplierAsync(SupplierDto supplier, CancellationToken ct)
    {
        var row = new Supplier { SupplierCode = supplier.SupplierCode };
        Apply(row, supplier);
        context.Suppliers.Add(row);
        await context.SaveChangesAsync(ct);
    }

    public async Task UpdateSupplierAsync(SupplierDto supplier, CancellationToken ct)
    {
        var row = await context.Suppliers.SingleAsync(
            entry => entry.SupplierCode == supplier.SupplierCode, ct);
        Apply(row, supplier);
        await context.SaveChangesAsync(ct);
    }

    private static void Apply(Supplier row, SupplierDto supplier)
    {
        row.SupplierName = supplier.Name;
        row.CityCode = supplier.CityCode;
        row.Province = supplier.Province;
        row.Country = supplier.Country;
        row.Phone = supplier.Phone;
        row.ContactPerson = supplier.ContactPerson;
        row.CreditLimit = supplier.CreditLimit;
        row.PaymentTerms = supplier.PaymentTerms;
        row.Address = supplier.Address;
        row.PostCode = supplier.PostCode;
        row.PhoneGenFax = supplier.PhoneGenFax;
        row.PhoneAcDeptExt = supplier.PhoneAcDeptExt;
        row.PhoneAcDeptFax = supplier.PhoneAcDeptFax;
        row.PhoneSaleExt = supplier.PhoneSaleExt;
        row.PhoneSaleFax = supplier.PhoneSaleFax;
        row.PhoneServiceExt = supplier.PhoneServiceExt;
        row.PhoneServiceFax = supplier.PhoneServiceFax;
        row.AccountNo = supplier.AccountNo;
        row.DateStarted = supplier.DateStarted;
        row.Remarks = supplier.Remarks;
        row.GstNumber = supplier.GstNumber;
        row.PstNumber = supplier.PstNumber;
        row.TollFreePhone1 = supplier.TollFreePhone1;
        row.TollFreePhone2 = supplier.TollFreePhone2;
        row.TollFreeFax1 = supplier.TollFreeFax1;
        row.TollFreeFax2 = supplier.TollFreeFax2;
    }

    public async Task RetireSupplierAsync(string code, string reason, string? actor, CancellationToken ct)
    {
        var existing = await context.EntityRetirements.FindAsync(new object[] { "Supplier", code }, ct);
        if (existing is null)
        {
            context.EntityRetirements.Add(new EntityRetirement
            {
                EntityType = "Supplier", EntityKey = code, Reason = reason,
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

    public async Task CreateDoctorAsync(DoctorDto doctor, CancellationToken ct)
    {
        context.Doctors.Add(new Doctor
        {
            Id = doctor.Id,
            DoctorName = doctor.Name,
            Address = doctor.Address,
            CityCode = doctor.CityCode,
            Province = doctor.Province,
            Country = doctor.Country,
            Phone = doctor.Phone,
            PostalCode = doctor.PostalCode,
            Fax = doctor.Fax,
            Emergency = doctor.Emergency,
        });
        await context.SaveChangesAsync(ct);
    }

    public async Task UpdateDoctorAsync(DoctorDto doctor, CancellationToken ct)
    {
        var row = await context.Doctors.SingleOrDefaultAsync(
            entry => entry.Id == doctor.Id, ct)
            ?? throw new InvalidOperationException($"Doctor {doctor.Id} was not found.");
        row.DoctorName = doctor.Name;
        row.Address = doctor.Address;
        row.CityCode = doctor.CityCode;
        row.Province = doctor.Province;
        row.Country = doctor.Country;
        row.Phone = doctor.Phone;
        row.PostalCode = doctor.PostalCode;
        row.Fax = doctor.Fax;
        row.Emergency = doctor.Emergency;
        await context.SaveChangesAsync(ct);
    }

    public async Task CreateContactAsync(SupplierContactDto contact, CancellationToken ct)
    {
        context.SupplierContacts.Add(new SupplierContact
        {
            SupCode = contact.SupplierCode,
            FirstName = contact.FirstName,
            Initial = contact.Initial,
            LastName = contact.LastName,
            FullName = contact.FullName,
            JobTitle = contact.JobTitle,
            PhoneGeneralVoice = contact.Phone,
        });
        await context.SaveChangesAsync(ct);
    }

    public async Task<int> NextDoctorIdAsync(CancellationToken ct) =>
        (await context.Doctors.MaxAsync(row => (int?)row.Id, ct) ?? 0) + 1;

    public Task<bool> BranchExistsAsync(string code, CancellationToken ct) =>
        context.Branches.AnyAsync(row => row.BranchCode == code, ct);

    public Task<int> BranchCountAsync(CancellationToken ct)
    {
        var retired = context.EntityRetirements
            .Where(row => row.EntityType == "Branch")
            .Select(row => row.EntityKey);
        return context.Branches.CountAsync(row => !retired.Contains(row.BranchCode), ct);
    }

    public Task<int> StaffScopedToBranchAsync(string code, CancellationToken ct) =>
        context.Users.CountAsync(user => user.DefaultBranchCode == code, ct);

    public Task<int> BranchInventoryRowsAsync(string code, CancellationToken ct) =>
        context.BranchInventory.CountAsync(row => row.BranchCode == code, ct);

    public async Task RetireBranchAsync(string code, string reason, string? actor, CancellationToken ct)
    {
        var existing = await context.EntityRetirements.FindAsync(new object[] { "Branch", code }, ct);
        if (existing is null)
        {
            context.EntityRetirements.Add(new EntityRetirement
            {
                EntityType = "Branch", EntityKey = code, Reason = reason,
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
}
