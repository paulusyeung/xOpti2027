using System.Globalization;
using ClosedXML.Excel;
using xOpti.Application.Reporting;

namespace xOpti.Infrastructure.Documents;

/// <summary>ClosedXML export of the Daily Cash Receipts journal.</summary>
public sealed class ClosedXmlDailyCashReceiptsWriter : IDailyCashReceiptsExportWriter
{
    private const string CurrencyFormat = "\"$\"#,##0.00;(\"$\"#,##0.00)";
    private const string HeaderFill = "#E8EEF7";
    private static readonly DateOnly TaxCutover = new(2010, 7, 1);

    public byte[] Write(DailyCashReceiptsDto report)
    {
        var includePst = report.DateFrom < TaxCutover;
        var headers = new List<string>
        {
            "Date", "Invoice Number", "Order Number", "Staff Code", "Particulars",
            "Sales", includePst ? "GST" : "HST",
        };
        if (includePst) headers.Add("PST");
        headers.AddRange(new[]
        {
            "Gross Sales", "Deposit to Sales", "Balance Received", "Deposit Received", "Total",
        });

        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("Daily Cash Receipts");

        sheet.Cell(1, 1).Value = "Daily Cash Receipts";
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
            sheet.Cell(number, column++).Value = row.OrderNumber;
            sheet.Cell(number, column++).Value = row.StaffCode;
            sheet.Cell(number, column++).Value = row.Particulars;
            if (row.RowKind == "detail" || row.RowKind == "paymentMethodTotal"
                || row.RowKind == "daily" || row.RowKind == "total")
            {
                Number(sheet.Cell(number, column), row.Sales, CurrencyFormat); column++;
                Number(sheet.Cell(number, column), row.Gst, CurrencyFormat); column++;
                if (includePst)
                {
                    Number(sheet.Cell(number, column), row.Pst, CurrencyFormat); column++;
                }
                Number(sheet.Cell(number, column), row.GrossSales, CurrencyFormat); column++;
                Number(sheet.Cell(number, column), row.DepositToSales, CurrencyFormat); column++;
                Number(sheet.Cell(number, column), row.BalanceReceived, CurrencyFormat); column++;
                Number(sheet.Cell(number, column), row.DepositReceived, CurrencyFormat); column++;
                Number(sheet.Cell(number, column), row.RowTotal, CurrencyFormat);
            }

            if (row.RowKind != "detail")
            {
                sheet.Range(number, 1, number, headers.Count).Style.Font.Bold = true;
            }
        }

        var netRow = headerRow + 1 + report.Rows.Count;
        sheet.Cell(netRow, 5).Value = "* * * * * * Sales Amounts (excluding all taxes) : "
            + report.NetSales.ToString("0.00", CultureInfo.InvariantCulture);
        sheet.Range(netRow, 1, netRow, headers.Count).Style.Font.Bold = true;

        sheet.SheetView.FreezeRows(headerRow);
        if (report.Rows.Count > 0)
        {
            sheet.Range(headerRow, 1, netRow, headers.Count).SetAutoFilter();
        }

        var widths = new List<int> { 12, 16, 16, 11, 30, 14, 12 };
        if (includePst) widths.Add(12);
        widths.AddRange(new[] { 14, 16, 16, 16, 14 });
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
