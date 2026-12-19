using FluentValidation;
using xOpti.Application.Authorization;
using xOpti.Application.Common;
using xOpti.Application.Pipeline;
using xOpti.Application.Sales.Documents;

namespace xOpti.Application.Reporting;

public sealed record StockAdjustmentLine(string Description, int Qty, decimal Amount);

/// <summary>Legacy Crystal Stock Adjustment projection for one SJ document.</summary>
public sealed record StockAdjustmentReport(
    string TxNumber,
    DateTimeOffset DateOfEntry,
    string? RefNumber,
    string? Particulars,
    string? StaffCode,
    IReadOnlyList<StockAdjustmentLine> Lines,
    string StatusText = "")
{
    public int TotalQty => Lines.Sum(line => line.Qty);

    public decimal TotalAmount => Lines.Sum(line => line.Amount);
}

public interface IStockAdjustmentStore
{
    Task<StockAdjustmentReport?> GetAsync(string txNumber, CancellationToken cancellationToken);
}

public sealed record PrintStockAdjustmentCommand(string TransactionNumber, string Reason)
    : ICommand<RenderedDocument>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.ReportFinancial };

    public static string Normalize(string value)
    {
        var trimmed = value.Trim().ToUpperInvariant();
        var digits = trimmed.StartsWith("SJ", StringComparison.Ordinal)
            ? trimmed[2..]
            : trimmed;
        return int.TryParse(digits, out var number) && number > 0
            ? $"SJ{number:D8}"
            : trimmed.StartsWith("SJ", StringComparison.Ordinal)
                ? trimmed
                : "SJ" + trimmed;
    }
}

public sealed class PrintStockAdjustmentCommandValidator
    : AbstractValidator<PrintStockAdjustmentCommand>
{
    public PrintStockAdjustmentCommandValidator()
    {
        RuleFor(x => x.TransactionNumber).NotEmpty().MaximumLength(20);
        RuleFor(x => x.Reason).NotEmpty().MinimumLength(3).MaximumLength(500);
    }
}

public sealed class PrintStockAdjustmentHandler(
    IStockAdjustmentStore store,
    IReportRenderer renderer)
    : IRequestHandler<PrintStockAdjustmentCommand, RenderedDocument>
{
    public async Task<RenderedDocument> Handle(
        PrintStockAdjustmentCommand request, CancellationToken cancellationToken)
    {
        var txNumber = PrintStockAdjustmentCommand.Normalize(request.TransactionNumber);
        var report = await store.GetAsync(txNumber, cancellationToken);
        if (report is null)
        {
            throw new DomainRuleException($"No stock adjustment found for '{txNumber}'.");
        }

        return renderer.RenderStockAdjustment(report);
    }
}
