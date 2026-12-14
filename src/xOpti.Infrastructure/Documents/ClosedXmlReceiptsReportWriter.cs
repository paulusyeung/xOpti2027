using System.Globalization;
using ClosedXML.Excel;
using xOpti.Application.Reporting;

namespace xOpti.Infrastructure.Documents;

/// <summary>
/// ClosedXML export of the Receipts Report: the receipts journal sheet
/// plus the tender cross-tab summary sheet.
/// </summary>
public sealed class ClosedXmlReceiptsReportWriter : IReceiptsReportExportWriter
{
    private const string CurrencyFormat = "\"$\"#,##0.00;(\"$\"#,##0.00)";
    private const string HeaderFill = "#E8EEF7";

    public byte[] Write(ReceiptsReportDto report)
    {
        using var workbook = new XLWorkbook();
        WriteDetail(workbook, report);
        WriteSummary(workbook, report);

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    private static void WriteDetail(XLWorkbook workbook, ReceiptsReportDto report)
    {
        var headers = new[]
        {
            "Date", "Order Number", "Invoice Number", "Particulars",
            "Deposit To Sales", "Balance Received", "Deposit Received", "Total",
        };

        var sheet = workbook.Worksheets.Add("Receipts Report");

        sheet.Cell(1, 1).Value = "Receipts Report";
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
            sheet.Cell(number, column++).Value = row.InvoiceNumber;
            sheet.Cell(number, column++).Value = row.Particulars;
            if (row.RowKind == "detail" || row.RowKind == "paymentMethodTotal"
                || row.RowKind == "daily" || row.RowKind == "total")
            {
                Number(sheet.Cell(number, column), row.DepositToSales, CurrencyFormat); column++;
                Number(sheet.Cell(number, column), row.BalanceReceived, CurrencyFormat); column++;
                Number(sheet.Cell(number, column), row.DepositReceived, CurrencyFormat); column++;
                Number(sheet.Cell(number, column), row.RowTotal, CurrencyFormat);
            }

            if (row.RowKind != "detail")
            {
                sheet.Range(number, 1, number, headers.Length).Style.Font.Bold = true;
            }
        }

        sheet.SheetView.FreezeRows(headerRow);
        if (report.Rows.Count > 0)
        {
            sheet.Range(headerRow, 1, headerRow + report.Rows.Count, headers.Length).SetAutoFilter();
        }

        var widths = new[] { 12, 16, 16, 36, 16, 16, 16, 14 };
        for (var column = 0; column < widths.Length; column++)
        {
            sheet.Column(column + 1).Width = widths[column];
        }
    }

