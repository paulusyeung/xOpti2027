using FluentValidation;
using xOpti.Application.Authorization;
using xOpti.Application.Common;
using xOpti.Application.Pipeline;
using xOpti.Application.Ports;
using xOpti.Domain.Values;

namespace xOpti.Application.Inventory.AdjustStock;

public static class AdjustmentNumber
{
    public static string Normalize(string value)
    {
        var trimmed = value.Trim().ToUpperInvariant();
        var digits = new string(trimmed.Where(char.IsDigit).ToArray());
        return digits.Length == 0
            ? (trimmed.StartsWith("SJ", StringComparison.Ordinal) ? trimmed : "SJ" + trimmed)
            : "SJ" + digits.PadLeft(8, '0');
    }
}

public sealed record AdjustmentDocumentLineDto(
    int RowNo, string Sku, int QtyIncr, int QtyDecr, string Remarks,
    decimal UnitAmount, decimal Amount);

public sealed record AdjustmentDocumentDto(
    string TxNumber,
    string ControlNumber,
    string Status,
    string StatusText,
    DateOnly AdjustedOn,
    string? StaffCode,
    string? ReferenceNumber,
    string? Particulars,
    int TotalQtyIncr,
    int TotalQtyDecr,
    IReadOnlyList<AdjustmentDocumentLineDto> Lines);

public sealed record SaveAdjustmentDocumentLine(
    string Sku, int QtyIncr, int QtyDecr, string Remarks);

public sealed record AdjustmentDraft(
    string TxNumber,
    string? ControlNumber,
    string? StaffCode,
    string? ReferenceNumber,
    string? Particulars,
    DateOnly AdjustedOn,
    IReadOnlyList<SaveAdjustmentDocumentLine> Lines);

public sealed record SaveAdjustmentDocumentCommand(
    string? TxNumber,
    string? StaffCode,
    string? ReferenceNumber,
    string? Particulars,
    DateOnly AdjustedOn,
    IReadOnlyList<SaveAdjustmentDocumentLine> Lines,
    string? IdempotencyKey)
    : ICommand<AdjustmentDocumentDto>, IRequiresIdempotencyKey, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.InventoryAdjust };
}

public sealed record PostAdjustmentDocumentCommand(string TxNumber, string BranchCode)
    : ICommand<AdjustmentDocumentDto>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.InventoryAdjust };
}

public sealed record GetAdjustmentDocumentQuery(string TxNumber)
    : IQuery<AdjustmentDocumentDto>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.InventoryAdjust };
}

public sealed record RecentAdjustmentDocumentDto(
    string TxNumber, string Status, string StatusText, DateOnly DateOfEntry,
    int TotalQty, string? ReferenceNumber);

public sealed record GetRecentAdjustmentDocumentsQuery(int Limit)
    : IQuery<IReadOnlyList<RecentAdjustmentDocumentDto>>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.InventoryAdjust };
}

public sealed class SaveAdjustmentDocumentCommandValidator
    : AbstractValidator<SaveAdjustmentDocumentCommand>
{
    public SaveAdjustmentDocumentCommandValidator()
    {
        RuleFor(x => x.StaffCode).MaximumLength(4);
        RuleFor(x => x.ReferenceNumber).MaximumLength(10);
        RuleFor(x => x.Particulars).MaximumLength(500);
        RuleFor(x => x.AdjustedOn).NotEqual(default(DateOnly))
            .WithMessage("An adjusted date is required.");
        RuleFor(x => x.Lines).NotEmpty();
        RuleForEach(x => x.Lines).ChildRules(line =>
        {
            line.RuleFor(item => item.Sku).NotEmpty().MaximumLength(13);
            line.RuleFor(item => item.QtyIncr).GreaterThanOrEqualTo(0);
            line.RuleFor(item => item.QtyDecr).GreaterThanOrEqualTo(0);
            line.RuleFor(item => item).Must(item => item.QtyIncr > 0 || item.QtyDecr > 0)
                .WithMessage("Enter a quantity to increase or decrease.");
            line.RuleFor(item => item).Must(item => item.QtyIncr == 0 || item.QtyDecr == 0)
                .WithMessage("A line cannot both increase and decrease quantity.");
            line.RuleFor(item => item.Remarks).MaximumLength(500);
        });
    }
}

