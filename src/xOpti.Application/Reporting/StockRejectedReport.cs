using FluentValidation;
using xOpti.Application.Authorization;
using xOpti.Application.Common;
using xOpti.Application.Pipeline;
using xOpti.Application.Sales.Documents;

namespace xOpti.Application.Reporting;

public sealed record StockRejectedLine(
    string Description,
    int Qty,
    decimal UnitCost,
    decimal NetAmount,
    decimal Gst,
    decimal Pst,
    decimal GrossAmount);

/// <summary>Legacy Crystal Stock Rejected Journal projection for one RJ document.</summary>
public sealed record StockRejectedReport(
    string TxNumber,
    DateTimeOffset DateOfEntry,
    string? StaffCode,
    string? PurchaseNumber,
    string? SupplierName,
    IReadOnlyList<StockRejectedLine> Lines,
    string StatusText = "")
{
    public int TotalQty => Lines.Sum(line => line.Qty);

    public decimal TotalNet => Lines.Sum(line => line.NetAmount);

    public decimal TotalGst => Lines.Sum(line => line.Gst);

    public decimal TotalPst => Lines.Sum(line => line.Pst);

    public decimal TotalGross => Lines.Sum(line => line.GrossAmount);
}

public interface IStockRejectedStore
{
    Task<StockRejectedReport?> GetAsync(string txNumber, CancellationToken cancellationToken);
}

public sealed record PrintStockRejectedCommand(string TransactionNumber, string Reason)
    : ICommand<RenderedDocument>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.ReportFinancial };

    public static string Normalize(string value)
    {
        var trimmed = value.Trim().ToUpperInvariant();
        var digits = trimmed.StartsWith("RJ", StringComparison.Ordinal)
            ? trimmed[2..]
            : trimmed;
        return int.TryParse(digits, out var number) && number > 0
            ? $"RJ{number:D8}"
            : trimmed.StartsWith("RJ", StringComparison.Ordinal)
                ? trimmed
                : "RJ" + trimmed;
    }
}

public sealed class PrintStockRejectedCommandValidator
    : AbstractValidator<PrintStockRejectedCommand>
{
    public PrintStockRejectedCommandValidator()
    {
        RuleFor(x => x.TransactionNumber).NotEmpty().MaximumLength(20);
        RuleFor(x => x.Reason).NotEmpty().MinimumLength(3).MaximumLength(500);
    }
}

public sealed class PrintStockRejectedHandler(
    IStockRejectedStore store,
    IReportRenderer renderer)
    : IRequestHandler<PrintStockRejectedCommand, RenderedDocument>
{
    public async Task<RenderedDocument> Handle(
        PrintStockRejectedCommand request, CancellationToken cancellationToken)
    {
        var txNumber = PrintStockRejectedCommand.Normalize(request.TransactionNumber);
        var report = await store.GetAsync(txNumber, cancellationToken);
        if (report is null)
        {
            throw new DomainRuleException($"No stock rejected journal found for '{txNumber}'.");
        }

        return renderer.RenderStockRejected(report);
    }
}
