using System.Globalization;
using ClosedXML.Excel;
using xOpti.Application.Reporting;

namespace xOpti.Infrastructure.Documents;

/// <summary>ClosedXML-backed spreadsheet writer for Report &gt; Customer listings.</summary>
public sealed class ClosedXmlCustomerReportExportWriter : ICustomerReportExportWriter
{
    private const int MaxSheetNameLength = 31;
    private const string CurrencyFormat = "\"$\"#,##0.00";

    public byte[] Write(
        string sheetName,
        IReadOnlyList<CustomerReportExportColumn> columns,
        IReadOnlyList<CustomerReportRowDto> rows)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add(SafeSheetName(sheetName));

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
                var value = columns[column].Value(rows[row]);
                SetCell(sheet.Cell(row + 2, column + 1), value, columns[column].Format);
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
        IXLCell cell, object? value, CustomerReportExportFormat format)
    {
        switch (format)
        {
            case CustomerReportExportFormat.Currency:
                if (ToDecimal(value) is { } amount && amount != 0m)
                {
                    cell.Value = amount;
                    cell.Style.NumberFormat.Format = CurrencyFormat;
                    cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
                }

                break;
            case CustomerReportExportFormat.Percent:
                if (ToDecimal(value) is { } percent)
                {
                    cell.Value = percent;
                    cell.Style.NumberFormat.Format = "0.00";
                    cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
                }

                break;
            case CustomerReportExportFormat.Number:
                if (value is int integer)
                {
                    cell.Value = integer;
                }
                else if (ToDecimal(value) is { } number)
                {
                    cell.Value = number;
                }
                else
                {
                    cell.Value = Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;
                }

                break;
            default:
                cell.Value = Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;
                break;
        }
    }

    private static decimal? ToDecimal(object? value) => value switch
    {
        decimal amount => amount,
        double amount => (decimal)amount,
        float amount => (decimal)amount,
        int amount => amount,
        long amount => amount,
        _ => null,
    };

    private static string SafeSheetName(string value)
    {
        var invalid = new[] { ':', '\\', '/', '?', '*', '[', ']' };
        var cleaned = new string(value.Where(character => !invalid.Contains(character)).ToArray());
        if (string.IsNullOrWhiteSpace(cleaned))
        {
            return "Sheet1";
        }

        return cleaned.Length > MaxSheetNameLength
            ? cleaned[..MaxSheetNameLength]
            : cleaned;
    }
}
