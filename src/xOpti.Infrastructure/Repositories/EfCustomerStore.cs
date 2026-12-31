using Microsoft.EntityFrameworkCore;
using xOpti.Application.Customers;
using xOpti.Application.Pipeline;
using xOpti.Domain.Values;
using xOpti.Infrastructure.Persistence;
using xOpti.Infrastructure.Persistence.Entities;

namespace xOpti.Infrastructure.Repositories;

public sealed class EfCustomerStore(XOptiDbContext context) : ICustomerStore
{
    public async Task<CustomerDetailDto?> GetAsync(int customerId, CancellationToken ct)
    {
        var canonicalId = await ResolveCanonicalIdAsync(customerId, ct);
        if (canonicalId is null) return null;
        var customer = await context.Customers.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == canonicalId, ct);
        return customer is null ? null : await MapAsync(customer, ct);
    }

    public async Task<int?> ResolveCanonicalIdAsync(int customerId, CancellationToken ct)
    {
        var alias = await context.CustomerAliases.AsNoTracking()
            .SingleOrDefaultAsync(row => row.AliasId == customerId, ct);
        var resolved = alias?.CanonicalId ?? customerId;
        if (alias is not null)
        {
            var next = await context.CustomerAliases.AsNoTracking()
                .SingleOrDefaultAsync(row => row.AliasId == resolved, ct);
            if (next is not null) return await ResolveCanonicalIdAsync(next.CanonicalId, ct);
        }
        return await context.Customers.AnyAsync(row => row.Id == resolved, ct) ? resolved : null;
    }

    public async Task<IReadOnlyList<int>> ResolveGroupIdsAsync(int canonicalId, CancellationToken ct)
    {
        var ids = new List<int> { canonicalId };
        var frontier = new List<int> { canonicalId };
        while (frontier.Count > 0)
        {
            var current = frontier.ToList();
            var aliases = await context.CustomerAliases.AsNoTracking()
                .Where(row => current.Contains(row.CanonicalId))
                .Select(row => row.AliasId).ToListAsync(ct);
            var newIds = aliases.Where(id => !ids.Contains(id)).ToList();
            ids.AddRange(newIds);
            frontier = newIds;
        }
        return ids;
    }

    public async Task<CustomerBalanceDto?> GetBalanceAsync(int canonicalId, CancellationToken ct)
    {
        var customer = await context.Customers.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == canonicalId, ct);
        if (customer is null) return null;
        var ids = await ResolveGroupIdsAsync(canonicalId, ct);
        var headers = await context.TxHeaders.AsNoTracking()
            .Where(row => ids.Contains(row.CustomerId)).ToListAsync(ct);
        var numbers = headers.Select(row => row.TxNumber).ToList();
        var payments = await context.TxPayments.AsNoTracking()
            .Where(row => numbers.Contains(row.TxNumber) && row.Type != "D")
            .Select(row => row.TotalThisPay.Amount).ToListAsync(ct);
        var charges = headers.Where(row => row.TxType == TransactionType.RetailInvoice)
            .Sum(row => row.TotalAmount.Amount);
        var refunds = headers.Where(row => row.TxType == TransactionType.RetailRefund)
            .Sum(row => row.TotalAmount.Amount);
        var paid = payments.Sum();
        var balance = decimal.Round(charges + refunds - paid, 4);
        return new CustomerBalanceDto(canonicalId, decimal.Round(charges, 4),
            decimal.Round(paid, 4), decimal.Round(refunds, 4), balance,
            customer.CreditLimit.Amount, balance > customer.CreditLimit.Amount);
    }

    public async Task<IReadOnlyList<CustomerPurchaseDto>> GetHistoryAsync(
        IReadOnlyList<int> customerIds, DateOnly? from, DateOnly? to, CancellationToken ct)
    {
        var query = context.TxHeaders.AsNoTracking()
            .Where(row => customerIds.Contains(row.CustomerId)
                && (row.TxType == TransactionType.RetailInvoice
                    || row.TxType == TransactionType.RetailRefund
                    || row.TxType == TransactionType.SalesOrder));
        if (from is not null)
        {
            var start = new DateTimeOffset(from.Value.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
            query = query.Where(row => row.DateOfEntry >= start);
        }
        if (to is not null)
        {
            var end = new DateTimeOffset(to.Value.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
            query = query.Where(row => row.DateOfEntry < end);
        }

        var headers = await query.OrderBy(row => row.DateOfEntry).ThenBy(row => row.TxNumber).ToListAsync(ct);
        var numbers = headers.Select(row => row.TxNumber).ToList();
        var payments = await context.TxPayments.AsNoTracking()
            .Where(row => numbers.Contains(row.TxNumber) && row.Type != "D")
            .Select(row => new { row.TxNumber, row.TotalThisPay.Amount }).ToListAsync(ct);
        // Mirrors public.qry_s_order_simple: tx_sale_person joined to staff for the name,
        // with particulars carried on tx_header.
        var salesPeople = await
            (from link in context.TxSalePersons.AsNoTracking()
             join staff in context.LegacyStaff.AsNoTracking()
                 on link.StaffCode equals staff.StaffCode into matches
             from staff in matches.DefaultIfEmpty()
             where numbers.Contains(link.TxNumber)
             select new { link.TxNumber, Name = staff.StaffFullName })
            .ToListAsync(ct);
        var salesPersonByTx = salesPeople
            .GroupBy(row => row.TxNumber)
            .ToDictionary(row => row.Key, row => row.First().Name);
        return headers.Select(header => new CustomerPurchaseDto(
            header.TxNumber, header.TxType.ToLegacyCode(), header.DateOfEntry,
            header.TotalSale.Amount, header.TaxA.Amount, header.TaxB.Amount,
            header.TotalAmount.Amount,
            decimal.Round(payments.Where(row => row.TxNumber == header.TxNumber).Sum(row => row.Amount), 4),
            header.Status, header.RefNumber,
            SalesDocumentStatus.Describe(header.TxType.ToLegacyCode(), header.Status),
            salesPersonByTx.GetValueOrDefault(header.TxNumber),
            header.Particulars)).ToList();
    }

    public async Task<(IReadOnlyList<CustomerSummaryDto> Items, bool HasMore, int TotalCount)> SearchAsync(
        string? search, int? afterId, int limit, int? page, string? sortBy,
        string? sortDirection, CancellationToken ct)
    {
        var query = context.Customers.AsNoTracking()
            .Where(row => !context.CustomerAliases.Any(alias => alias.AliasId == row.Id));
        var retiredKeys = await context.EntityRetirements.AsNoTracking()
            .Where(row => row.EntityType == "Customer")
            .Select(row => row.EntityKey)
            .ToListAsync(ct);
        var retiredIds = retiredKeys
            .Select(key => int.TryParse(key, out var id) ? (int?)id : null)
            .Where(id => id.HasValue).Select(id => id!.Value).ToList();
        if (retiredIds.Count > 0) query = query.Where(row => !retiredIds.Contains(row.Id));
        if (afterId is not null) query = query.Where(row => row.Id > afterId);
        var term = search?.Trim() ?? string.Empty;
        if (term.Length > 0)
        {
            var pattern = $"%{term}%";
            query = query.Where(row =>
                EF.Functions.ILike(row.FullName ?? string.Empty, pattern)
                || EF.Functions.ILike(row.FirstName ?? string.Empty, pattern)
                || EF.Functions.ILike(row.LastName ?? string.Empty, pattern)
                || EF.Functions.ILike(row.HomePhone ?? string.Empty, pattern)
                || EF.Functions.ILike(row.BizPhone ?? string.Empty, pattern)
                || EF.Functions.ILike(row.HomeAddress ?? string.Empty, pattern)
                || EF.Functions.ILike(row.Cellular ?? string.Empty, pattern)
                || EF.Functions.ILike(row.Email ?? string.Empty, pattern)
                || EF.Functions.ILike(row.VipCode ?? string.Empty, pattern)
                || row.Id.ToString() == term);
        }

        if (page.HasValue)
        {
            var all = await query.ToListAsync(ct);
            var mapped = all.Select(ToSummary).ToList();
            var key = (sortBy ?? "id").ToLowerInvariant();
            Func<CustomerSummaryDto, object?> selector = key switch
            {
                "vipcode" => row => row.VipCode,
                "firstname" => row => row.FirstName,
                "lastname" => row => row.LastName,
                "displayname" => row => row.DisplayName,
                "homephone" => row => row.HomePhone,
                "workphone" => row => row.BizPhone,
                "cellular" => row => row.Cellular,
                "homeaddress" => row => row.HomeAddress,
                "email" => row => row.Email,
                "homecity" => row => row.HomeCity,
                _ => row => row.Id,
            };
            var comparer = Comparer<object?>.Create((left, right) =>
                string.CompareOrdinal(left?.ToString() ?? string.Empty, right?.ToString() ?? string.Empty));
            var ordered = string.Equals(sortDirection, "desc", StringComparison.OrdinalIgnoreCase)
                ? mapped.OrderByDescending(selector, comparer)
                : mapped.OrderBy(selector, comparer);
            var sorted = ordered.ThenBy(row => row.Id).ToList();
            var totalCount = sorted.Count;
            var paged = sorted.Skip((page.Value - 1) * limit).Take(limit).ToList();
            return (paged, false, totalCount);
        }

        var rows = await query.OrderBy(row => row.Id).Take(limit + 1).ToListAsync(ct);
        var hasMore = rows.Count > limit;
        var pageRows = hasMore ? rows.Take(limit).ToList() : rows;
        return (pageRows.Select(ToSummary).ToList(), hasMore, 0);
    }

    private static CustomerSummaryDto ToSummary(Customer row) => new(
        row.Id, row.VipCode, row.FullName, row.HomePhone ?? row.Cellular, row.Email,
        row.HomeCity.ToString(), row.VipCode, row.FirstName, row.LastName, row.BizPhone,
        row.Cellular, row.HomeAddress, row.Remarks);

    public async Task<IReadOnlyList<CustomerDuplicateDto>> FindDuplicatesAsync(
        CustomerInput input, int? excludeCustomerId, CancellationToken ct)
    {
        var name = (input.FullName
            ?? string.Join(' ', new[] { input.FirstName, input.LastName }
                .Where(part => !string.IsNullOrWhiteSpace(part)))).Trim();
        var rows = await context.Customers.AsNoTracking()
            .Where(row => excludeCustomerId == null || row.Id != excludeCustomerId)
            .Where(row =>
                (name.Length > 0 && row.FullName != null
                    && row.FullName.ToLower() == name.ToLower())
                || (input.HomePhone != null && input.HomePhone.Length > 0
                    && (row.HomePhone == input.HomePhone || row.Cellular == input.HomePhone))
                || (input.Email != null && input.Email.Length > 0
                    && row.Email != null && row.Email.ToLower() == input.Email.ToLower()))
            .OrderBy(row => row.Id).Take(10).ToListAsync(ct);
        return rows.Select(row => new CustomerDuplicateDto(row.Id, row.FullName, row.HomePhone,
            row.Email,
            row.FullName?.ToLower() == name.ToLower() ? "name"
                : input.HomePhone?.Length > 0 ? "phone" : "email")).ToList();
    }

    public async Task<int> CreateAsync(CustomerInput input, CancellationToken ct)
    {
        var id = await context.Database
            .SqlQuery<int>($"SELECT nextval('public.customer_id_seq')::int AS \"Value\"")
            .SingleAsync(ct);
        var customer = new Customer { Id = id };
        Apply(customer, input);
        context.Customers.Add(customer);
        if (!await context.CustomerAccounts.AnyAsync(row => row.CustomerId == id, ct))
            context.CustomerAccounts.Add(new CustomerAccount
            {
                CustomerId = id, JointDate = input.JointDate,
            });
        await ApplyMedicalAsync(id, input, ct);
        await context.SaveChangesAsync(ct);
        return id;
    }

    public async Task UpdateAsync(int customerId, CustomerInput input, CancellationToken ct)
    {
        var customer = await context.Customers.SingleOrDefaultAsync(row => row.Id == customerId, ct)
            ?? throw Validation("CustomerId", "not-found", "Customer was not found.");
        Apply(customer, input);
        var account = await context.CustomerAccounts.SingleOrDefaultAsync(row => row.CustomerId == customerId, ct);
        if (account is null)
        {
            context.CustomerAccounts.Add(new CustomerAccount
            {
                CustomerId = customerId, JointDate = input.JointDate,
            });
        }
        else
        {
            account.JointDate = input.JointDate;
        }
        await ApplyMedicalAsync(customerId, input, ct);
        await context.SaveChangesAsync(ct);
    }

    private async Task ApplyMedicalAsync(int customerId, CustomerInput input, CancellationToken ct)
    {
        var medical = await context.CustomerMedicals.SingleOrDefaultAsync(
            row => row.CustomerId == customerId, ct);
        if (medical is null)
        {
            if (string.IsNullOrWhiteSpace(input.InsMaturityDate)) return;
            medical = new CustomerMedical { CustomerId = customerId };
            context.CustomerMedicals.Add(medical);
        }
        medical.InsMaturityDate = string.IsNullOrWhiteSpace(input.InsMaturityDate)
            ? null
            : DateTimeOffset.TryParse(input.InsMaturityDate,
                System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.AssumeUniversal, out var parsed)
                ? parsed
                : throw Validation("InsMaturityDate", "invalid-date", "Insurance maturity date must be a valid date.");
    }

    public async Task<LegacyPrescriptionCodingDto> GetPrescriptionCodingAsync(
        int customerId, CancellationToken ct)
    {
        var doctorNames = await context.Doctors.AsNoTracking()
            .ToDictionaryAsync(row => row.Id, row => row.DoctorName, ct);
        string? DoctorName(int id) => doctorNames.TryGetValue(id, out var name) ? name : null;

        var contact = await context.CustomerPresContacts.AsNoTracking()
            .SingleOrDefaultAsync(row => row.CustomerId == customerId, ct);
        var lens = await context.CustomerPresLenses.AsNoTracking()
            .SingleOrDefaultAsync(row => row.CustomerId == customerId, ct);

        return new LegacyPrescriptionCodingDto(
            contact is null ? null : new LegacyContactPrescriptionDto(
                contact.IssuedOn, contact.IssuedByDr, DoctorName(contact.IssuedByDr),
                contact.RightSphere, contact.RightCylinder, contact.RightAxis,
                contact.RightKReadingV, contact.RightKReadingH, contact.RightPalp,
                contact.RightCorn, contact.RightPupil,
                contact.LeftSphere, contact.LeftCylinder, contact.LeftAxis,
                contact.LeftKReadingV, contact.LeftKReadingH, contact.LeftPalp,
                contact.LeftCorn, contact.LeftPupil,
                contact.History, contact.Medical, contact.Allergy, contact.Reason,
                contact.Evaluation, contact.Test),
            lens is null ? null : new LegacyLensPrescriptionDto(
                lens.IssuedOn, lens.IssuedByDr, DoctorName(lens.IssuedByDr),
                lens.RightSphere, lens.RightCylinder, lens.RightAxis,
                lens.RightPdDist, lens.RightPdNear, lens.RightPrism, lens.RightAdd, lens.RightPupil,
                lens.LeftSphere, lens.LeftCylinder, lens.LeftAxis,
                lens.LeftPdDist, lens.LeftPdNear, lens.LeftPrism, lens.LeftAdd, lens.LeftPupil));
    }

    public async Task SavePrescriptionCodingAsync(
        int customerId, LegacyPrescriptionCodingInput input, CancellationToken ct)
    {
        if (!await context.Customers.AnyAsync(row => row.Id == customerId, ct))
            throw Validation("CustomerId", "not-found", "Customer was not found.");

        var contact = await context.CustomerPresContacts.SingleOrDefaultAsync(
            row => row.CustomerId == customerId, ct);
        if (contact is null)
        {
            contact = new CustomerPresContact { CustomerId = customerId };
            context.CustomerPresContacts.Add(contact);
        }
        var c = input.Contact;
        contact.IssuedOn = c.IssuedOn;
        contact.IssuedByDr = c.IssuedByDr;
        contact.RightSphere = c.RightPower;
        contact.RightCylinder = c.RightCylinder;
        contact.RightAxis = c.RightAxis;
        contact.RightKReadingV = c.RightKReadingV;
        contact.RightKReadingH = c.RightKReadingH;
        contact.RightPalp = c.RightPalp;
        contact.RightCorn = c.RightCorn;
        contact.RightPupil = c.RightPupil;
        contact.LeftSphere = c.LeftPower;
        contact.LeftCylinder = c.LeftCylinder;
        contact.LeftAxis = c.LeftAxis;
        contact.LeftKReadingV = c.LeftKReadingV;
        contact.LeftKReadingH = c.LeftKReadingH;
        contact.LeftPalp = c.LeftPalp;
        contact.LeftCorn = c.LeftCorn;
        contact.LeftPupil = c.LeftPupil;
        contact.History = c.History;
        contact.Medical = c.Medical;
        contact.Allergy = c.Allergy;
        contact.Reason = c.Reason;
        contact.Evaluation = c.Evaluation;
        contact.Test = c.Test;

        var lens = await context.CustomerPresLenses.SingleOrDefaultAsync(
            row => row.CustomerId == customerId, ct);
        if (lens is null)
        {
            lens = new CustomerPresLens { CustomerId = customerId };
            context.CustomerPresLenses.Add(lens);
        }
        var l = input.Lens;
        lens.IssuedOn = l.IssuedOn;
        lens.IssuedByDr = l.IssuedByDr;
        lens.RightSphere = l.RightSphere;
        lens.RightCylinder = l.RightCylinder;
        lens.RightAxis = l.RightAxis;
        lens.RightPdDist = l.RightPdDist;
        lens.RightPdNear = l.RightPdNear;
        lens.RightPrism = l.RightPrism;
        lens.RightAdd = l.RightAdd;
        lens.RightPupil = l.RightPupil;
        lens.LeftSphere = l.LeftSphere;
        lens.LeftCylinder = l.LeftCylinder;
        lens.LeftAxis = l.LeftAxis;
        lens.LeftPdDist = l.LeftPdDist;
        lens.LeftPdNear = l.LeftPdNear;
        lens.LeftPrism = l.LeftPrism;
        lens.LeftAdd = l.LeftAdd;
        lens.LeftPupil = l.LeftPupil;

        await context.SaveChangesAsync(ct);
    }

    public async Task SaveLensPrescriptionCodingAsync(
        int customerId, LegacyLensPrescriptionInput input, CancellationToken ct)
    {
        if (!await context.Customers.AnyAsync(row => row.Id == customerId, ct))
            throw Validation("CustomerId", "not-found", "Customer was not found.");

        var lens = await context.CustomerPresLenses.SingleOrDefaultAsync(
            row => row.CustomerId == customerId, ct);
        if (lens is null)
        {
            lens = new CustomerPresLens { CustomerId = customerId };
            context.CustomerPresLenses.Add(lens);
        }

        lens.IssuedOn = input.IssuedOn;
        lens.IssuedByDr = input.IssuedByDr;
        lens.RightSphere = input.RightSphere;
        lens.RightCylinder = input.RightCylinder;
        lens.RightAxis = input.RightAxis;
        lens.RightPdDist = input.RightPdDist;
        lens.RightPdNear = input.RightPdNear;
        lens.RightPrism = input.RightPrism;
        lens.RightAdd = input.RightAdd;
        lens.RightPupil = input.RightPupil;
        lens.LeftSphere = input.LeftSphere;
        lens.LeftCylinder = input.LeftCylinder;
        lens.LeftAxis = input.LeftAxis;
        lens.LeftPdDist = input.LeftPdDist;
        lens.LeftPdNear = input.LeftPdNear;
        lens.LeftPrism = input.LeftPrism;
        lens.LeftAdd = input.LeftAdd;
        lens.LeftPupil = input.LeftPupil;

        await context.SaveChangesAsync(ct);
    }

    public async Task SaveContactPrescriptionCodingAsync(
        int customerId, LegacyContactPrescriptionInput input, CancellationToken ct)
    {
        if (!await context.Customers.AnyAsync(row => row.Id == customerId, ct))
            throw Validation("CustomerId", "not-found", "Customer was not found.");

        var contact = await context.CustomerPresContacts.SingleOrDefaultAsync(
            row => row.CustomerId == customerId, ct);
        if (contact is null)
        {
            contact = new CustomerPresContact { CustomerId = customerId };
            context.CustomerPresContacts.Add(contact);
        }

        contact.IssuedOn = input.IssuedOn;
        contact.IssuedByDr = input.IssuedByDr;
        contact.RightSphere = input.RightPower;
        contact.RightCylinder = input.RightCylinder;
        contact.RightAxis = input.RightAxis;
        contact.RightKReadingV = input.RightKReadingV;
        contact.RightKReadingH = input.RightKReadingH;
        contact.RightPalp = input.RightPalp;
        contact.RightCorn = input.RightCorn;
        contact.RightPupil = input.RightPupil;
        contact.LeftSphere = input.LeftPower;
        contact.LeftCylinder = input.LeftCylinder;
        contact.LeftAxis = input.LeftAxis;
        contact.LeftKReadingV = input.LeftKReadingV;
        contact.LeftKReadingH = input.LeftKReadingH;
        contact.LeftPalp = input.LeftPalp;
        contact.LeftCorn = input.LeftCorn;
        contact.LeftPupil = input.LeftPupil;
        contact.History = input.History;
        contact.Medical = input.Medical;
        contact.Allergy = input.Allergy;
        contact.Reason = input.Reason;
        contact.Evaluation = input.Evaluation;
        contact.Test = input.Test;

        await context.SaveChangesAsync(ct);
    }

    public async Task MergeAsync(int sourceId, int targetId, string? phone, string? email,
        string? fullName, string reason, string? actor, CancellationToken ct)
    {
        if (sourceId == targetId)
            throw Validation("SourceId", "same-customer", "A customer cannot be merged into itself.");
        if (await context.CustomerAliases.AnyAsync(row => row.AliasId == sourceId, ct))
            throw Validation("SourceId", "already-merged", "The source customer is already merged.");
        var source = await context.Customers.SingleOrDefaultAsync(row => row.Id == sourceId, ct)
            ?? throw Validation("SourceId", "not-found", "Source customer was not found.");
        var target = await context.Customers.SingleOrDefaultAsync(row => row.Id == targetId, ct)
            ?? throw Validation("TargetId", "not-found", "Target customer was not found.");

        if (!string.IsNullOrWhiteSpace(source.HomePhone)
            && !string.IsNullOrWhiteSpace(target.HomePhone)
            && source.HomePhone != target.HomePhone && phone is null)
            throw Validation("HomePhone", "merge-choice-required",
                "Both customers have different phone numbers; choose the canonical value.");
        if (!string.IsNullOrWhiteSpace(source.Email) && !string.IsNullOrWhiteSpace(target.Email)
            && !string.Equals(source.Email, target.Email, StringComparison.OrdinalIgnoreCase)
            && email is null)
            throw Validation("Email", "merge-choice-required",
                "Both customers have different emails; choose the canonical value.");
        if (!string.IsNullOrWhiteSpace(source.FullName)
            && !string.IsNullOrWhiteSpace(target.FullName)
            && !string.Equals(source.FullName, target.FullName, StringComparison.OrdinalIgnoreCase)
            && fullName is null)
            throw Validation("FullName", "merge-choice-required",
                "Both customers have different names; choose the canonical value.");

        if (phone is not null) target.HomePhone = phone;
        if (email is not null) target.Email = email;
        if (fullName is not null) target.FullName = fullName;
        context.CustomerAliases.Add(new CustomerAlias
        {
            AliasId = sourceId, CanonicalId = targetId, MergedAt = DateTimeOffset.UtcNow,
            MergedBy = actor, Reason = reason,
        });
        await context.SaveChangesAsync(ct);
    }

    private async Task<CustomerDetailDto> MapAsync(Customer row, CancellationToken ct)
    {
        var account = await context.CustomerAccounts.AsNoTracking()
            .SingleOrDefaultAsync(entry => entry.CustomerId == row.Id, ct);
        var cities = await context.Cities.AsNoTracking()
            .ToDictionaryAsync(entry => entry.Code, ct);
        var provinces = await context.Provinces.AsNoTracking()
            .ToDictionaryAsync(entry => entry.ProvinceCode, ct);
        var countries = await context.Countries.AsNoTracking()
            .ToDictionaryAsync(entry => entry.CountryCode, ct);

        cities.TryGetValue(row.HomeCity, out var homeCity);
        cities.TryGetValue(row.BizCity, out var bizCity);
        provinces.TryGetValue(row.HomeProvince ?? string.Empty, out var homeProvince);
        provinces.TryGetValue(row.BizProvince ?? string.Empty, out var bizProvince);
        countries.TryGetValue(row.HomeCountry ?? string.Empty, out var homeCountry);
        countries.TryGetValue(row.BizCountry ?? string.Empty, out var bizCountry);

        return new CustomerDetailDto(
            row.Id, row.VipCode, row.Salutation, row.FirstName, row.Initial, row.LastName,
            row.FullName, row.Birthday, row.HomeAddress, row.HomeCity, row.HomeProvince,
            row.HomePostalCode, row.HomeCountry, row.HomePhone, row.HomeFax, row.Cellular,
            row.Email, row.BizCompanyName, row.BizJobTitle, row.BizAddress, row.BizCity,
            row.BizProvince, row.BizPostalCode, row.BizCountry, row.BizPhone, row.BizFax,
            row.CreditLimit.Amount, row.PaymentTerms, row.VipMarkDownPct,
            row.SummaryFlag, row.AccountingFlag, row.Remarks,
            JointDate: account?.JointDate,
            HomeCityName: homeCity?.CityName,
            HomeProvinceName: homeProvince?.ProvinceName,
            HomeCountryName: homeCountry?.CountryName,
            HomeCountryPhoneCode: homeCountry?.CountryPhoneCode,
            HomeCityPhoneCode: homeCity?.CityPhoneCode,
            BizCityName: bizCity?.CityName,
            BizProvinceName: bizProvince?.ProvinceName,
            BizCountryName: bizCountry?.CountryName,
            BizCountryPhoneCode: bizCountry?.CountryPhoneCode,
            BizCityPhoneCode: bizCity?.CityPhoneCode);
    }

    private static void Apply(Customer customer, CustomerInput input)
    {
        customer.VipCode = input.VipCode;
        customer.Salutation = input.Salutation;
        customer.FirstName = input.FirstName;
        customer.Initial = input.Initial;
        customer.LastName = input.LastName;
        customer.FullName = input.FullName;
        customer.Birthday = input.Birthday;
        customer.HomeAddress = input.HomeAddress;
        customer.HomeCity = input.HomeCity;
        customer.HomeProvince = input.HomeProvince;
        customer.HomePostalCode = input.HomePostalCode;
        customer.HomeCountry = input.HomeCountry;
        customer.HomePhone = input.HomePhone;
        customer.HomeFax = input.HomeFax;
        customer.Cellular = input.Cellular;
        customer.Email = input.Email;
        customer.BizCompanyName = input.BizCompanyName;
        customer.BizJobTitle = input.BizJobTitle;
        customer.BizAddress = input.BizAddress;
        customer.BizCity = input.BizCity;
        customer.BizProvince = input.BizProvince;
        customer.BizPostalCode = input.BizPostalCode;
        customer.BizCountry = input.BizCountry;
        customer.BizPhone = input.BizPhone;
        customer.BizFax = input.BizFax;
        customer.CreditLimit = Money.From(input.CreditLimit);
        customer.PaymentTerms = input.PaymentTerms;
        customer.VipMarkDownPct = input.VipMarkDownPct;
        customer.SummaryFlag = input.SummaryFlag;
        customer.AccountingFlag = input.AccountingFlag;
        customer.Remarks = input.Remarks;
    }

    public async Task RetireAsync(int customerId, string reason, string? actor, CancellationToken ct)
    {
        var key = customerId.ToString();
        var existing = await context.EntityRetirements
            .SingleOrDefaultAsync(row => row.EntityType == "Customer" && row.EntityKey == key, ct);
        if (existing is null)
        {
            context.EntityRetirements.Add(new EntityRetirement
            {
                EntityType = "Customer", EntityKey = key, Reason = reason,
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

    private static ValidationFailedException Validation(string field, string code, string message) =>
        new(new[] { new ValidationFieldError(field, code, message) });
}
