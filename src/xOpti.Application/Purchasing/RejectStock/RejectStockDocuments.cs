using FluentValidation;
using xOpti.Application.Authorization;
using xOpti.Application.Common;
using xOpti.Application.Pipeline;
using xOpti.Application.Ports;
using xOpti.Domain.Values;

namespace xOpti.Application.Purchasing.RejectStock;

/// <summary>RJ number formatting shared by find, save and print.</summary>
public static class StockRejectNumber
{
    public static string Normalize(string value)
    {
        var trimmed = value.Trim().ToUpperInvariant();
        var digits = new string(trimmed.Where(char.IsDigit).ToArray());
        return digits.Length == 0
            ? (trimmed.StartsWith("RJ", StringComparison.Ordinal) ? trimmed : "RJ" + trimmed)
            : "RJ" + digits.PadLeft(8, '0');
    }
}

public sealed record RejectDocumentLineDto(
    int RowNo, string Sku, int Qty, decimal UnitAmount, decimal Amount);

public sealed record RejectDocumentDto(
    string TxNumber,
    string ControlNumber,
    string Status,
    string StatusText,
    DateOnly RejectedOn,
    string? StaffCode,
    string? SupplierCode,
    string? OriginalInvoiceNumber,
    string? Particulars,
    int TotalQty,
    decimal TotalAmount,
    IReadOnlyList<RejectDocumentLineDto> Lines);

public sealed record SaveRejectDocumentLine(string Sku, int Qty, decimal UnitAmount);

public sealed record RejectDraft(
    string TxNumber,
    string? ControlNumber,
    string SupplierCode,
    string? StaffCode,
    string? OriginalInvoiceNumber,
    string? Particulars,
    DateOnly RejectedOn,
    IReadOnlyList<SaveRejectDocumentLine> Lines);

public sealed record SaveRejectDocumentCommand(
    string? TxNumber,
    string SupplierCode,
    string? StaffCode,
    string? OriginalInvoiceNumber,
    string? Particulars,
    DateOnly RejectedOn,
    IReadOnlyList<SaveRejectDocumentLine> Lines,
    string? IdempotencyKey)
    : ICommand<RejectDocumentDto>, IRequiresIdempotencyKey, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.InventoryReceive };
}

public sealed record PostRejectDocumentCommand(string TxNumber, string BranchCode)
    : ICommand<RejectDocumentDto>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.InventoryReceive };
}

public sealed record GetRejectDocumentQuery(string TxNumber)
    : IQuery<RejectDocumentDto>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.InventoryReceive };
}

public sealed record RecentRejectDocumentDto(
    string TxNumber, string Status, string StatusText, DateOnly DateOfEntry,
    decimal TotalAmount, string? SupplierCode, string? SupplierName);

public sealed record GetRecentRejectDocumentsQuery(int Limit)
    : IQuery<IReadOnlyList<RecentRejectDocumentDto>>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.InventoryReceive };
}

public sealed class SaveRejectDocumentCommandValidator : AbstractValidator<SaveRejectDocumentCommand>
{
    public SaveRejectDocumentCommandValidator()
    {
        RuleFor(x => x.SupplierCode).NotEmpty().MaximumLength(4);
        RuleFor(x => x.StaffCode).MaximumLength(4);
        RuleFor(x => x.OriginalInvoiceNumber).MaximumLength(10);
        RuleFor(x => x.Particulars).MaximumLength(500);
        RuleFor(x => x.RejectedOn).NotEqual(default(DateOnly))
            .WithMessage("A rejected date is required.");
        RuleFor(x => x.Lines).NotEmpty();
        RuleForEach(x => x.Lines).ChildRules(line =>
        {
            line.RuleFor(item => item.Sku).NotEmpty().MaximumLength(13);
            line.RuleFor(item => item.Qty).GreaterThan(0);
            line.RuleFor(item => item.UnitAmount).GreaterThanOrEqualTo(0)
                .Must(value => decimal.Round(value, 4) == value);
        });
    }
}

public sealed class PostRejectDocumentCommandValidator : AbstractValidator<PostRejectDocumentCommand>
{
    public PostRejectDocumentCommandValidator()
    {
        RuleFor(x => x.TxNumber).NotEmpty().MaximumLength(20);
        RuleFor(x => x.BranchCode).NotEmpty().MaximumLength(3);
    }
}

public sealed class SaveRejectDocumentHandler(
    IUnitOfWork unitOfWork,
    IRejectStockStore store,
    IControlNumberAllocator allocator)
    : IRequestHandler<SaveRejectDocumentCommand, RejectDocumentDto>
{
    public Task<RejectDocumentDto> Handle(
        SaveRejectDocumentCommand request, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            if (!await store.SupplierExistsAsync(request.SupplierCode, ct))
            {
                throw Field("SupplierCode", "not-found", "Supplier was not found.");
            }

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
                txNumber = (await allocator.AllocateAsync(TransactionType.StockRejected, ct)).Value;
                controlNumber = await store.NextInventoryControlNumberAsync(ct);
            }
            else
            {
                txNumber = StockRejectNumber.Normalize(request.TxNumber);
            }

            return await store.SaveDraftAsync(new RejectDraft(
                txNumber, controlNumber, request.SupplierCode, request.StaffCode,
                request.OriginalInvoiceNumber, request.Particulars,
                request.RejectedOn, request.Lines), ct);
        }, cancellationToken);

    private static ValidationFailedException Field(string field, string code, string message) =>
        new(new[] { new ValidationFieldError(field, code, message) });
}

public sealed class PostRejectDocumentHandler(IUnitOfWork unitOfWork, IRejectStockStore store)
    : IRequestHandler<PostRejectDocumentCommand, RejectDocumentDto>
{
    public Task<RejectDocumentDto> Handle(
        PostRejectDocumentCommand request, CancellationToken cancellationToken) =>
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
                StockRejectNumber.Normalize(request.TxNumber), request.BranchCode, ct);
        }, cancellationToken);
}

public sealed class GetRejectDocumentHandler(IRejectStockStore store)
    : IRequestHandler<GetRejectDocumentQuery, RejectDocumentDto>
{
    public async Task<RejectDocumentDto> Handle(
        GetRejectDocumentQuery request, CancellationToken cancellationToken) =>
        await store.FindDocumentAsync(StockRejectNumber.Normalize(request.TxNumber), cancellationToken)
        ?? throw new ValidationFailedException(new[]
        {
            new ValidationFieldError(
                "TxNumber", "not-found",
                $"Stock rejected document '{request.TxNumber}' was not found."),
        });
}

public sealed class GetRecentRejectDocumentsHandler(IRejectStockStore store)
    : IRequestHandler<GetRecentRejectDocumentsQuery, IReadOnlyList<RecentRejectDocumentDto>>
{
    public Task<IReadOnlyList<RecentRejectDocumentDto>> Handle(
        GetRecentRejectDocumentsQuery request, CancellationToken cancellationToken) =>
        store.ListRecentAsync(Math.Clamp(request.Limit, 1, 20), cancellationToken);
}