public sealed class PostAdjustmentDocumentCommandValidator
    : AbstractValidator<PostAdjustmentDocumentCommand>
{
    public PostAdjustmentDocumentCommandValidator()
    {
        RuleFor(x => x.TxNumber).NotEmpty().MaximumLength(20);
        RuleFor(x => x.BranchCode).NotEmpty().MaximumLength(3);
    }
}

public sealed class SaveAdjustmentDocumentHandler(
    IUnitOfWork unitOfWork, IAdjustmentStore store, IControlNumberAllocator allocator)
    : IRequestHandler<SaveAdjustmentDocumentCommand, AdjustmentDocumentDto>
{
    public Task<AdjustmentDocumentDto> Handle(
        SaveAdjustmentDocumentCommand request, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            if (!string.IsNullOrWhiteSpace(request.StaffCode)
                && !await store.StaffExistsAsync(request.StaffCode, ct))
            {
                throw Field("StaffCode", "not-found", "Staff member was not found.");
            }

            var missing = await store.MissingSkusAsync(request.Lines.Select(line => line.Sku), ct);
            if (missing.Count > 0)
            {
                throw Field("Sku", "not-found", $"Unknown SKU(s): {string.Join(", ", missing)}.");
            }

            string txNumber;
            string? controlNumber = null;
            if (string.IsNullOrWhiteSpace(request.TxNumber))
            {
                txNumber = (await allocator.AllocateAsync(TransactionType.StockAdjustment, ct)).Value;
                controlNumber = await store.NextInventoryControlNumberAsync(ct);
            }
            else
            {
                txNumber = AdjustmentNumber.Normalize(request.TxNumber);
            }

            return await store.SaveDraftAsync(new AdjustmentDraft(
                txNumber, controlNumber, request.StaffCode, request.ReferenceNumber,
                request.Particulars, request.AdjustedOn, request.Lines), ct);
        }, cancellationToken);

    private static ValidationFailedException Field(string field, string code, string message) =>
        new(new[] { new ValidationFieldError(field, code, message) });
}

public sealed class PostAdjustmentDocumentHandler(
    IUnitOfWork unitOfWork, IAdjustmentStore store)
    : IRequestHandler<PostAdjustmentDocumentCommand, AdjustmentDocumentDto>
{
    public Task<AdjustmentDocumentDto> Handle(
        PostAdjustmentDocumentCommand request, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            if (!await store.BranchExistsAsync(request.BranchCode, ct))
            {
                throw new ValidationFailedException(new[]
                {
                    new ValidationFieldError("BranchCode", "not-found", "Branch was not found."),
                });
            }

            return await store.PostDraftAsync(
                AdjustmentNumber.Normalize(request.TxNumber), request.BranchCode, ct);
        }, cancellationToken);
}

public sealed class GetAdjustmentDocumentHandler(IAdjustmentStore store)
    : IRequestHandler<GetAdjustmentDocumentQuery, AdjustmentDocumentDto>
{
    public async Task<AdjustmentDocumentDto> Handle(
        GetAdjustmentDocumentQuery request, CancellationToken cancellationToken) =>
        await store.FindDocumentAsync(AdjustmentNumber.Normalize(request.TxNumber), cancellationToken)
        ?? throw new ValidationFailedException(new[]
        {
            new ValidationFieldError(
                "TxNumber", "not-found",
                $"Stock adjustment '{request.TxNumber}' was not found."),
        });
}

public sealed class GetRecentAdjustmentDocumentsHandler(IAdjustmentStore store)
    : IRequestHandler<GetRecentAdjustmentDocumentsQuery, IReadOnlyList<RecentAdjustmentDocumentDto>>
{
    public Task<IReadOnlyList<RecentAdjustmentDocumentDto>> Handle(
        GetRecentAdjustmentDocumentsQuery request, CancellationToken cancellationToken) =>
        store.ListRecentAsync(Math.Clamp(request.Limit, 1, 20), cancellationToken);
}
