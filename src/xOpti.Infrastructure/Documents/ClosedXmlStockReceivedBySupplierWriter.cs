using System.Globalization;
using ClosedXML.Excel;
using xOpti.Application.Reporting;

namespace xOpti.Infrastructure.Documents;

/// <summary>ClosedXML export of the Stock Received (By Supplier) Detail and Summary reports.</summary>
public sealed class ClosedXmlStockReceivedBySupplierWriter : IStockReceivedBySupplierExportWriter
{
    private const string CurrencyFormat = "\"$\"#,##0.00;(\"$\"#,##0.00)";
    private const string QuantityFormat = "#,##0;(#,##0)";
    private const string HeaderFill = "#E8EEF7";

    public byte[] Write(StockReceivedBySupplierDto report)
    {
        using var workbook = new XLWorkbook();
        WriteDetail(workbook.Worksheets.Add("Detail"), report);
        WriteSummary(workbook.Worksheets.Add("Summary"), report);

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    private static void WriteDetail(IXLWorksheet sheet, StockReceivedBySupplierDto report)
    {
        Title(sheet, "Stock Received (By Supplier)", Subtitle(report), 14);

        const int headerRow = 4;
        var headers = new[]
        {
            "Date", "Received Number", "Staff Code", "Invoice Number", "Purchase Number",
            "Supplier", "Particular (Description)", "Quantity", "Unit LSP", "Unit Cost",
            "Net Purchase", "All Tax", "Freight", "Gross Purchase",
        };
        Header(sheet, headerRow, headers);

        for (var index = 0; index < report.DetailRows.Count; index++)
        {
            var row = report.DetailRows[index];
            var number = headerRow + 1 + index;
            sheet.Cell(number, 1).Value = row.Date;
            sheet.Cell(number, 2).Value = row.ReceivedNumber;
            sheet.Cell(number, 3).Value = row.StaffCode;
            sheet.Cell(number, 4).Value = row.InvoiceNumber;
            sheet.Cell(number, 5).Value = row.PurchaseNumber;
            sheet.Cell(number, 6).Value = row.SupplierName;
            sheet.Cell(number, 7).Value = row.Particular;

            if (row.RowKind == "detail")
            {
                Number(sheet.Cell(number, 8), row.Quantity, QuantityFormat);
                Number(sheet.Cell(number, 9), row.UnitLsp, CurrencyFormat);
                Number(sheet.Cell(number, 10), row.UnitCost, CurrencyFormat);
                Number(sheet.Cell(number, 11), row.NetPurchase, CurrencyFormat);
            }
            else if (row.RowKind != "supplier")
            {
                if (row.RowKind != "header")
                {
                    Number(sheet.Cell(number, 8), row.Quantity, QuantityFormat);
                }
                Number(sheet.Cell(number, 11), row.NetPurchase, CurrencyFormat);
                Number(sheet.Cell(number, 12), row.AllTax, CurrencyFormat);
                Number(sheet.Cell(number, 13), row.Freight, CurrencyFormat);
                Number(sheet.Cell(number, 14), row.GrossPurchase, CurrencyFormat);
            }

            if (row.RowKind != "detail")
            {
                sheet.Range(number, 1, number, headers.Length).Style.Font.Bold = true;
            }
        }

        Finish(sheet, headerRow, report.DetailRows.Count, headers.Length);
        var widths = new[] { 12, 16, 11, 16, 14, 28, 42, 10, 12, 12, 14, 12, 12, 14 };
        for (var column = 0; column < widths.Length; column++)
        {
            sheet.Column(column + 1).Width = widths[column];
        }
    }

    private static void WriteSummary(IXLWorksheet sheet, StockReceivedBySupplierDto report)
    {
        Title(sheet, "Stock Received (By Supplier) Summary", Subtitle(report), 6);

        const int headerRow = 4;
        var headers = new[]
        {
            "Supplier Name", "Quantity", "Net Purchase", "All Tax", "Freight", "Gross Purchase",
        };
        Header(sheet, headerRow, headers);

        for (var index = 0; index < report.SummaryRows.Count; index++)
        {
            var row = report.SummaryRows[index];
            var number = headerRow + 1 + index;
            sheet.Cell(number, 1).Value = row.SupplierName;
            Number(sheet.Cell(number, 2), row.Quantity, QuantityFormat);
            Number(sheet.Cell(number, 3), row.NetPurchase, CurrencyFormat);
            Number(sheet.Cell(number, 4), row.AllTax, CurrencyFormat);
            Number(sheet.Cell(number, 5), row.Freight, CurrencyFormat);
            Number(sheet.Cell(number, 6), row.GrossPurchase, CurrencyFormat);
        }

        var totalRow = headerRow + 1 + report.SummaryRows.Count;
        sheet.Cell(totalRow, 1).Value = "Grand Total";
        Number(sheet.Cell(totalRow, 2), report.TotalQuantity, QuantityFormat);
        Number(sheet.Cell(totalRow, 3), report.TotalNetPurchase, CurrencyFormat);
        Number(sheet.Cell(totalRow, 4), report.TotalAllTax, CurrencyFormat);
        Number(sheet.Cell(totalRow, 5), report.TotalFreight, CurrencyFormat);
        Number(sheet.Cell(totalRow, 6), report.TotalGrossPurchase, CurrencyFormat);
        sheet.Range(totalRow, 1, totalRow, headers.Length).Style.Font.Bold = true;

        Finish(sheet, headerRow, report.SummaryRows.Count + 1, headers.Length);
        var widths = new[] { 34, 12, 14, 12, 12, 14 };
        for (var column = 0; column < widths.Length; column++)
        {
            sheet.Column(column + 1).Width = widths[column];
        }
    }

    private static string Subtitle(StockReceivedBySupplierDto report)
    {
        var subtitle = "Date between "
            + report.DateFrom.ToString("MMMM dd, yyyy", CultureInfo.InvariantCulture)
            + " and " + report.DateTo.ToString("MMMM dd, yyyy", CultureInfo.InvariantCulture);
        return report.SupplierName is null
            ? subtitle
            : subtitle + " - Supplier: " + report.SupplierName;
    }

    private static void Title(IXLWorksheet sheet, string title, string subtitle, int columns)
    {
        sheet.Cell(1, 1).Value = title;
        sheet.Cell(1, 1).Style.Font.Bold = true;
        sheet.Cell(1, 1).Style.Font.FontSize = 14;
        sheet.Cell(2, 1).Value = subtitle;
        sheet.Range(1, 1, 1, columns).Merge();
        sheet.Range(2, 1, 2, columns).Merge();
        sheet.Range(1, 1, 2, columns).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;
    }

    private static void Header(IXLWorksheet sheet, int headerRow, string[] headers)
    {
        for (var column = 0; column < headers.Length; column++)
        {
            sheet.Cell(headerRow, column + 1).Value = headers[column];
        }
        sheet.Range(headerRow, 1, headerRow, headers.Length).Style.Font.Bold = true;
        sheet.Range(headerRow, 1, headerRow, headers.Length).Style.Fill.BackgroundColor =
            XLColor.FromHtml(HeaderFill);
    }

    private static void Finish(IXLWorksheet sheet, int headerRow, int rowCount, int columns)
    {
        sheet.SheetView.FreezeRows(headerRow);
        if (rowCount > 0)
        {
            sheet.Range(headerRow, 1, headerRow + rowCount, columns).SetAutoFilter();
        }
    }

    private static void Number(IXLCell cell, decimal value, string format)
    {
        cell.Value = value;
        cell.Style.NumberFormat.Format = format;
        cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
    }
}
