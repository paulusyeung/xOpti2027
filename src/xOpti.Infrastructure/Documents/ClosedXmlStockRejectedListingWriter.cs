using ClosedXML.Excel;
using xOpti.Application.Reporting;

namespace xOpti.Infrastructure.Documents;

/// <summary>ClosedXML export of the Stock Rejected Journal listing.</summary>
public sealed class ClosedXmlStockRejectedListingWriter : IStockRejectedListingExportWriter
{
    private const string CurrencyFormat = "\"$\"#,##0.00;(\"$\"#,##0.00)";
    private const string QuantityFormat = "#,##0;(#,##0)";
    private const string HeaderFill = "#E8EEF7";

    public byte[] Write(StockRejectedListingDto report)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("Stock Rejected");

        sheet.Cell(1, 1).Value = "Stock Rejected";
        sheet.Cell(1, 1).Style.Font.Bold = true;
        sheet.Cell(1, 1).Style.Font.FontSize = 14;
        sheet.Cell(2, 1).Value = "Date between "
            + report.DateFrom.ToString("yyyy-MM-dd")
            + " and " + report.DateTo.ToString("yyyy-MM-dd");
        sheet.Range(1, 1, 1, 12).Merge();
        sheet.Range(2, 1, 2, 12).Merge();

        const int headerRow = 4;
        var headers = new[]
        {
            "Date", "Reject Number", "Staff Code", "Purchase Number", "Supplier",
            "SKU Brief Note", "Quantity", "Unit Cost", "Net Amounts", "GST", "PST", "Gross Amounts",
        };
        for (var column = 0; column < headers.Length; column++)
        {
            sheet.Cell(headerRow, column + 1).Value = headers[column];
        }
        sheet.Range(headerRow, 1, headerRow, headers.Length).Style.Font.Bold = true;
        sheet.Range(headerRow, 1, headerRow, headers.Length).Style.Fill.BackgroundColor =
            XLColor.FromHtml(HeaderFill);

        for (var index = 0; index < report.Rows.Count; index++)
        {
            var row = report.Rows[index];
            var number = headerRow + 1 + index;
            sheet.Cell(number, 1).Value = row.Date;
            sheet.Cell(number, 2).Value = row.RejectNumber;
            sheet.Cell(number, 3).Value = row.StaffCode;
            sheet.Cell(number, 4).Value = row.PurchaseNumber;
            sheet.Cell(number, 5).Value = row.SupplierName;
            sheet.Cell(number, 6).Value = row.Particular;
            Number(sheet.Cell(number, 7), row.Quantity, QuantityFormat);
            if (row.RowKind == "detail")
            {
                Number(sheet.Cell(number, 8), row.UnitCost, CurrencyFormat);
            }
            Number(sheet.Cell(number, 9), row.NetAmount, CurrencyFormat);
            Number(sheet.Cell(number, 10), row.Gst, CurrencyFormat);
            Number(sheet.Cell(number, 11), row.Pst, CurrencyFormat);
            Number(sheet.Cell(number, 12), row.GrossAmount, CurrencyFormat);

            if (row.RowKind != "detail")
            {
                sheet.Range(number, 1, number, headers.Length).Style.Font.Bold = true;
            }
        }

        sheet.SheetView.FreezeRows(headerRow);
        if (report.Rows.Count > 0)
        {
            sheet.Range(headerRow, 1, headerRow + report.Rows.Count, headers.Length)
                .SetAutoFilter();
        }

        var widths = new[] { 12, 16, 11, 16, 28, 36, 12, 12, 14, 12, 12, 14 };
        for (var column = 0; column < widths.Length; column++)
        {
            sheet.Column(column + 1).Width = widths[column];
        }

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    private static void Number(IXLCell cell, decimal value, string format)
    {
        cell.Value = value;
        cell.Style.NumberFormat.Format = format;
        cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
    }
}
