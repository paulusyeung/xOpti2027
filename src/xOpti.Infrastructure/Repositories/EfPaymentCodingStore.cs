using Microsoft.EntityFrameworkCore;
using xOpti.Application.Reference;
using xOpti.Infrastructure.Persistence;
using xOpti.Infrastructure.Persistence.Entities;

namespace xOpti.Infrastructure.Repositories;

public sealed class EfPaymentCodingStore(XOptiDbContext context) : IPaymentCodingStore
{
    public async Task<PaymentCodingDto?> GetAsync(string code, CancellationToken ct)
    {
        var row = await context.PaymentMethods.AsNoTracking()
            .SingleOrDefaultAsync(entry => entry.PaymentCode == code, ct);
        if (row is null) return null;
        var retired = await context.EntityRetirements.AnyAsync(entry =>
            entry.EntityType == nameof(ReferenceKind.PaymentMethod) && entry.EntityKey == code, ct);
        return Map(row, retired);
    }

    public async Task<(IReadOnlyList<PaymentCodingDto> Items, bool HasMore, int TotalCount)> PageAsync(
        string? search, string? afterKey, int limit, bool includeRetired, CancellationToken ct)
    {
        var retired = await context.EntityRetirements.AsNoTracking()
            .Where(entry => entry.EntityType == nameof(ReferenceKind.PaymentMethod))
            .Select(entry => entry.EntityKey)
            .ToListAsync(ct);
        var retiredSet = retired.ToHashSet(StringComparer.Ordinal);

        var query = context.PaymentMethods.AsNoTracking().AsQueryable();
        if (!includeRetired)
            query = query.Where(row => !retiredSet.Contains(row.PaymentCode));
        var term = string.IsNullOrWhiteSpace(search) ? null : $"%{search.Trim()}%";
        if (term is not null)
        {
            query = query.Where(row =>
                EF.Functions.ILike(row.PaymentCode, term)
                || EF.Functions.ILike(row.PaymentNameLong, term)
                || EF.Functions.ILike(row.PaymentNameShort, term));
        }

        var total = await query.CountAsync(ct);
        if (!string.IsNullOrEmpty(afterKey))
            query = query.Where(row => row.PaymentCode.CompareTo(afterKey) > 0);

        var rows = await query.OrderBy(row => row.PaymentCode).Take(limit + 1).ToListAsync(ct);
        var hasMore = rows.Count > limit;
        return (rows.Take(limit).Select(row => Map(row, retiredSet.Contains(row.PaymentCode))).ToList(),
            hasMore, total);
    }

    public async Task<PaymentCodingDto?> CreateAsync(
        string code, PaymentCodingInput input, CancellationToken ct)
    {
        if (await context.PaymentMethods.AnyAsync(entry => entry.PaymentCode == code, ct))
            return null;

        var row = new PaymentMethod { PaymentCode = code };
        Apply(row, input);
        context.PaymentMethods.Add(row);
        await context.SaveChangesAsync(ct);
        return Map(row);
    }

    public async Task<PaymentCodingDto?> UpdateAsync(
        string code, PaymentCodingInput input, CancellationToken ct)
    {
        var row = await context.PaymentMethods.SingleOrDefaultAsync(
            entry => entry.PaymentCode == code, ct);
        if (row is null) return null;

        Apply(row, input);
        await context.SaveChangesAsync(ct);
        return Map(row);
    }

    private static void Apply(PaymentMethod row, PaymentCodingInput input)
    {
        row.PaymentNameLong = input.NameLong;
        row.PaymentNameShort = input.NameShort;
        row.ExchangeRate = input.ExchangeRate;
        row.AlertLevel = input.AlertLevel;
    }

    private static PaymentCodingDto Map(PaymentMethod row, bool retired = false) => new(
        row.PaymentCode, row.PaymentNameLong, row.PaymentNameShort,
        row.ExchangeRate, row.AlertLevel, retired);
}
