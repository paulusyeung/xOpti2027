using System.Globalization;
using ClosedXML.Excel;
using xOpti.Application.Reporting;

namespace xOpti.Infrastructure.Documents;

/// <summary>ClosedXML export of the Sales Report journal.</summary>
public sealed class ClosedXmlSalesReportWriter : ISalesReportExportWriter
{
    private const string CurrencyFormat = "\"$\"#,##0.00;(\"$\"#,##0.00)";
    private const string HeaderFill = "#E8EEF7";
    private static readonly DateOnly TaxCutover = new(2010, 7, 1);

    public byte[] Write(SalesReportDto report)
    {
        var includePst = report.DateFrom < TaxCutover;
        var headers = new List<string>
        {
            "Date", "Invoice Number", "Staff Code", "Order Number", "Particular",
            "Sales Amount", includePst ? "GST" : "HST",
        };
        if (includePst) headers.Add("PST");
        headers.AddRange(new[] { "Gross Sales", "Deposit To Sales", "Payment Received" });

        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("Sales Report");

        sheet.Cell(1, 1).Value = "Sales Report";
        sheet.Cell(1, 1).Style.Font.Bold = true;
        sheet.Cell(1, 1).Style.Font.FontSize = 14;
        sheet.Cell(2, 1).Value = "Date between "
            + report.DateFrom.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            + " and " + report.DateTo.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        sheet.Range(1, 1, 1, headers.Count).Merge();
        sheet.Range(2, 1, 2, headers.Count).Merge();
        sheet.Range(1, 1, 2, headers.Count).Style.Alignment.Horizontal =
            XLAlignmentHorizontalValues.Left;

        const int headerRow = 4;
        for (var column = 0; column < headers.Count; column++)
        {
            sheet.Cell(headerRow, column + 1).Value = headers[column];
        }
        sheet.Range(headerRow, 1, headerRow, headers.Count).Style.Font.Bold = true;
        sheet.Range(headerRow, 1, headerRow, headers.Count).Style.Fill.BackgroundColor =
            XLColor.FromHtml(HeaderFill);

        for (var index = 0; index < report.Rows.Count; index++)
        {
            var row = report.Rows[index];
            var number = headerRow + 1 + index;
            var column = 1;
            sheet.Cell(number, column++).Value = row.Date;
            sheet.Cell(number, column++).Value = row.InvoiceNumber;
            sheet.Cell(number, column++).Value = row.StaffCode;
            sheet.Cell(number, column++).Value = row.OrderNumber;
            sheet.Cell(number, column++).Value = row.Particulars;
            if (row.RowKind == "detail" || row.RowKind.StartsWith("daily", StringComparison.Ordinal)
                || row.RowKind == "total")
            {
                Number(sheet.Cell(number, column), row.SalesAmount, CurrencyFormat); column++;
                Number(sheet.Cell(number, column), row.Gst, CurrencyFormat); column++;
                if (includePst)
                {
                    Number(sheet.Cell(number, column), row.Pst, CurrencyFormat); column++;
                }
                Number(sheet.Cell(number, column), row.GrossSales, CurrencyFormat); column++;
                Number(sheet.Cell(number, column), row.DepositToSales, CurrencyFormat); column++;
                Number(sheet.Cell(number, column), row.PaymentReceived, CurrencyFormat);
            }

            if (row.RowKind != "detail")
            {
                sheet.Range(number, 1, number, headers.Count).Style.Font.Bold = true;
            }
        }

        var footerRow = headerRow + 1 + report.Rows.Count;
        sheet.Cell(footerRow, 1).Value = "Invoice(s) counted : " + report.InvoiceCount;
        sheet.Cell(footerRow + 1, 1).Value =
            "Refund Invoice(s) counted: " + report.RefundCount;
        var lastFooterRow = footerRow + 1;
        if (report.InvoiceCount > 0)
        {
            sheet.Cell(footerRow + 2, 1).Value = "Average Gross Sales per Invoice : $"
                + report.AverageGrossSalesPerInvoice.ToString("0.00", CultureInfo.InvariantCulture);
            lastFooterRow = footerRow + 2;
        }
        sheet.Range(footerRow, 1, lastFooterRow, headers.Count).Style.Font.Bold = true;

        sheet.SheetView.FreezeRows(headerRow);
        if (report.Rows.Count > 0)
        {
            sheet.Range(headerRow, 1, headerRow + report.Rows.Count, headers.Count).SetAutoFilter();
        }

        var widths = new List<int> { 12, 28, 11, 16, 36, 14, 12 };
        if (includePst) widths.Add(12);
        widths.AddRange(new[] { 14, 16, 16 });
        for (var column = 0; column < widths.Count; column++)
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
