using xOpti.Application.Customers;
using xOpti.Application.Sales.Documents;
using xOpti.Application.Wholesale;

namespace xOpti.Application.Reporting;

/// <summary>
/// Reporting port for approved document layouts. Implementations render the
/// supplied projection without re-reading posting data.
/// </summary>
public interface IReportRenderer
{
    RenderedDocument RenderPackingList(
        WholesalePackingListDto document, bool duplicate, ReportLetterheadDto letterhead);

    RenderedDocument RenderWholesaleStatement(WholesaleStatementDto statement, bool duplicate);

    RenderedDocument RenderReport(ReportDocument document);

    RenderedDocument RenderCustomerStatement(CustomerStatementDto statement, bool duplicate);

    RenderedDocument RenderBarCodeTags(BarCodeTagDocument document, ReportLetterheadDto letterhead);

    RenderedDocument RenderClaimReceiptReport(ClaimReceiptReport report, ReportLetterheadDto letterhead);

    RenderedDocument RenderInvoiceReport(InvoiceReport report, ReportLetterheadDto letterhead);

    RenderedDocument RenderOrderReport(OrderReport report, ReportLetterheadDto letterhead);

    RenderedDocument RenderPrescriptionReport(
        PrescriptionReportDto report, ReportLetterheadDto letterhead);

    RenderedDocument RenderStockAdjustment(StockAdjustmentReport report);

    RenderedDocument RenderStockReceived(StockReceivedReport report);

    RenderedDocument RenderStockRejected(StockRejectedReport report);
}
