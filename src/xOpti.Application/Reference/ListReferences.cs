using FluentValidation;
using xOpti.Application.Authorization;
using xOpti.Application.Common;

namespace xOpti.Application.Reference;

/// <summary>The migrated reference tables exposed by read-only administration.</summary>
public enum ReferenceKind
{
    City,
    Province,
    Country,
    Department,
    Class,
    Category,
    Brand,
    Material,
    TaxMethod,
    CostingMethod,
    InventoryMethod,
    PaymentMethod,
    Add,
    Doctor,
    Branch,
    JobTitle,
    JobNature,
    Salutation,
}

/// <summary>
/// One reference row. <see cref="Key"/> is the stable natural key (composite
/// keys use '/'); <see cref="Parent"/> carries the owning department/region when
/// the table has one. No cost or PII fields are present here.
/// </summary>
public sealed record ReferenceItemDto(
    string Kind,
    string Key,
    string Name,
    string? Parent = null,
    string? Detail = null,
    string? PhoneCode = null,
    bool Retired = false,
    string? DepartmentName = null,
    string? ClassName = null,
    string? CostingMethod = null,
    string? InventoryMethod = null,
    string? TaxMethod = null);

public sealed record ListReferencesQuery(
    ReferenceKind Kind,
    string? Search,
    string? Cursor,
    int PageSize,
    string? Country = null,
    bool IncludeRetired = false,
    int? Page = null,
    string? SortBy = null,
    string? SortDirection = null)
    : IQuery<PagedResult<ReferenceItemDto>>,
      IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.MasterDataMaintain };

    public string? AfterKey => Cursor is null ? null : KeysetCursor.Decode(Cursor);
}

public sealed class ListReferencesQueryValidator : AbstractValidator<ListReferencesQuery>
{
    public ListReferencesQueryValidator()
    {
        RuleFor(x => x.Kind).IsInEnum();
        RuleFor(x => x.PageSize).InclusiveBetween(1, 200);
        RuleFor(x => x.Search).MaximumLength(60);
        RuleFor(x => x.Country).MaximumLength(3);
        RuleFor(x => x.Page).GreaterThanOrEqualTo(1);
        RuleFor(x => x.SortBy).MaximumLength(40);
        RuleFor(x => x.SortDirection).Must(value =>
            value is null || value.Equals("asc", StringComparison.OrdinalIgnoreCase)
            || value.Equals("desc", StringComparison.OrdinalIgnoreCase));
    }
}

public sealed class ListReferencesHandler(IReferenceDirectory directory)
    : IRequestHandler<ListReferencesQuery, PagedResult<ReferenceItemDto>>
{
    public async Task<PagedResult<ReferenceItemDto>> Handle(
        ListReferencesQuery request,
        CancellationToken cancellationToken)
    {
        var (rows, total) = await directory.PageAsync(
            request.Kind,
            request.Search,
            request.AfterKey,
            request.PageSize,
            request.Country,
            request.IncludeRetired,
            request.Page,
            request.SortBy,
            request.SortDirection,
            cancellationToken);

        var hasMore = !request.Page.HasValue && rows.Count > request.PageSize;
        var page = hasMore ? rows.Take(request.PageSize).ToList() : rows.ToList();
        var nextCursor = hasMore ? KeysetCursor.Encode(page[^1].Key) : null;

        return new PagedResult<ReferenceItemDto>(page, nextCursor, total);
    }
}

/// <summary>Case-insensitive, keyset-ordered read access to reference tables.</summary>
public interface IReferenceDirectory
{
    Task<(IReadOnlyList<ReferenceItemDto> Rows, int? TotalCount)> PageAsync(
        ReferenceKind kind,
        string? search,
        string? afterKey,
        int limit,
        string? country,
        bool includeRetired,
        int? page,
        string? sortBy,
        string? sortDirection,
        CancellationToken cancellationToken);
}
