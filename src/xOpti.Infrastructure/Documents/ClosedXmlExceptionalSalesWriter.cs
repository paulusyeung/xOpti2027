using System.Globalization;
using ClosedXML.Excel;
using xOpti.Application.Reporting;

namespace xOpti.Infrastructure.Documents;

/// <summary>ClosedXML export of the Exceptional Sales Report.</summary>
public sealed class ClosedXmlExceptionalSalesWriter : IExceptionalSalesExportWriter
{
    private const string CurrencyFormat = "\"$\"#,##0.00;(\"$\"#,##0.00)";
    private const string QuantityFormat = "#,##0;-#,##0";
    private const string PercentFormat = "#,##0.00;(#,##0.00)";
    private const string HeaderFill = "#E8EEF7";

    public byte[] Write(ExceptionalSalesDto report)
    {
        var headers = new[]
        {
            "Invoice Number", "Date", "Staff Code", "Order Number", "Customer",
            "Particular", "Units", "Sales Amount", "Cost Amounts", "Margin", "Margin %",
        };

        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("Exceptional Sales Report");

        sheet.Cell(1, 1).Value = "Exceptional Sales Report";
        sheet.Cell(1, 1).Style.Font.Bold = true;
        sheet.Cell(1, 1).Style.Font.FontSize = 14;
        sheet.Cell(2, 1).Value = "Date between "
            + report.DateFrom.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            + " and " + report.DateTo.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        sheet.Cell(3, 1).Value = "Gross Margin below " + Percent(report.PctBelow)
            + "% or above " + Percent(report.PctAbove) + "%";
        sheet.Range(1, 1, 1, headers.Length).Merge();
        sheet.Range(2, 1, 2, headers.Length).Merge();
        sheet.Range(3, 1, 3, headers.Length).Merge();
        sheet.Range(1, 1, 3, headers.Length).Style.Alignment.Horizontal =
            XLAlignmentHorizontalValues.Left;

        const int headerRow = 5;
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
            sheet.Cell(number, column++).Value = row.InvoiceNumber;
            sheet.Cell(number, column++).Value = row.Date;
            sheet.Cell(number, column++).Value = row.StaffCode;
            sheet.Cell(number, column++).Value = row.OrderNumber;
            sheet.Cell(number, column++).Value = row.CustomerName;
            sheet.Cell(number, column++).Value = row.Particulars;
            Number(sheet.Cell(number, column++), row.Units, QuantityFormat);
            Number(sheet.Cell(number, column++), row.SalesAmount, CurrencyFormat);
            Number(sheet.Cell(number, column++), row.CostAmounts, CurrencyFormat);
            Number(sheet.Cell(number, column++), row.Margin, CurrencyFormat);
            Number(sheet.Cell(number, column), row.MarginPct, PercentFormat);
        }

        var footerRow = headerRow + 1 + report.Rows.Count;
        sheet.Cell(footerRow, 9).Value = "Records printed: " + report.RecordsPrinted;
        sheet.Range(footerRow, 1, footerRow, headers.Length).Style.Font.Bold = true;

        sheet.SheetView.FreezeRows(headerRow);
        if (report.Rows.Count > 0)
        {
            sheet.Range(headerRow, 1, headerRow + report.Rows.Count, headers.Length)
                .SetAutoFilter();
        }

        var widths = new[] { 16, 12, 11, 16, 24, 34, 8, 14, 14, 14, 11 };
        for (var column = 0; column < widths.Length; column++)
        {
            sheet.Column(column + 1).Width = widths[column];
        }

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    private static string Percent(decimal value) =>
        value.ToString("0.##", CultureInfo.InvariantCulture);

    private static void Number(IXLCell cell, decimal value, string format)
    {
        cell.Value = value;
        cell.Style.NumberFormat.Format = format;
        cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
    }
}
