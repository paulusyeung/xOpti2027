using System.Globalization;
using ClosedXML.Excel;
using xOpti.Application.Reporting;

namespace xOpti.Infrastructure.Documents;

/// <summary>ClosedXML-backed spreadsheet writer for the Insufficient Stock Listing.</summary>
public sealed class ClosedXmlInsufficientStockReportExportWriter
    : IInsufficientStockReportExportWriter
{
    public byte[] Write(
        IReadOnlyList<InsufficientStockExportColumn> columns,
        IReadOnlyList<InsufficientStockRowDto> rows)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("Insufficient Stock");

        for (var column = 0; column < columns.Count; column++)
        {
            var header = sheet.Cell(1, column + 1);
            header.Value = columns[column].Header;
            header.Style.Font.Bold = true;
            header.Style.Fill.BackgroundColor = XLColor.FromHtml("#E8EEF7");
        }

        for (var row = 0; row < rows.Count; row++)
        {
            for (var column = 0; column < columns.Count; column++)
            {
                SetCell(sheet.Cell(row + 2, column + 1),
                    columns[column].Value(rows[row]), columns[column].Format);
            }
        }

        sheet.SheetView.FreezeRows(1);
        if (rows.Count > 0)
        {
            sheet.Range(1, 1, rows.Count + 1, columns.Count).SetAutoFilter();
        }

        sheet.Columns().AdjustToContents();

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    private static void SetCell(
        IXLCell cell, object? value, InsufficientStockExportFormat format)
    {
        switch (format)
        {
            case InsufficientStockExportFormat.Number when value is int integer:
                cell.Value = integer;
                cell.Style.NumberFormat.Format = "#,##0;(#,##0)";
                cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
                break;
            case InsufficientStockExportFormat.Number when value is double number:
                cell.Value = number;
                cell.Style.NumberFormat.Format = "0.##";
                cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
                break;
            default:
                cell.Value = Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;
                break;
        }
    }
}
