using ClosedXML.Excel;
using xOpti.Application.Reporting;

namespace xOpti.Infrastructure.Documents;

/// <summary>ClosedXML export of the Cost and Margin of Goods Sold report.</summary>
public sealed class ClosedXmlCostMarginGoodsSoldWriter : ICostMarginExportWriter
{
    private const string CurrencyFormat = "\"$\"#,##0.00;(\"$\"#,##0.00)";
    private const string IntegerFormat = "#,##0;(#,##0)";
    private const string MeasureFormat = "0.##";
    private const string PercentFormat = "0.00";
    private const string HeaderFill = "#E8EEF7";

    public byte[] Write(string title, string selection, CostMarginPageDto report)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("Cost and Margin Goods Sold");

        sheet.Cell(1, 1).Value = title;
        sheet.Cell(1, 1).Style.Font.Bold = true;
        sheet.Cell(1, 1).Style.Font.FontSize = 14;
        sheet.Cell(2, 1).Value = selection;
        sheet.Range(1, 1, 1, 19).Merge();
        sheet.Range(2, 1, 2, 19).Merge();
        sheet.Range(1, 1, 2, 19).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;

        const int headerRow = 4;
        var headers = new[]
        {
            "SKU No.", "Department", "Class", "Category", "Brand", "Model", "Supplier",
            "Color", "Size", "Material", "Diameter", "Sp.", "Cy.", "B.C.",
            "Quantity", "Sales Amounts", "Total Cost", "Gross Margin", "% in Total Sales",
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
            Text(sheet, number, 2, row.DepartmentName);
            Text(sheet, number, 3, row.ClassName);
            Text(sheet, number, 4, row.CategoryName);
            Text(sheet, number, 5, row.BrandCode);
            Text(sheet, number, 6, row.Model);
            Text(sheet, number, 7, row.SupplierName);
            Text(sheet, number, 8, row.Color);
            Text(sheet, number, 9, row.Size);
            Text(sheet, number, 10, row.MaterialDescription);
            Measure(sheet, number, 11, row.Diameter);
            Measure(sheet, number, 12, row.Sphere);
            Measure(sheet, number, 13, row.Cylinder);
            Measure(sheet, number, 14, row.BaseCurve);
            Number(sheet, number, 15, row.Quantity, IntegerFormat);
            Number(sheet, number, 16, row.SalesAmount, CurrencyFormat);
            Number(sheet, number, 17, row.TotalCost, CurrencyFormat);
            Number(sheet, number, 18, row.GrossMargin, CurrencyFormat);
            Number(sheet, number, 19, row.PercentInTotalSales, PercentFormat);
        }

        var totalRow = headerRow + 1 + report.Items.Count;
        sheet.Cell(totalRow, 1).Value = "Grand Total";
        Number(sheet, totalRow, 15, report.TotalQuantity, IntegerFormat);
        Number(sheet, totalRow, 16, report.TotalSalesAmount, CurrencyFormat);
        Number(sheet, totalRow, 17, report.TotalCost, CurrencyFormat);
        Number(sheet, totalRow, 18, report.TotalGrossMargin, CurrencyFormat);
        Number(sheet, totalRow, 19, report.TotalGrossMargin == 0m ? 0m : 100m, PercentFormat);
        sheet.Range(totalRow, 1, totalRow, headers.Length).Style.Font.Bold = true;

        sheet.SheetView.FreezeRows(headerRow);
        if (report.Items.Count > 0)
        {
            sheet.Range(headerRow, 1, headerRow + report.Items.Count + 1, headers.Length)
                .SetAutoFilter();
        }

        var widths = new[] { 14, 16, 14, 14, 10, 24, 26, 10, 8, 20, 10, 9, 9, 9, 12, 15, 13, 13, 16 };
        for (var column = 0; column < widths.Length; column++)
        {
            sheet.Column(column + 1).Width = widths[column];
        }

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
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
