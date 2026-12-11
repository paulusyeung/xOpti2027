using ClosedXML.Excel;
using xOpti.Application.Reporting;

namespace xOpti.Infrastructure.Documents;

/// <summary>ClosedXML export of the shared inventory cross-tab layout.</summary>
public sealed class ClosedXmlInventoryOnHandSummaryExportWriter
    : IInventoryOnHandSummaryExportWriter, IInventorySpecialOnHandExportWriter,
      IInventorySpecialPurchaseExportWriter
{
    private const string CurrencyFormat = "\"$\"#,##0.00;(\"$\"#,##0.00)";
    private const string QuantityFormat = "#,##0;(#,##0)";
    private const string HeaderFill = "#E8EEF7";

    public byte[] Write(InventoryOnHandSummaryDto report) =>
        Write(report, "Inventory On Hand Summary", "Department / Class");

    byte[] IInventorySpecialOnHandExportWriter.Write(InventoryOnHandSummaryDto report) =>
        Write(report, "Inventory Special On Hand Analysis", "Total / Brand");

    byte[] IInventorySpecialPurchaseExportWriter.Write(InventoryOnHandSummaryDto report) =>
        Write(report, "Inventory Special Purchase Analysis", "Total / Brand");

    private byte[] Write(InventoryOnHandSummaryDto report, string title, string rowLabel)
    {
        using var workbook = new XLWorkbook();
        foreach (var tab in report.Tabs)
        {
            var sheet = workbook.Worksheets.Add(SafeSheetName(tab.Title));
            WriteTab(sheet, title, rowLabel, tab, report.IncludeLsp);
        }

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    private static void WriteTab(
        IXLWorksheet sheet, string title, string rowLabel,
        InventoryOnHandSummaryTabDto tab, bool includeLsp)
    {
        var lastColumn = tab.Columns.Count + 3; // row label, measure, columns, Total
        sheet.Cell(1, 1).Value = title;
        sheet.Cell(1, 1).Style.Font.Bold = true;
        sheet.Cell(1, 1).Style.Font.FontSize = 14;
        sheet.Cell(2, 1).Value = tab.Title + "   "
            + "*** = Quantity   $ = Dollars Cost"
            + (includeLsp ? "   $ = Dollars LSP" : string.Empty);
        sheet.Range(1, 1, 1, lastColumn).Merge();
        sheet.Range(2, 1, 2, lastColumn).Merge();
        sheet.Range(1, 1, 2, lastColumn).Style.Alignment.Horizontal =
            XLAlignmentHorizontalValues.Left;

        const int headerRow = 4;
        sheet.Cell(headerRow, 1).Value = rowLabel;
        sheet.Cell(headerRow, 2).Value = "Measure";
        for (var index = 0; index < tab.Columns.Count; index++)
        {
            sheet.Cell(headerRow, index + 3).Value = tab.Columns[index].Name;
        }
        sheet.Cell(headerRow, lastColumn).Value = "Total";
        sheet.Range(headerRow, 1, headerRow, lastColumn).Style.Font.Bold = true;
        sheet.Range(headerRow, 1, headerRow, lastColumn).Style.Fill.BackgroundColor =
            XLColor.FromHtml(HeaderFill);

        for (var index = 0; index < tab.Rows.Count; index++)
        {
            var row = tab.Rows[index];
            var number = headerRow + 1 + index;
            sheet.Cell(number, 1).Value = row.RowName;
            sheet.Cell(number, 2).Value = row.Measure;
            if (row.RowCode == "TOTAL")
            {
                sheet.Range(number, 1, number, lastColumn).Style.Font.Bold = true;
            }

            var format = row.Measure == InventoryOnHandMeasures.Quantity
                ? QuantityFormat
                : CurrencyFormat;
            for (var column = 0; column < tab.Columns.Count; column++)
            {
                Number(sheet.Cell(number, column + 3),
                    row.Values.TryGetValue(tab.Columns[column].Code, out var value) ? value : 0m,
                    format);
            }
            Number(sheet.Cell(number, lastColumn), row.Total, format);
        }

        sheet.SheetView.FreezeRows(headerRow);
        if (tab.Rows.Count > 0)
        {
            sheet.Range(headerRow, 1, headerRow + tab.Rows.Count, lastColumn).SetAutoFilter();
        }

        var widths = new List<int> { 20, 18 };
        widths.AddRange(tab.Columns.Select(_ => 16));
        widths.Add(16);
        for (var column = 0; column < widths.Count; column++)
        {
            sheet.Column(column + 1).Width = widths[column];
        }
    }

    private static void Number(IXLCell cell, decimal value, string format)
    {
        cell.Value = value;
        cell.Style.NumberFormat.Format = format;
        cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
    }

    private static string SafeSheetName(string title)
    {
        var invalid = new[] { ':', '\\', '/', '?', '*', '[', ']' };
        var cleaned = new string(title.Where(character => !invalid.Contains(character)).ToArray());
        if (string.IsNullOrWhiteSpace(cleaned)) cleaned = "Sheet";
        return cleaned.Length > 31 ? cleaned[..31] : cleaned;
    }
}
