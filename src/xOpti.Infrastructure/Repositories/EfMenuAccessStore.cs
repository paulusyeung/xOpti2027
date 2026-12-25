using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using xOpti.Application.Identity;
using xOpti.Application.Ports;
using xOpti.Infrastructure.Persistence;
using xOpti.Infrastructure.Persistence.Entities;

namespace xOpti.Infrastructure.Repositories;

public sealed class EfMenuAccessStore(XOptiDbContext context, IClock clock) : IMenuAccessStore
{
    public async Task<MenuAccessPolicyDto?> FindPolicyAsync(
        string subjectType, string subjectKey, CancellationToken cancellationToken)
    {
        var type = NormalizeType(subjectType);
        var key = NormalizeKey(subjectKey);
        var policy = await context.MenuAccessPolicies.AsNoTracking()
            .SingleOrDefaultAsync(
                row => row.SubjectType == type && row.SubjectKey == key,
                cancellationToken);
        return policy is null ? null : ToDto(policy);
    }

    public Task<bool> SubjectExistsAsync(
        string subjectType, string subjectKey, CancellationToken cancellationToken)
    {
        var type = NormalizeType(subjectType);
        var key = NormalizeKey(subjectKey);
        return type switch
        {
            MenuAccessSubjectTypes.Staff => context.LegacyStaff.AsNoTracking()
                .AnyAsync(row => row.StaffCode.ToLower() == key.ToLower(), cancellationToken),
            MenuAccessSubjectTypes.JobTitle => context.JobTitles.AsNoTracking()
                .AnyAsync(row => row.JobTitleCode.ToLower() == key.ToLower(), cancellationToken),
            _ => Task.FromResult(false),
        };
    }

    public async Task<MenuAccessPolicyDto> SavePolicyAsync(
        string subjectType,
        string subjectKey,
        IReadOnlyDictionary<string, bool> values,
        string? updatedBy,
        CancellationToken cancellationToken)
    {
        var type = NormalizeType(subjectType);
        var key = NormalizeKey(subjectKey);
        var policy = await context.MenuAccessPolicies.SingleOrDefaultAsync(
            row => row.SubjectType == type && row.SubjectKey == key,
            cancellationToken);
        if (policy is null)
        {
            policy = new MenuAccessPolicy
            {
                SubjectType = type,
                SubjectKey = key,
            };
            context.MenuAccessPolicies.Add(policy);
        }

        policy.ValuesJson = JsonSerializer.Serialize(values);
        policy.UpdatedAt = clock.UtcNow;
        policy.UpdatedBy = updatedBy;
        await context.SaveChangesAsync(cancellationToken);
        return ToDto(policy);
    }

    public async Task<bool> DeletePolicyAsync(
        string subjectType, string subjectKey, CancellationToken cancellationToken)
    {
        var type = NormalizeType(subjectType);
        var key = NormalizeKey(subjectKey);
        var policy = await context.MenuAccessPolicies.SingleOrDefaultAsync(
            row => row.SubjectType == type && row.SubjectKey == key,
            cancellationToken);
        if (policy is null) return false;

        context.MenuAccessPolicies.Remove(policy);
        await context.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<EffectiveMenuAccessDto> GetEffectiveAsync(
        string staffCode, CancellationToken cancellationToken)
    {
        var staffKey = NormalizeKey(staffCode);
        var staffPolicy = await FindPolicyAsync(
            MenuAccessSubjectTypes.Staff, staffKey, cancellationToken);
        if (staffPolicy is not null)
            return new EffectiveMenuAccessDto(staffPolicy.Values, "staff", null);

        var jobTitle = await context.LegacyStaff.AsNoTracking()
            .Where(row => row.StaffCode.ToLower() == staffKey.ToLower())
            .Select(row => row.JobTitle)
            .FirstOrDefaultAsync(cancellationToken);

        if (!string.IsNullOrWhiteSpace(jobTitle))
        {
            var rolePolicy = await FindPolicyAsync(
                MenuAccessSubjectTypes.JobTitle, jobTitle, cancellationToken);
            if (rolePolicy is not null)
                return new EffectiveMenuAccessDto(rolePolicy.Values, "job-title", jobTitle);
        }

        return new EffectiveMenuAccessDto(null, "default", jobTitle);
    }

    private static MenuAccessPolicyDto ToDto(MenuAccessPolicy policy)
    {
        var values = JsonSerializer.Deserialize<Dictionary<string, bool>>(policy.ValuesJson)
            ?? new Dictionary<string, bool>();
        return new MenuAccessPolicyDto(
            policy.SubjectType,
            policy.SubjectKey,
            true,
            values,
            policy.UpdatedAt,
            policy.UpdatedBy);
    }

    private static string NormalizeType(string value) => value.Trim().ToLowerInvariant();

    private static string NormalizeKey(string value) => value.Trim().ToUpperInvariant();
}
