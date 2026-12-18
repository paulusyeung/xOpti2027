using FluentValidation;
using xOpti.Application.Authorization;
using xOpti.Application.Common;
using xOpti.Application.Pipeline;
using xOpti.Application.Ports;
using xOpti.Domain.Values;

namespace xOpti.Application.Purchasing.ReceiveStock;

/// <summary>SR number formatting shared by find, save and print.</summary>
public static class StockReceiptNumber
{
    /// <summary>
    /// Accepts "1234", "SR1234", "sr 1234" and "SR00001234" and returns
    /// "SR" plus the digits padded to eight places.
    /// </summary>
    public static string Normalize(string value)
    {
        var trimmed = value.Trim().ToUpperInvariant();
        var digits = new string(trimmed.Where(char.IsDigit).ToArray());
        return digits.Length == 0
            ? (trimmed.StartsWith("SR", StringComparison.Ordinal) ? trimmed : "SR" + trimmed)
            : "SR" + digits.PadLeft(8, '0');
    }
}

public sealed record StockReceiptLineDto(
    int RowNo,
    string Sku,
    string LotNo,
    int Qty,
    decimal UnitCost,
    decimal MarkDownAmount,
    double MarkDownPercent,
    decimal UnitLsp,
    string TaxCode,
    decimal GstAmount,
    decimal PstAmount,
    decimal Amount);

public sealed record StockReceiptDto(
    string TxNumber,
    string ControlNumber,
    string Status,
    string StatusText,
    DateOnly ReceivedOn,
    string? StaffCode,
    string? SupplierCode,
    string? PurchaseOrderNumber,
    string? InvoiceNumber,
    string? Particulars,
    decimal Freight,
    int TotalQuantity,
    decimal NetPurchase,
    decimal TotalTax,
    decimal GrossPurchase,
    IReadOnlyList<StockReceiptLineDto> Lines);

public sealed record SaveStockReceiptLine(
    string Sku,
    string LotNo,
    int Qty,
    decimal UnitCost,
    decimal MarkDownAmount,
    double MarkDownPercent,
    decimal UnitLsp,
    string TaxCode,
    decimal GstAmount,
    decimal PstAmount);

public sealed record ReceiptDraft(
    string TxNumber,
    string? ControlNumber,
    string SupplierCode,
    string? StaffCode,
    string? PurchaseOrderNumber,
    string? InvoiceNumber,
    string? Particulars,
    decimal Freight,
    DateOnly ReceivedOn,
    IReadOnlyList<SaveStockReceiptLine> Lines,
    decimal TaxAmount = 0);

public sealed record SaveStockReceiptCommand(
    string? TxNumber,
    string SupplierCode,
    string? StaffCode,
    string? PurchaseOrderNumber,
    string? InvoiceNumber,
    string? Particulars,
    decimal Freight,
    DateOnly ReceivedOn,
    IReadOnlyList<SaveStockReceiptLine> Lines,
    string? IdempotencyKey,
    decimal TaxAmount = 0)
    : ICommand<StockReceiptDto>, IRequiresIdempotencyKey, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.InventoryReceive };
}

public sealed record PostStockReceiptCommand(string TxNumber, string BranchCode)
    : ICommand<StockReceiptDto>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.InventoryReceive };
}

public sealed record GetStockReceiptQuery(string TxNumber)
    : IQuery<StockReceiptDto>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.InventoryReceive };
}

public sealed record RecentStockReceiptDto(
    string TxNumber,
    string Status,
    string StatusText,
    DateOnly DateOfEntry,
    decimal TotalCost,
    string? SupplierCode,
    string? SupplierName);

public sealed record GetRecentStockReceiptsQuery(int Limit)
    : IQuery<IReadOnlyList<RecentStockReceiptDto>>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.InventoryReceive };
}

public sealed class GetRecentStockReceiptsHandler(IReceiptStore store)
    : IRequestHandler<GetRecentStockReceiptsQuery, IReadOnlyList<RecentStockReceiptDto>>
{
    public Task<IReadOnlyList<RecentStockReceiptDto>> Handle(
        GetRecentStockReceiptsQuery request, CancellationToken cancellationToken) =>
        store.ListRecentAsync(Math.Clamp(request.Limit, 1, 20), cancellationToken);
}

