using ClosedXML.Excel;
using xOpti.Application.Reference;

namespace xOpti.Infrastructure.Documents;

/// <summary>ClosedXML-backed spreadsheet writer for reference listings.</summary>
public sealed class ClosedXmlReferenceExportWriter : IReferenceExportWriter
{
    private const int MaxSheetNameLength = 31;

    public byte[] Write(
        string sheetName,
        IReadOnlyList<ReferenceExportColumn> columns,
        IReadOnlyList<ReferenceItemDto> rows)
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
                sheet.Cell(row + 2, column + 1).Value = value?.ToString() ?? string.Empty;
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
