using System.Globalization;
using ClosedXML.Excel;
using xOpti.Application.Reporting;

namespace xOpti.Infrastructure.Documents;

/// <summary>
/// ClosedXML-backed Inventory Ledger export. Each SKU gets its own worksheet
/// with the SKU header block followed by its transaction history.
/// </summary>
public sealed class ClosedXmlInventoryLedgerExportWriter : IInventoryLedgerExcelExportWriter
{
    private const string CurrencyFormat = "\"$\"#,##0.00;(\"$\"#,##0.00)";
    private const string IntegerFormat = "#,##0;(#,##0)";
    private const string DateFormat = "yyyy-MM-dd";
    private const string HeaderFill = "#E8EEF7";

    public byte[] Write(
        string title,
        string selection,
        IReadOnlyList<(InventoryLedgerRowDto Parent, IReadOnlyList<InventoryLedgerLineDto> Lines)> rows)
    {
        using var workbook = new XLWorkbook();
        if (rows.Count == 0) workbook.Worksheets.Add("Sheet1");

        foreach (var (parent, lines) in rows)
        {
            var sheet = workbook.Worksheets.Add(SheetName(parent.Sku));
            WriteHeader(sheet, title, selection, parent);
            WriteLines(sheet, lines);
            sheet.SheetView.FreezeRows(12);
            sheet.Columns().AdjustToContents();
        }

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    private static void WriteHeader(
        IXLWorksheet sheet, string title, string selection, InventoryLedgerRowDto parent)
    {
        Text(sheet, 1, 1, title, bold: true, size: 14);
        Text(sheet, 2, 1, selection);
        sheet.Range(1, 1, 1, 10).Merge();
        sheet.Range(2, 1, 2, 10).Merge();
        sheet.Range(1, 1, 2, 10).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;

        Text(sheet, 3, 1, "SKU No.", bold: true);
        Text(sheet, 3, 2, parent.Sku, bold: true);

        Text(sheet, 4, 1, "Department", bold: true);
        Text(sheet, 4, 2, parent.DepartmentName ?? "*");
        Text(sheet, 4, 3, "Class", bold: true);
        Text(sheet, 4, 4, parent.ClassName ?? "*");
        Text(sheet, 4, 5, "Category", bold: true);
        Text(sheet, 4, 6, parent.CategoryName ?? "*");

        Text(sheet, 5, 1, "Supplier", bold: true);
        Text(sheet, 5, 2, parent.SupplierName ?? "*");
        Text(sheet, 5, 3, "Brand", bold: true);
        Text(sheet, 5, 4, parent.BrandDescription ?? "*");
        Text(sheet, 5, 5, "Model", bold: true);
        Text(sheet, 5, 6, parent.Model ?? "-");

        Text(sheet, 6, 1, "Colour", bold: true);
        Text(sheet, 6, 2, parent.Color ?? "-");
        Text(sheet, 6, 3, "Size", bold: true);
        Text(sheet, 6, 4, parent.Size ?? "-");
        Text(sheet, 6, 5, "Material", bold: true);
        Text(sheet, 6, 6, parent.MaterialDescription ?? "-");

        Text(sheet, 7, 1, "Description", bold: true);
        Text(sheet, 7, 2, parent.Description ?? "-");

        Integer(sheet, 8, 1, "C/D Quantity", parent.QtyOnHand);
        Money(sheet, 8, 3, "Average Cost", parent.AverageCost);
        Money(sheet, 8, 5, "C/D Amounts", parent.CurrentValue);

        Integer(sheet, 9, 1, "Re-order Level", parent.ReorderLevel);
        Integer(sheet, 9, 3, "Re-order Qty", parent.ReorderQty);
        Integer(sheet, 9, 5, "Sale-order Qty", parent.SaleOrderQty);
        Integer(sheet, 9, 7, "Hold Qty", parent.HoldQty);

        Date(sheet, 10, 1, "Last Sales Date", parent.LastIssued);
        Date(sheet, 10, 3, "Last Received Date", parent.LastReceived);
    }

    private static void WriteLines(IXLWorksheet sheet, IReadOnlyList<InventoryLedgerLineDto> lines)
    {
        const int headerRow = 12;
        var headers = new[]
        {
            "Date", "Type", "TransNumber", "Reference", "Qty", "Net Cost", "Amount",
            "On Hand Qty", "On Hand Avg Cost", "On Hand Amount",
        };
        for (var column = 0; column < headers.Length; column++)
        {
            var cell = sheet.Cell(headerRow, column + 1);
            cell.Value = headers[column];
            cell.Style.Font.Bold = true;
            cell.Style.Fill.BackgroundColor = XLColor.FromHtml(HeaderFill);
        }

        for (var index = 0; index < lines.Count; index++)
        {
            var line = lines[index];
            var row = headerRow + 1 + index;
            Date(sheet, row, 1, line.Date);
            Text(sheet, row, 2, line.Type);
            Text(sheet, row, 3, line.TxNumber);
            Text(sheet, row, 4, line.Reference);
            Integer(sheet, row, 5, line.Quantity);
            Money(sheet, row, 6, line.NetCost);
            Money(sheet, row, 7, line.Amount);
            Integer(sheet, row, 8, line.OnHandQuantity);
            Money(sheet, row, 9, line.OnHandAverageCost);
            Money(sheet, row, 10, line.OnHandAmount);
        }

        if (lines.Count > 0)
        {
            sheet.Range(headerRow, 1, headerRow + lines.Count, headers.Length).SetAutoFilter();
        }
    }

    private static void Text(IXLWorksheet sheet, int row, int column, string? value,
        bool bold = false, int size = 10)
    {
        var cell = sheet.Cell(row, column);
        cell.Value = value ?? string.Empty;
        if (bold) cell.Style.Font.Bold = true;
        if (size != 10) cell.Style.Font.FontSize = size;
    }

    private static void Integer(IXLWorksheet sheet, int row, int column, string label, int value)
    {
        Text(sheet, row, column, label, bold: true);
        var cell = sheet.Cell(row, column + 1);
        cell.Value = value;
        cell.Style.NumberFormat.Format = IntegerFormat;
        cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
    }

    private static void Integer(IXLWorksheet sheet, int row, int column, int value)
    {
        var cell = sheet.Cell(row, column);
        cell.Value = value;
        cell.Style.NumberFormat.Format = IntegerFormat;
        cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
    }

    private static void Money(IXLWorksheet sheet, int row, int column, string label, decimal value)
    {
        Text(sheet, row, column, label, bold: true);
        MoneyCell(sheet.Cell(row, column + 1), value);
    }

    private static void Money(IXLWorksheet sheet, int row, int column, decimal value) =>
        MoneyCell(sheet.Cell(row, column), value);

    private static void MoneyCell(IXLCell cell, decimal value)
    {
        if (value == 0m) return;
        cell.Value = value;
        cell.Style.NumberFormat.Format = CurrencyFormat;
        cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
    }

    private static void Date(IXLWorksheet sheet, int row, int column, string label, string? value)
    {
        Text(sheet, row, column, label, bold: true);
        Text(sheet, row, column + 1, value);
    }

    private static void Date(IXLWorksheet sheet, int row, int column, string? value) =>
        Text(sheet, row, column, value);

    private static string SheetName(string sku)
    {
        var invalid = new[] { ':', '\\', '/', '?', '*', '[', ']' };
        var cleaned = new string(sku.Where(character => !invalid.Contains(character)).ToArray());
        if (string.IsNullOrWhiteSpace(cleaned)) cleaned = "SKU";
        return cleaned.Length > 31 ? cleaned[..31] : cleaned;
    }
}
