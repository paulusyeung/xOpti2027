using xOpti.Application.Reporting;
using xOpti.Application.Sales.Documents;

namespace xOpti.Infrastructure.Repositories;

public sealed class EfDailyClosingReportPdfStore(
    IDailyCashReceiptsStore dailyCashReceipts,
    ISalesReturnJournalReportStore salesReturnJournal,
    IReceiptsReportStore receipts,
    IOrdersByDateReportStore ordersByDate,
    IDailyClosingReportPdfWriter writer) : IDailyClosingReportPdfStore
{
    public async Task<RenderedDocument> GenerateAsync(
        string reportId, DateOnly date, CancellationToken cancellationToken)
    {
        var id = reportId.ToLowerInvariant();
        return id switch
        {
            DailyClosingReportIds.DailyCashReceipts => writer.DailyCashReceipts(
                await dailyCashReceipts.QueryAsync(date, date, cancellationToken)),
            DailyClosingReportIds.SalesReturnJournal => writer.SalesReturnJournal(
                await salesReturnJournal.QueryAsync(date, date, cancellationToken)),
            DailyClosingReportIds.ReceiptsReport => writer.Receipts(
                await receipts.QueryAsync(date, date, cancellationToken)),
            DailyClosingReportIds.OrdersByDate => writer.OrdersByDate(
                await ordersByDate.QueryAsync(date, date, cancellationToken)),
            _ => throw new InvalidOperationException("The Daily Closing report was not found."),
        };
    }
}
