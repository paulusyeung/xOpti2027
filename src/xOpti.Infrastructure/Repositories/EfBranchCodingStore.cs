using Microsoft.EntityFrameworkCore;
using xOpti.Application.Identity;
using xOpti.Infrastructure.Persistence;
using xOpti.Infrastructure.Persistence.Entities;

namespace xOpti.Infrastructure.Repositories;

public sealed class EfBranchCodingStore(XOptiDbContext context) : IBranchCodingStore
{
    public async Task<BranchCodingDto?> GetAsync(string branchCode, CancellationToken ct)
    {
        var row = await context.Branches.AsNoTracking()
            .SingleOrDefaultAsync(entry => entry.BranchCode == branchCode, ct);
        if (row is null) return null;
        var retired = await context.EntityRetirements.AnyAsync(entry =>
            entry.EntityType == "Branch" && entry.EntityKey == branchCode, ct);
        return Map(row, retired);
    }

    public async Task<(IReadOnlyList<BranchCodingDto> Items, bool HasMore, int TotalCount)> PageAsync(
        string? search, string? afterKey, int limit, bool includeRetired, CancellationToken ct)
    {
        var retired = await context.EntityRetirements.AsNoTracking()
            .Where(entry => entry.EntityType == "Branch")
            .Select(entry => entry.EntityKey)
            .ToListAsync(ct);
        var retiredSet = retired.ToHashSet(StringComparer.Ordinal);

        var query = context.Branches.AsNoTracking().AsQueryable();
        if (!includeRetired)
            query = query.Where(row => !retiredSet.Contains(row.BranchCode));
        var term = string.IsNullOrWhiteSpace(search) ? null : $"%{search.Trim()}%";
        if (term is not null)
        {
            query = query.Where(row =>
                EF.Functions.ILike(row.BranchCode, term)
                || EF.Functions.ILike(row.BranchName, term)
                || EF.Functions.ILike(row.ContactPerson ?? string.Empty, term)
                || EF.Functions.ILike(row.JobTitle ?? string.Empty, term)
                || EF.Functions.ILike(row.City ?? string.Empty, term)
                || EF.Functions.ILike(row.Phone ?? string.Empty, term));
        }

        var total = await query.CountAsync(ct);
        if (!string.IsNullOrEmpty(afterKey))
            query = query.Where(row => row.BranchCode.CompareTo(afterKey) > 0);

        var rows = await query.OrderBy(row => row.BranchCode).Take(limit + 1).ToListAsync(ct);
        var hasMore = rows.Count > limit;
        return (rows.Take(limit).Select(row => Map(row, retiredSet.Contains(row.BranchCode))).ToList(),
            hasMore, total);
    }

    public async Task<BranchCodingDto?> CreateAsync(
        string branchCode, BranchCodingInput input, CancellationToken ct)
    {
        if (await context.Branches.AnyAsync(entry => entry.BranchCode == branchCode, ct))
            return null;

        var row = new Branch { BranchCode = branchCode };
        Apply(row, input);
        context.Branches.Add(row);
        await context.SaveChangesAsync(ct);
        return Map(row);
    }

    public async Task<BranchCodingDto?> UpdateAsync(
        string branchCode, BranchCodingInput input, CancellationToken ct)
    {
        var row = await context.Branches.SingleOrDefaultAsync(
            entry => entry.BranchCode == branchCode, ct);
        if (row is null) return null;

        Apply(row, input);
        await context.SaveChangesAsync(ct);
        return Map(row);
    }

    private static void Apply(Branch row, BranchCodingInput input)
    {
        row.BranchName = input.BranchName;
        row.ContactPerson = input.ContactPerson;
        row.JobTitle = input.JobTitle;
        row.Address1 = input.Address1;
        row.Address2 = input.Address2;
        row.City = input.City;
        row.Province = input.Province;
        row.PostalCode = input.PostalCode;
        row.Country = input.Country;
        row.Phone = input.Phone;
        row.Fax = input.Fax;
    }

    private static BranchCodingDto Map(Branch row, bool retired = false) => new(
        row.BranchCode, row.BranchName, row.ContactPerson, row.JobTitle,
        row.Address1, row.Address2, row.City, row.Province, row.PostalCode,
        row.Country, row.Phone, row.Fax, retired);
}
