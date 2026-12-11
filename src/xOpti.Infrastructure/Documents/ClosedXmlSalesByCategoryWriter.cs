using ClosedXML.Excel;
using xOpti.Application.Reporting;

namespace xOpti.Infrastructure.Documents;

/// <summary>ClosedXML export of the Sales by Category monthly breakdown.</summary>
public sealed class ClosedXmlSalesByCategoryWriter : ISalesByCategoryExportWriter
{
    private const string CurrencyFormat = "\"$\"#,##0.00;(\"$\"#,##0.00)";
    private const string QuantityFormat = "#,##0;(#,##0)";
    private const string PercentFormat = "0.00";
    private const string HeaderFill = "#E8EEF7";

    public byte[] Write(SalesByCategoryDto report)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("Sales by Category");

        sheet.Cell(1, 1).Value = "Sales by Category";
        sheet.Cell(1, 1).Style.Font.Bold = true;
        sheet.Cell(1, 1).Style.Font.FontSize = 14;
        sheet.Range(1, 1, 1, 6).Merge();

        const int headerRow = 3;
        var headers = new[]
        {
            "Goods and Services", "Sold Quantity", "Sales", "Cost", "Margin", "% in Gross Margin",
        };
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
            sheet.Cell(number, 1).Value = row.GoodsAndServices;
            if (row.RowKind == "monthHeader")
            {
                sheet.Range(number, 1, number, headers.Length).Style.Font.Bold = true;
                continue;
            }

            Number(sheet.Cell(number, 2), row.Quantity, QuantityFormat);
            Number(sheet.Cell(number, 3), row.Sales, CurrencyFormat);
            Number(sheet.Cell(number, 4), row.Cost, CurrencyFormat);
            Number(sheet.Cell(number, 5), row.Margin, CurrencyFormat);
            Number(sheet.Cell(number, 6), row.GrossMarginPercent, PercentFormat);
            if (row.RowKind != "detail")
            {
                sheet.Range(number, 1, number, headers.Length).Style.Font.Bold = true;
            }
        }

        sheet.SheetView.FreezeRows(headerRow);
        if (report.Rows.Count > 0)
        {
            sheet.Range(headerRow, 1, headerRow + report.Rows.Count, headers.Length)
                .SetAutoFilter();
        }

        var widths = new[] { 42, 16, 18, 18, 18, 20 };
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
