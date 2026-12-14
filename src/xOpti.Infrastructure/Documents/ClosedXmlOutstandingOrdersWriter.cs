using System.Globalization;
using ClosedXML.Excel;
using xOpti.Application.Reporting;

namespace xOpti.Infrastructure.Documents;

/// <summary>ClosedXML export of the Outstanding Orders on hand listing.</summary>
public sealed class ClosedXmlOutstandingOrdersWriter : IOutstandingOrdersExportWriter
{
    private const string CurrencyFormat = "\"$\"#,##0.00;(\"$\"#,##0.00)";
    private const string HeaderFill = "#E8EEF7";

    public byte[] Write(OutstandingOrdersDto report)
    {
        var headers = new[]
        {
            "Order No", "Date", "Particular", "Customer Name", "Home Phone",
            "Office Phone", "Deposit Method", "Gross Sales", "Deposit Received",
            "Balance Due",
        };

        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("Outstanding Orders on hand");

        sheet.Cell(1, 1).Value = "Outstanding Orders on hand";
        sheet.Cell(1, 1).Style.Font.Bold = true;
        sheet.Cell(1, 1).Style.Font.FontSize = 14;
        sheet.Cell(2, 1).Value = "Date between "
            + report.DateFrom.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            + " and " + report.DateTo.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        sheet.Range(1, 1, 1, headers.Length).Merge();
        sheet.Range(2, 1, 2, headers.Length).Merge();
        sheet.Range(1, 1, 2, headers.Length).Style.Alignment.Horizontal =
            XLAlignmentHorizontalValues.Left;

        const int headerRow = 4;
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
            var column = 1;
            sheet.Cell(number, column++).Value = row.OrderNumber;
            sheet.Cell(number, column++).Value = row.Date;
            sheet.Cell(number, column++).Value = row.Particulars;
            sheet.Cell(number, column++).Value = row.CustomerName;
            sheet.Cell(number, column++).Value = row.HomePhone;
            sheet.Cell(number, column++).Value = row.OfficePhone;
            sheet.Cell(number, column++).Value = row.DepositMethod;
            if (row.RowKind == "detail" || row.RowKind == "total")
            {
                Number(sheet.Cell(number, column), row.GrossSales, CurrencyFormat); column++;
                Number(sheet.Cell(number, column), row.DepositReceived, CurrencyFormat); column++;
                Number(sheet.Cell(number, column), row.BalanceDue, CurrencyFormat);
            }

            if (row.RowKind != "detail")
            {
                sheet.Range(number, 1, number, headers.Length).Style.Font.Bold = true;
            }
        }

        if (report.OrderCount > 0)
        {
            var footerRow = headerRow + 1 + report.Rows.Count;
            sheet.Cell(footerRow, 1).Value = "(Average Gross Sales per Order : $"
                + report.AverageGrossSalesPerOrder.ToString("0.00", CultureInfo.InvariantCulture) + ")";
            sheet.Range(footerRow, 1, footerRow, headers.Length).Style.Font.Bold = true;
        }

        sheet.SheetView.FreezeRows(headerRow);
        if (report.Rows.Count > 0)
        {
            sheet.Range(headerRow, 1, headerRow + report.Rows.Count, headers.Length).SetAutoFilter();
        }

        var widths = new[] { 13, 12, 28, 26, 18, 18, 16, 14, 16, 13 };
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
