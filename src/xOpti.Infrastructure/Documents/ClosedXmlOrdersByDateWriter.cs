using System.Globalization;
using ClosedXML.Excel;
using xOpti.Application.Reporting;

namespace xOpti.Infrastructure.Documents;

/// <summary>ClosedXML export of the Orders Report (By Date) journal.</summary>
public sealed class ClosedXmlOrdersByDateWriter : IOrdersByDateExportWriter
{
    private const string CurrencyFormat = "\"$\"#,##0.00;(\"$\"#,##0.00)";
    private const string HeaderFill = "#E8EEF7";

    public byte[] Write(OrdersByDateDto report)
    {
        var headers = new[]
        {
            "Date", "Order Number", "Staff Code", "Particular", "Deposit Method",
            "Order Amount", "Deposit Received", "Balance Due", "Invoice Number",
            "Deposit + Sales", "Deposit Only",
        };

        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("Orders Report (By Date)");

        sheet.Cell(1, 1).Value = "Orders Report (By Date)";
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
            sheet.Cell(number, column++).Value = row.Date;
            sheet.Cell(number, column++).Value = row.OrderNumber;
            sheet.Cell(number, column++).Value = row.StaffCode;
            sheet.Cell(number, column++).Value = row.Particulars;
            sheet.Cell(number, column++).Value = row.DepositMethod;
            if (row.RowKind == "detail" || row.RowKind == "daily" || row.RowKind == "total")
            {
                Number(sheet.Cell(number, column), row.OrderAmount, CurrencyFormat); column++;
                Number(sheet.Cell(number, column), row.DepositReceived, CurrencyFormat); column++;
                Number(sheet.Cell(number, column), row.BalanceDue, CurrencyFormat); column++;
                sheet.Cell(number, column++).Value = row.InvoiceNumber;
                Number(sheet.Cell(number, column), row.SalesAmount, CurrencyFormat); column++;
                Number(sheet.Cell(number, column), row.SalesDeposit, CurrencyFormat);
            }

            if (row.RowKind != "detail")
            {
                sheet.Range(number, 1, number, headers.Length).Style.Font.Bold = true;
            }
        }

        var footerRow = headerRow + 1 + report.Rows.Count;
        sheet.Cell(footerRow, 1).Value = "Order(s) counted : " + report.OrderCount;
        sheet.Cell(footerRow + 1, 1).Value = "Void Order(s) counted: " + report.VoidCount;
        var lastFooterRow = footerRow + 1;
        if (report.OrderCount > 0)
        {
            sheet.Cell(footerRow + 2, 1).Value = "Average Gross Sales per Order : $"
                + report.AverageGrossSalesPerOrder.ToString("0.00", CultureInfo.InvariantCulture);
            lastFooterRow = footerRow + 2;
        }
        sheet.Cell(lastFooterRow + 1, 1).Value =
            "Gross Sales Total (Order In Progress + Sales) : $"
            + report.GrossSalesTotal.ToString("0.00", CultureInfo.InvariantCulture);
        sheet.Range(footerRow, 1, lastFooterRow + 1, headers.Length).Style.Font.Bold = true;

        sheet.SheetView.FreezeRows(headerRow);
        if (report.Rows.Count > 0)
        {
            sheet.Range(headerRow, 1, headerRow + report.Rows.Count, headers.Length).SetAutoFilter();
        }

        var widths = new[] { 12, 16, 11, 44, 16, 14, 16, 13, 16, 16, 14 };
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
