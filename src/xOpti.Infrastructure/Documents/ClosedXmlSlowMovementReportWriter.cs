using System.Globalization;
using ClosedXML.Excel;
using xOpti.Application.Reporting;

namespace xOpti.Infrastructure.Documents;

/// <summary>ClosedXML export of the Slow Movement Inventory Listing.</summary>
public sealed class ClosedXmlSlowMovementReportWriter : ISlowMovementExportWriter
{
    private const string CurrencyFormat = "\"$\"#,##0.00;(\"$\"#,##0.00)";
    private const string IntegerFormat = "#,##0;(#,##0)";
    private const string MeasureFormat = "0.##";
    private const string HeaderFill = "#E8EEF7";

    public byte[] Write(SlowMovementPageDto report)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("Slow Movement Listing");

        sheet.Cell(1, 1).Value = "Slow Movement Inventory Listing";
        sheet.Cell(1, 1).Style.Font.Bold = true;
        sheet.Cell(1, 1).Style.Font.FontSize = 14;
        sheet.Cell(2, 1).Value = Selection(report);
        sheet.Range(1, 1, 1, 18).Merge();
        sheet.Range(2, 1, 2, 18).Merge();
        sheet.Range(1, 1, 2, 18).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;

        const int headerRow = 4;
        var headers = new[]
        {
            "SKU No.", "LSaleDate", "Department", "Class", "Category", "Brand",
            "Model", "Supplier", "Color", "Size", "Material", "Diameter",
            "Sp.", "Cy.", "B.C.", "Quantity", "Unit Cost", "Total Cost",
        };
        for (var column = 0; column < headers.Length; column++)
        {
            var cell = sheet.Cell(headerRow, column + 1);
            cell.Value = headers[column];
            cell.Style.Font.Bold = true;
            cell.Style.Fill.BackgroundColor = XLColor.FromHtml(HeaderFill);
        }

        for (var index = 0; index < report.Items.Count; index++)
        {
            var row = report.Items[index];
            var number = headerRow + 1 + index;
            Text(sheet, number, 1, row.Sku);
            Text(sheet, number, 2, row.LastIssued);
            Text(sheet, number, 3, row.DepartmentName);
            Text(sheet, number, 4, row.ClassName);
            Text(sheet, number, 5, row.CategoryName);
            Text(sheet, number, 6, row.BrandCode);
            Text(sheet, number, 7, row.Model);
            Text(sheet, number, 8, row.SupplierName);
            Text(sheet, number, 9, row.Color);
            Text(sheet, number, 10, row.Size);
            Text(sheet, number, 11, row.MaterialDescription);
            Measure(sheet, number, 12, row.Diameter);
            Measure(sheet, number, 13, row.Sphere);
            Measure(sheet, number, 14, row.Cylinder);
            Measure(sheet, number, 15, row.BaseCurve);
            Number(sheet, number, 16, row.QtyOnHand, IntegerFormat);
            Number(sheet, number, 17, row.UnitCost, CurrencyFormat);
            Number(sheet, number, 18, row.TotalCost, CurrencyFormat);
        }

        sheet.SheetView.FreezeRows(headerRow);
        if (report.Items.Count > 0)
        {
            sheet.Range(headerRow, 1, headerRow + report.Items.Count, headers.Length)
                .SetAutoFilter();
        }

        var widths = new[] { 14, 12, 16, 14, 14, 10, 24, 26, 10, 8, 20, 10, 9, 9, 9, 12, 13, 13 };
        for (var column = 0; column < widths.Length; column++)
        {
            sheet.Column(column + 1).Width = widths[column];
        }

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    private static string Selection(SlowMovementPageDto report)
    {
        var cutoff = DateOnly.ParseExact(report.CutoffDate, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        var today = DateOnly.ParseExact(report.CurrentDate, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        return "No Sales on or after "
            + cutoff.ToString("MMMM dd, yyyy", CultureInfo.InvariantCulture)
            + " (" + report.Days.ToString(CultureInfo.InvariantCulture)
            + " days ago " + today.ToString("MMMM dd, yyyy", CultureInfo.InvariantCulture) + ")";
    }

    private static void Text(IXLWorksheet sheet, int row, int column, string? value) =>
        sheet.Cell(row, column).Value = value ?? string.Empty;

    private static void Number(IXLWorksheet sheet, int row, int column, decimal value, string format)
    {
        var cell = sheet.Cell(row, column);
        cell.Value = value;
        cell.Style.NumberFormat.Format = format;
        cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
    }

    private static void Measure(IXLWorksheet sheet, int row, int column, double? value)
    {
        if (value is null) return;
        var cell = sheet.Cell(row, column);
        cell.Value = value.Value;
        cell.Style.NumberFormat.Format = MeasureFormat;
        cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
    }
}
