using xOpti.Application.Authorization;
using xOpti.Application.Common;
using xOpti.Application.Pipeline;
using xOpti.Application.Sales.Documents;

namespace xOpti.Application.Reporting;

public static class DailyClosingReportIds
{
    public const string DailyCashReceipts = "daily-cash-receipts";
    public const string SalesReturnJournal = "sales-return-journal";
    public const string ReceiptsReport = "receipts-report";
    public const string OrdersByDate = "orders-by-date";

    public static readonly IReadOnlyList<(string Id, string Title)> All = new[]
    {
        (DailyCashReceipts, "Daily Cash Receipts"),
        (SalesReturnJournal, "Sales Return Journal"),
        (ReceiptsReport, "Receipts Report"),
        (OrdersByDate, "Orders Report (By Date)"),
    };
}

public sealed record GetDailyClosingReportPdfQuery(string ReportId, DateOnly Date)
    : IQuery<RenderedDocument>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.ReportFinancial };
}

public interface IDailyClosingReportPdfStore
{
    Task<RenderedDocument> GenerateAsync(
        string reportId, DateOnly date, CancellationToken cancellationToken);
}

public interface IDailyClosingReportPdfWriter
{
    RenderedDocument DailyCashReceipts(DailyCashReceiptsDto report);
    RenderedDocument SalesReturnJournal(SalesReturnJournalDto report);
    RenderedDocument Receipts(ReceiptsReportDto report);
    RenderedDocument OrdersByDate(OrdersByDateDto report);
}

public sealed class GetDailyClosingReportPdfHandler(IDailyClosingReportPdfStore store)
    : IRequestHandler<GetDailyClosingReportPdfQuery, RenderedDocument>
{
    public Task<RenderedDocument> Handle(
        GetDailyClosingReportPdfQuery request, CancellationToken cancellationToken)
    {
        if (!DailyClosingReportIds.All.Any(row =>
                string.Equals(row.Id, request.ReportId, StringComparison.OrdinalIgnoreCase)))
        {
            throw new ValidationFailedException(new[]
            {
                new ValidationFieldError("ReportId", "not-found",
                    $"Daily Closing report '{request.ReportId}' is not available."),
            });
        }

        return store.GenerateAsync(request.ReportId, request.Date, cancellationToken);
    }
}
