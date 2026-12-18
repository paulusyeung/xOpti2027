using FluentValidation;
using xOpti.Application.Authorization;
using xOpti.Application.Common;
using xOpti.Application.Pipeline;
using xOpti.Application.Sales.Documents;

namespace xOpti.Application.Reporting;

public sealed record StockReceivedLine(
    string Description, int Qty, decimal UnitLsp, decimal UnitCost);

/// <summary>Legacy Crystal Stock Received Journal projection for one SR document.</summary>
public sealed record StockReceivedReport(
    string TxNumber,
    DateTimeOffset DateOfEntry,
    string? InvoiceNumber,
    string? PurchaseNumber,
    string? SupplierName,
    string? StaffCode,
    decimal NetPurchase,
    decimal AllTax,
    decimal Freight,
    decimal GrossPurchase,
    IReadOnlyList<StockReceivedLine> Lines,
    string StatusText = "")
{
    public int TotalQty => Lines.Sum(line => line.Qty);

    public decimal TotalAmount => Lines.Sum(line => line.UnitCost * line.Qty);
}

public interface IStockReceivedStore
{
    Task<StockReceivedReport?> GetAsync(string txNumber, CancellationToken cancellationToken);
}

public sealed record PrintStockReceivedCommand(string TransactionNumber, string Reason)
    : ICommand<RenderedDocument>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.ReportFinancial };

    public static string Normalize(string value)
    {
        var trimmed = value.Trim().ToUpperInvariant();
        var digits = trimmed.StartsWith("SR", StringComparison.Ordinal)
            ? trimmed[2..]
            : trimmed;
        return int.TryParse(digits, out var number) && number > 0
            ? $"SR{number:D8}"
            : trimmed.StartsWith("SR", StringComparison.Ordinal)
                ? trimmed
                : "SR" + trimmed;
    }
}

public sealed class PrintStockReceivedCommandValidator
    : AbstractValidator<PrintStockReceivedCommand>
{
    public PrintStockReceivedCommandValidator()
    {
        RuleFor(x => x.TransactionNumber).NotEmpty().MaximumLength(20);
        RuleFor(x => x.Reason).NotEmpty().MinimumLength(3).MaximumLength(500);
    }
}

public sealed class PrintStockReceivedHandler(
    IStockReceivedStore store,
    IReportRenderer renderer)
    : IRequestHandler<PrintStockReceivedCommand, RenderedDocument>
{
    public async Task<RenderedDocument> Handle(
        PrintStockReceivedCommand request, CancellationToken cancellationToken)
    {
        var txNumber = PrintStockReceivedCommand.Normalize(request.TransactionNumber);
        var report = await store.GetAsync(txNumber, cancellationToken);
        if (report is null)
        {
            throw new DomainRuleException($"No stock received journal found for '{txNumber}'.");
        }

        return renderer.RenderStockReceived(report);
    }
}