public sealed class SaveStockReceiptCommandValidator : AbstractValidator<SaveStockReceiptCommand>
{
    public SaveStockReceiptCommandValidator()
    {
        RuleFor(x => x.SupplierCode).NotEmpty().MaximumLength(4);
        RuleFor(x => x.StaffCode).MaximumLength(4);
        RuleFor(x => x.PurchaseOrderNumber).MaximumLength(10);
        RuleFor(x => x.InvoiceNumber).MaximumLength(10);
        RuleFor(x => x.Particulars).MaximumLength(500);
        RuleFor(x => x.ReceivedOn).NotEqual(default(DateOnly))
            .WithMessage("A received date is required.");
        RuleFor(x => x.Freight).GreaterThanOrEqualTo(0)
            .Must(value => decimal.Round(value, 4) == value)
            .WithMessage("Freight allows at most four decimals.");
        RuleFor(x => x.Lines).NotEmpty();
        RuleForEach(x => x.Lines).ChildRules(line =>
        {
            line.RuleFor(item => item.Sku).NotEmpty().MaximumLength(13);
            line.RuleFor(item => item.LotNo).MaximumLength(10);
            line.RuleFor(item => item.Qty).GreaterThan(0);
            line.RuleFor(item => item.UnitCost).GreaterThanOrEqualTo(0)
                .Must(value => decimal.Round(value, 4) == value);
            line.RuleFor(item => item.MarkDownAmount).GreaterThanOrEqualTo(0)
                .Must((item, value) => value <= item.UnitCost)
                .WithMessage("Markdown cannot exceed the unit cost.")
                .Must(value => decimal.Round(value, 4) == value);
            line.RuleFor(item => item.MarkDownPercent).InclusiveBetween(0, 100);
            line.RuleFor(item => item.UnitLsp).GreaterThanOrEqualTo(0)
                .Must(value => decimal.Round(value, 4) == value);
            line.RuleFor(item => item.TaxCode).MaximumLength(1);
            line.RuleFor(item => item.GstAmount).GreaterThanOrEqualTo(0);
            line.RuleFor(item => item.PstAmount).GreaterThanOrEqualTo(0);
        });
    }
}

public sealed class PostStockReceiptCommandValidator : AbstractValidator<PostStockReceiptCommand>
{
    public PostStockReceiptCommandValidator()
    {
        RuleFor(x => x.TxNumber).NotEmpty().MaximumLength(20);
        RuleFor(x => x.BranchCode).NotEmpty().MaximumLength(3);
    }
}

public sealed class SaveStockReceiptHandler(
    IUnitOfWork unitOfWork,
    IReceiptStore store,
    IControlNumberAllocator allocator)
    : IRequestHandler<SaveStockReceiptCommand, StockReceiptDto>
{
    public Task<StockReceiptDto> Handle(
        SaveStockReceiptCommand request, CancellationToken cancellationToken) =>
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
                txNumber = (await allocator.AllocateAsync(TransactionType.StockReceived, ct)).Value;
                controlNumber = await store.NextInventoryControlNumberAsync(ct);
            }
            else
            {
                txNumber = StockReceiptNumber.Normalize(request.TxNumber);
            }

            return await store.SaveDraftAsync(new ReceiptDraft(
                txNumber, controlNumber, request.SupplierCode, request.StaffCode,
                request.PurchaseOrderNumber, request.InvoiceNumber, request.Particulars,
                request.Freight, request.ReceivedOn, request.Lines, request.TaxAmount), ct);
        }, cancellationToken);

    private static ValidationFailedException Field(string field, string code, string message) =>
        new(new[] { new ValidationFieldError(field, code, message) });
}

public sealed class PostStockReceiptHandler(IUnitOfWork unitOfWork, IReceiptStore store)
    : IRequestHandler<PostStockReceiptCommand, StockReceiptDto>
{
    public Task<StockReceiptDto> Handle(
        PostStockReceiptCommand request, CancellationToken cancellationToken) =>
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
                StockReceiptNumber.Normalize(request.TxNumber), request.BranchCode, ct);
        }, cancellationToken);
}

public sealed class GetStockReceiptHandler(IReceiptStore store)
    : IRequestHandler<GetStockReceiptQuery, StockReceiptDto>
{
    public async Task<StockReceiptDto> Handle(
        GetStockReceiptQuery request, CancellationToken cancellationToken) =>
        await store.FindReceiptAsync(StockReceiptNumber.Normalize(request.TxNumber), cancellationToken)
        ?? throw new ValidationFailedException(new[]
        {
            new ValidationFieldError(
                "TxNumber", "not-found",
                $"Stock received document '{request.TxNumber}' was not found."),
        });
}
