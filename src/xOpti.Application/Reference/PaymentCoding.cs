using System.Text.Json;
using FluentValidation;
using xOpti.Application.Authorization;
using xOpti.Application.Common;
using xOpti.Application.Pipeline;
using xOpti.Application.Ports;

namespace xOpti.Application.Reference;

public sealed record PaymentCodingDto(
    string Code,
    string NameLong,
    string NameShort,
    double ExchangeRate,
    decimal AlertLevel,
    bool Retired = false);

public sealed record PaymentCodingInput(
    string NameLong,
    string NameShort,
    double ExchangeRate,
    decimal AlertLevel);

public interface IPaymentCodingStore
{
    Task<PaymentCodingDto?> GetAsync(string code, CancellationToken ct);

    Task<(IReadOnlyList<PaymentCodingDto> Items, bool HasMore, int TotalCount)> PageAsync(
        string? search, string? afterKey, int limit, bool includeRetired, CancellationToken ct);

    Task<PaymentCodingDto?> CreateAsync(string code, PaymentCodingInput input, CancellationToken ct);

    Task<PaymentCodingDto?> UpdateAsync(string code, PaymentCodingInput input, CancellationToken ct);
}

public sealed record ListPaymentCodingQuery(
    string? Search, string? Cursor, int PageSize, bool IncludeRetired)
    : IQuery<PagedResult<PaymentCodingDto>>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.MasterDataMaintain };

    public string? AfterKey => Cursor is null ? null : KeysetCursor.Decode(Cursor);
}

public sealed record GetPaymentCodingQuery(string Code)
    : IQuery<PaymentCodingDto?>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.MasterDataMaintain };
}

public sealed record CreatePaymentCodingCommand(string Code, PaymentCodingInput Input, string? Reason)
    : ICommand<PaymentCodingDto>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.MasterDataMaintain };
}

public sealed record UpdatePaymentCodingCommand(string Code, PaymentCodingInput Input, string? Reason)
    : ICommand<PaymentCodingDto>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.MasterDataMaintain };
}

public sealed class PaymentCodingInputValidator : AbstractValidator<PaymentCodingInput>
{
    public PaymentCodingInputValidator()
    {
        RuleFor(x => x.NameLong).NotEmpty().MaximumLength(20);
        RuleFor(x => x.NameShort).NotEmpty().MaximumLength(3);
        RuleFor(x => x.ExchangeRate).GreaterThanOrEqualTo(0);
        RuleFor(x => x.AlertLevel).GreaterThanOrEqualTo(0);
    }
}

public sealed class ListPaymentCodingQueryValidator : AbstractValidator<ListPaymentCodingQuery>
{
    public ListPaymentCodingQueryValidator() =>
        RuleFor(x => x.PageSize).InclusiveBetween(1, 200);
}

public sealed class GetPaymentCodingQueryValidator : AbstractValidator<GetPaymentCodingQuery>
{
    public GetPaymentCodingQueryValidator() =>
        RuleFor(x => x.Code).NotEmpty().MaximumLength(1);
}

public sealed class CreatePaymentCodingCommandValidator : AbstractValidator<CreatePaymentCodingCommand>
{
    public CreatePaymentCodingCommandValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(1);
        RuleFor(x => x.Input).SetValidator(new PaymentCodingInputValidator());
        RuleFor(x => x.Reason).MaximumLength(500);
    }
}

public sealed class UpdatePaymentCodingCommandValidator : AbstractValidator<UpdatePaymentCodingCommand>
{
    public UpdatePaymentCodingCommandValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(1);
        RuleFor(x => x.Input).SetValidator(new PaymentCodingInputValidator());
        RuleFor(x => x.Reason).MaximumLength(500);
    }
}

public sealed class ListPaymentCodingHandler(IPaymentCodingStore store)
    : IRequestHandler<ListPaymentCodingQuery, PagedResult<PaymentCodingDto>>
{
    public async Task<PagedResult<PaymentCodingDto>> Handle(
        ListPaymentCodingQuery request, CancellationToken ct)
    {
        var (rows, hasMore, total) = await store.PageAsync(
            request.Search, request.AfterKey, request.PageSize, request.IncludeRetired, ct);
        var nextCursor = hasMore && rows.Count > 0
            ? KeysetCursor.Encode(rows[^1].Code)
            : null;
        return new PagedResult<PaymentCodingDto>(rows, nextCursor, total);
    }
}

public sealed class GetPaymentCodingHandler(IPaymentCodingStore store)
    : IRequestHandler<GetPaymentCodingQuery, PaymentCodingDto?>
{
    public Task<PaymentCodingDto?> Handle(GetPaymentCodingQuery request, CancellationToken ct) =>
        store.GetAsync(request.Code, ct);
}

public sealed class CreatePaymentCodingHandler(
    IUnitOfWork unitOfWork, IPaymentCodingStore store, IAuditRecorder audit)
    : IRequestHandler<CreatePaymentCodingCommand, PaymentCodingDto>
{
    public Task<PaymentCodingDto> Handle(
        CreatePaymentCodingCommand request, CancellationToken ct) =>
        unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            var created = await store.CreateAsync(request.Code, request.Input, token)
                ?? throw new ValidationFailedException(new[]
                {
                    new ValidationFieldError("Code", "duplicate",
                        $"Payment code '{request.Code}' already exists."),
                });
            await audit.RecordAsync(new AuditRecord(
                "payment-method.create", "PaymentMethod", created.Code,
                JsonSerializer.Serialize(new { request.Reason })), token);
            return created;
        }, ct);
}

public sealed class UpdatePaymentCodingHandler(
    IUnitOfWork unitOfWork, IPaymentCodingStore store, IAuditRecorder audit)
    : IRequestHandler<UpdatePaymentCodingCommand, PaymentCodingDto>
{
    public Task<PaymentCodingDto> Handle(
        UpdatePaymentCodingCommand request, CancellationToken ct) =>
        unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            var updated = await store.UpdateAsync(request.Code, request.Input, token)
                ?? throw new ValidationFailedException(new[]
                {
                    new ValidationFieldError("Code", "not-found",
                        $"Payment code '{request.Code}' was not found."),
                });
            await audit.RecordAsync(new AuditRecord(
                "payment-method.update", "PaymentMethod", updated.Code,
                JsonSerializer.Serialize(new { request.Reason })), token);
            return updated;
        }, ct);
}