    // The Crystal cross-tab layout: dates as rows, payment methods as
    // columns, each cell stacking Original Tender / Equivalent Amounts /
    // Change Amounts / Net Equivalent Tender (top to bottom). The final
    // column is the Total.
    private static void WriteSummary(XLWorkbook workbook, ReceiptsReportDto report)
    {
        var methods = report.SummaryRows
            .Where(row => row.RowKind == "detail")
            .Select(row => row.DepositMethod)
            .Distinct()
            .OrderBy(method => method, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var columnCount = 1 + methods.Count + 1;

        var sheet = workbook.Worksheets.Add("Tender Summary");

        sheet.Cell(1, 1).Value = "Receipts Report - Tender Summary";
        sheet.Cell(1, 1).Style.Font.Bold = true;
        sheet.Cell(1, 1).Style.Font.FontSize = 14;
        sheet.Cell(2, 1).Value = "Date between "
            + report.DateFrom.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            + " and " + report.DateTo.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        sheet.Cell(3, 1).Value =
            "Original Tender / Equivalent Amounts / (Change Amounts) / Net Equivalent Tender";
        sheet.Range(1, 1, 1, columnCount).Merge();
        sheet.Range(2, 1, 2, columnCount).Merge();
        sheet.Range(3, 1, 3, columnCount).Merge();
        sheet.Range(1, 1, 3, columnCount).Style.Alignment.Horizontal =
            XLAlignmentHorizontalValues.Left;

        const int headerRow = 4;
        sheet.Cell(headerRow, 1).Value = "Date";
        for (var index = 0; index < methods.Count; index++)
        {
            sheet.Cell(headerRow, index + 2).Value = methods[index];
        }
        sheet.Cell(headerRow, columnCount).Value = "Total";
        sheet.Range(headerRow, 1, headerRow, columnCount).Style.Font.Bold = true;
        sheet.Range(headerRow, 1, headerRow, columnCount).Style.Fill.BackgroundColor =
            XLColor.FromHtml(HeaderFill);

        ReceiptsSummaryRowDto? Find(string kind, string date, string method)
            => report.SummaryRows.FirstOrDefault(row =>
                row.RowKind == kind && row.Date == date && row.DepositMethod == method);

        string Stacked(
            decimal original, decimal equivalent, decimal change, decimal net)
            => string.Join("\n",
                original.ToString("0.00", CultureInfo.InvariantCulture),
                equivalent.ToString("0.00", CultureInfo.InvariantCulture),
                change.ToString("0.00", CultureInfo.InvariantCulture),
                net.ToString("0.00", CultureInfo.InvariantCulture));

        string StackedRow(ReceiptsSummaryRowDto? row) => row is null
            ? Stacked(0m, 0m, 0m, 0m)
            : Stacked(row.OriginalTender, row.EquivalentAmounts,
                row.ChangeAmounts, row.NetEquivalentTender);

        void StackedCell(int rowNumber, int column, ReceiptsSummaryRowDto? row)
        {
            var cell = sheet.Cell(rowNumber, column);
            cell.Value = StackedRow(row);
            cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
            cell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Top;
            cell.Style.Alignment.WrapText = true;
        }

        var rowNumber = headerRow;
        foreach (var daily in report.SummaryRows.Where(row => row.RowKind == "daily"))
        {
            rowNumber++;
            sheet.Row(rowNumber).Height = 60;
            sheet.Cell(rowNumber, 1).Value = daily.Date;
            for (var index = 0; index < methods.Count; index++)
            {
                StackedCell(rowNumber, index + 2, Find("detail", daily.Date, methods[index]));
            }
            StackedCell(rowNumber, columnCount, daily);
        }

        var grand = report.SummaryRows.FirstOrDefault(row => row.RowKind == "total");
        if (grand is not null)
        {
            rowNumber++;
            sheet.Row(rowNumber).Height = 60;
            sheet.Cell(rowNumber, 1).Value = "Total";
            for (var index = 0; index < methods.Count; index++)
            {
                var original = report.SummaryRows
                    .Where(row => row.RowKind == "detail" && row.DepositMethod == methods[index])
                    .Sum(row => row.OriginalTender);
                var equivalent = report.SummaryRows
                    .Where(row => row.RowKind == "detail" && row.DepositMethod == methods[index])
                    .Sum(row => row.EquivalentAmounts);
                var net = report.SummaryRows
                    .Where(row => row.RowKind == "detail" && row.DepositMethod == methods[index])
                    .Sum(row => row.NetEquivalentTender);
                var cell = sheet.Cell(rowNumber, index + 2);
                cell.Value = Stacked(original, equivalent, net - equivalent, net);
                cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
                cell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Top;
                cell.Style.Alignment.WrapText = true;
            }
            StackedCell(rowNumber, columnCount, grand);
            sheet.Range(rowNumber, 1, rowNumber, columnCount).Style.Font.Bold = true;
        }

        sheet.SheetView.FreezeRows(headerRow);

        sheet.Column(1).Width = 14;
        for (var columnIndex = 2; columnIndex <= columnCount; columnIndex++)
        {
            sheet.Column(columnIndex).Width = 16;
        }
    }

    private static void Number(IXLCell cell, decimal value, string format)
    {
        cell.Value = value;
        cell.Style.NumberFormat.Format = format;
        cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
    }
}
