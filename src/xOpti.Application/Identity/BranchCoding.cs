using System.Text.Json;
using FluentValidation;
using xOpti.Application.Authorization;
using xOpti.Application.Common;
using xOpti.Application.Pipeline;
using xOpti.Application.Ports;

namespace xOpti.Application.Identity;

public sealed record BranchCodingDto(
    string BranchCode,
    string BranchName,
    string? ContactPerson,
    string? JobTitle,
    string? Address1,
    string? Address2,
    string? City,
    string? Province,
    string? PostalCode,
    string? Country,
    string? Phone,
    string? Fax,
    bool Retired = false);

public sealed record BranchCodingInput(
    string BranchName,
    string? ContactPerson,
    string? JobTitle,
    string? Address1,
    string? Address2,
    string? City,
    string? Province,
    string? PostalCode,
    string? Country,
    string? Phone,
    string? Fax);

public interface IBranchCodingStore
{
    Task<BranchCodingDto?> GetAsync(string branchCode, CancellationToken ct);

    Task<(IReadOnlyList<BranchCodingDto> Items, bool HasMore, int TotalCount)> PageAsync(
        string? search, string? afterKey, int limit, bool includeRetired, CancellationToken ct);

    Task<BranchCodingDto?> CreateAsync(string branchCode, BranchCodingInput input, CancellationToken ct);

    Task<BranchCodingDto?> UpdateAsync(string branchCode, BranchCodingInput input, CancellationToken ct);
}

public sealed record ListBranchCodingQuery(
    string? Search, string? Cursor, int PageSize, bool IncludeRetired)
    : IQuery<PagedResult<BranchCodingDto>>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.MasterDataMaintain };

    public string? AfterKey => Cursor is null ? null : KeysetCursor.Decode(Cursor);
}

public sealed class ListBranchCodingQueryValidator : AbstractValidator<ListBranchCodingQuery>
{
    public ListBranchCodingQueryValidator() =>
        RuleFor(x => x.PageSize).InclusiveBetween(1, 200);
}

public sealed class ListBranchCodingHandler(IBranchCodingStore store)
    : IRequestHandler<ListBranchCodingQuery, PagedResult<BranchCodingDto>>
{
    public async Task<PagedResult<BranchCodingDto>> Handle(
        ListBranchCodingQuery request, CancellationToken ct)
    {
        var (rows, hasMore, total) = await store.PageAsync(
            request.Search, request.AfterKey, request.PageSize, request.IncludeRetired, ct);
        var nextCursor = hasMore && rows.Count > 0
            ? KeysetCursor.Encode(rows[^1].BranchCode)
            : null;
        return new PagedResult<BranchCodingDto>(rows, nextCursor, total);
    }
}

public sealed record GetBranchCodingQuery(string BranchCode)
    : IQuery<BranchCodingDto?>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.MasterDataMaintain };
}

public sealed record CreateBranchCodingCommand(string BranchCode, BranchCodingInput Input, string? Reason)
    : ICommand<BranchCodingDto>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.MasterDataMaintain };
}

public sealed record UpdateBranchCodingCommand(string BranchCode, BranchCodingInput Input, string? Reason)
    : ICommand<BranchCodingDto>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.MasterDataMaintain };
}

public sealed class BranchCodingInputValidator : AbstractValidator<BranchCodingInput>
{
    public BranchCodingInputValidator()
    {
        RuleFor(x => x.BranchName).NotEmpty().MaximumLength(40);
        RuleFor(x => x.ContactPerson).MaximumLength(40);
        RuleFor(x => x.JobTitle).MaximumLength(30);
        RuleFor(x => x.Address1).MaximumLength(40);
        RuleFor(x => x.Address2).MaximumLength(40);
        RuleFor(x => x.City).MaximumLength(20);
        RuleFor(x => x.Province).MaximumLength(20);
        RuleFor(x => x.PostalCode).MaximumLength(8);
        RuleFor(x => x.Country).MaximumLength(20);
        RuleFor(x => x.Phone).MaximumLength(13);
        RuleFor(x => x.Fax).MaximumLength(13);
    }
}

public sealed class GetBranchCodingQueryValidator : AbstractValidator<GetBranchCodingQuery>
{
    public GetBranchCodingQueryValidator() =>
        RuleFor(x => x.BranchCode).NotEmpty().MaximumLength(3);
}

public sealed class CreateBranchCodingCommandValidator : AbstractValidator<CreateBranchCodingCommand>
{
    public CreateBranchCodingCommandValidator()
    {
        RuleFor(x => x.BranchCode).NotEmpty().MaximumLength(3);
        RuleFor(x => x.Input).SetValidator(new BranchCodingInputValidator());
        RuleFor(x => x.Reason).MaximumLength(500);
    }
}

public sealed class UpdateBranchCodingCommandValidator : AbstractValidator<UpdateBranchCodingCommand>
{
    public UpdateBranchCodingCommandValidator()
    {
        RuleFor(x => x.BranchCode).NotEmpty().MaximumLength(3);
        RuleFor(x => x.Input).SetValidator(new BranchCodingInputValidator());
        RuleFor(x => x.Reason).MaximumLength(500);
    }
}

public sealed class GetBranchCodingHandler(IBranchCodingStore store)
    : IRequestHandler<GetBranchCodingQuery, BranchCodingDto?>
{
    public Task<BranchCodingDto?> Handle(
        GetBranchCodingQuery request, CancellationToken ct) =>
        store.GetAsync(request.BranchCode, ct);
}

public sealed class CreateBranchCodingHandler(
    IUnitOfWork unitOfWork, IBranchCodingStore store, IAuditRecorder audit)
    : IRequestHandler<CreateBranchCodingCommand, BranchCodingDto>
{
    public Task<BranchCodingDto> Handle(
        CreateBranchCodingCommand request, CancellationToken ct) =>
        unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            var created = await store.CreateAsync(request.BranchCode, request.Input, token)
                ?? throw new ValidationFailedException(new[]
                {
                    new ValidationFieldError("BranchCode", "duplicate",
                        $"Branch code '{request.BranchCode}' already exists."),
                });
            await audit.RecordAsync(new AuditRecord(
                "branch.create", "Branch", created.BranchCode,
                JsonSerializer.Serialize(new { request.Reason })), token);
            return created;
        }, ct);
}

public sealed class UpdateBranchCodingHandler(
    IUnitOfWork unitOfWork, IBranchCodingStore store, IAuditRecorder audit)
    : IRequestHandler<UpdateBranchCodingCommand, BranchCodingDto>
{
    public Task<BranchCodingDto> Handle(
        UpdateBranchCodingCommand request, CancellationToken ct) =>
        unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            var updated = await store.UpdateAsync(request.BranchCode, request.Input, token)
                ?? throw new ValidationFailedException(new[]
                {
                    new ValidationFieldError("BranchCode", "not-found",
                        $"Branch code '{request.BranchCode}' was not found."),
                });
            await audit.RecordAsync(new AuditRecord(
                "branch.update", "Branch", updated.BranchCode,
                JsonSerializer.Serialize(new { request.Reason })), token);
            return updated;
        }, ct);
}
