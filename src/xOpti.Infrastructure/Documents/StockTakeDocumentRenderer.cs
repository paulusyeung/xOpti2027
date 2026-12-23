using System.Globalization;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using xOpti.Application.Inventory.StockTake;
using xOpti.Application.Reporting;
using xOpti.Application.Sales.Documents;

namespace xOpti.Infrastructure.Documents;

/// <summary>
/// Ports the three legacy Crystal Stock Take reports (ST WorkBook, ST Journal,
/// ST Exceptional Report). Uses fixed-width rows so column positions, stacked
/// quantity/amount lines and totals stay aligned on Letter portrait pages.
/// </summary>
public sealed class StockTakeDocumentRenderer(InfrastructureOptions options)
    : IStockTakeDocumentRenderer
{
    private const string QtyFmt = "0";
    private const string MoneyFmt = "#,##0.00";
    private const float ContentWidth = 576f; // Letter 612 - 2*18 margin

    public RenderedDocument Render(StockTakeRenderDto document)
    {
        _ = new QuestPdfDocumentRenderer(options);
        var kind = StockTakeReportKind.Normalize(document.Report);
        var now = DateTime.Now;
        var created = document.Worksheet.DateOfCreation ?? DateTime.MinValue;
        var subtitle = $"Stock Take Worksheet ID: {document.Worksheet.Id} - "
            + $"{document.Worksheet.Name} (created on "
            + $"{created:dddd - MMMM dd, yyyy})";
        if (kind != StockTakeReportKind.WorkBook)
            subtitle += $"          Status: {document.Worksheet.StatusText}";

        var groups = document.Rows
            .GroupBy(row => (row.Department, row.Class, row.Category))
            .ToList();

        var pdf = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.Letter);
                page.Margin(18);
                page.DefaultTextStyle(style => style.FontSize(7));

                page.Header().Column(header =>
                {
                    // All three Stock Take reports are working documents
                    // without the formal letterhead and logo image.
                    header.Item()
                        .Text($"Rpt:Stock Take {StockTakeReportKind.Title(kind)[11..]}")
                        .FontSize(8);
                    header.Item().AlignCenter()
                        .Text($"{document.Letterhead.ShopName} - {StockTakeReportKind.Title(kind)}")
                        .Bold().FontSize(12);
                    header.Item().AlignCenter().Text(subtitle).FontSize(8);

                    // Column titles repeat at the top of every page, like the
                    // legacy Crystal Journal/Exceptional report.
                    if (kind != StockTakeReportKind.WorkBook)
                    {
                        var headerLens = document.Rows.FirstOrDefault() is { } first
                            && IsLens(first.ClassCode);
                        var headerSpec = BuildColumns(kind, headerLens);
                        header.Item().PaddingTop(6).Column(titles =>
                        {
                            // Quantity labels sit immediately above their amount
                            // counterparts in the last three columns.
                            var quantityHeaders = Headers(kind, headerLens, false).ToArray();
                            for (var i = 0; i < quantityHeaders.Length - 3; i++)
                                quantityHeaders[i] = string.Empty;
                            titles.Item().Row(row => Line(row, headerSpec,
                                quantityHeaders, bold: true, header: true));
                            titles.Item().Row(row => Line(row, headerSpec,
                                Headers(kind, headerLens, true), bold: true, header: true));
                        });
                    }
                });

                page.Content().Column(column =>
                {
                    foreach (var group in groups)
                    {
                        var rows = group.ToList();
                        var lens = IsLens(rows[0].ClassCode);
                        var spec = BuildColumns(kind, lens);

                        column.Item().PaddingTop(10).Text(text =>
                        {
                            text.Span("Department: ").Bold();
                            text.Span(group.Key.Department);
                            text.Span("     Class: ").Bold();
                            text.Span(group.Key.Class);
                            text.Span("     Category: ").Bold();
                            text.Span(group.Key.Category);
                        });

                        column.Item().PaddingTop(4).Column(section =>
                        {
                            if (kind == StockTakeReportKind.WorkBook)
                            {
                                section.Item().Row(row => Line(row, spec,
                                    Headers(kind, lens, false), bold: true, header: true));
                            }
                            foreach (var rowData in rows)
                            {
                                if (kind == StockTakeReportKind.WorkBook)
                                {
                                    // The blank Stock Take Qty column is a fill-in
                                    // box for the physical counter, like the legacy report.
                                    section.Item().Row(row => Line(row, spec,
                                        WorkBookLine(rowData, lens),
                                        borderColumn: prefixLength(lens)));
                                }
                                else
                                {
                                    JournalItem(section, spec, rowData, lens, kind);
                                    section.Item().PaddingTop(2)
                                        .LineHorizontal(0.5f).LineColor(Colors.Grey.Medium);
                                }
                            }
                        });

                        var bookQty = rows.Sum(row => row.ComputerQty);
                        var takeQty = rows.Sum(row => row.PhysicalQty ?? 0);
                        var diffQty = Difference(rows, kind);
                        var avgCost = rows[0].AverageCost;

                        if (kind == StockTakeReportKind.WorkBook)
                        {
                            column.Item().PaddingTop(2).AlignRight()
                                .Text($"{group.Key.Category} - {group.Key.Class}     {rows.Count}");
                        }
                        else
                        {
                            column.Item().PaddingTop(4).Row(row => TotalsRow(row, spec,
                                $"{group.Key.Category} - {group.Key.Class}     Sub Quantity:",
                                Fmt(bookQty, QtyFmt), Fmt(takeQty, QtyFmt), Fmt(diffQty, QtyFmt),
                                bold: true));
                            column.Item().Row(row => TotalsRow(row, spec,
                                "Sub Amount:",
                                Money(bookQty, avgCost), Money(takeQty, avgCost),
                                Money(diffQty, avgCost), bold: true));
                        }
                    }

                    if (kind != StockTakeReportKind.WorkBook)
                    {
                        var grandSpec = BuildColumns(kind,
                            document.Rows.Any(row => IsLens(row.ClassCode)));
                        var bookQty = document.Rows.Sum(row => row.ComputerQty);
                        var takeQty = document.Rows.Sum(row => row.PhysicalQty ?? 0);
                        var diffQty = Difference(document.Rows, kind);
                        var avgCost = document.Rows.FirstOrDefault()?.AverageCost ?? 0m;
                        column.Item().PaddingTop(10).Row(row => TotalsRow(row, grandSpec,
                            "Grand Quantity:", Fmt(bookQty, QtyFmt), Fmt(takeQty, QtyFmt),
                            Fmt(diffQty, QtyFmt), bold: true));
                        column.Item().Row(row => TotalsRow(row, grandSpec,
                            "Grand Amount:", Money(bookQty, avgCost), Money(takeQty, avgCost),
                            Money(diffQty, avgCost), bold: true));
                    }
                    column.Item().PaddingTop(12).AlignCenter().Text(
                        $"{document.Rows.Count.ToString("#,##0", CultureInfo.InvariantCulture)} Record(s) printed.");
                });

                page.Footer().Row(footer =>
                {
                    footer.RelativeItem().AlignCenter().Text(text =>
                    {
                        text.DefaultTextStyle(style => style.FontSize(4));
                        text.Span($"Printed on: {now:MMM dd, yyyy}  {now:hh:mm tt}        Page : ");
                        text.CurrentPageNumber();
                    });
                });
            });
        })
        .WithMetadata(new DocumentMetadata
        {
            Title = $"{StockTakeReportKind.Title(kind)} {document.Worksheet.Id}",
            Author = "xOpti",
            Subject = StockTakeReportKind.Title(kind),
            Creator = "xOpti Inventory",
            Producer = "QuestPDF",
        })
        .GeneratePdf();
        return new RenderedDocument(pdf, "application/pdf",
            $"stock-take-{document.Worksheet.Id}-{kind}.pdf");
    }

    private sealed record ColumnSpec(
        IReadOnlyList<float> Widths, IReadOnlyList<bool> RightAligned);

    private static ColumnSpec BuildColumns(string kind, bool lens)
    {
        var prefixWidths = lens
            ? new[] { 40f, 55f, 105f, 24f, 24f, 24f, 22f, 24f }
            : new[] { 42f, 60f, 110f, 28f, 28f, 45f };
        var right = new List<bool>(new bool[prefixWidths.Length]);
        var widths = new List<float>(prefixWidths);

        if (kind == StockTakeReportKind.WorkBook)
        {
            widths.AddRange(new[] { 50f, 55f, 45f });
            right.AddRange(new[] { true, false, true });
        }
        else
        {
            // Quantity and amount values share the last three columns:
            // Book, Take and Diff (amounts printed on the line underneath).
            widths.AddRange(new[] { 55f, 40f, 42f, 42f, 42f });
            right.AddRange(new[] { false, true, true, true, true });
        }

        // No column follows the last value column: distribute all remaining
        // page width evenly so long values do not wrap.
        var count = widths.Count;
        var extra = Math.Max(0f, ContentWidth - widths.Sum());
        var share = (float)Math.Floor(extra / count);
        var remainder = (int)Math.Round(extra - share * count);
        for (var i = 0; i < count; i++)
            widths[i] += share + (i < remainder ? 1f : 0f);
        return new ColumnSpec(widths, right);
    }

    private static IReadOnlyList<string> Headers(string kind, bool lens, bool amountLine)
    {
        var prefix = lens
            ? new[] { "Brand", "Len Style", "Supplier", "Color", "Sp.", "Cy.", "B.C.", "Diameter" }
            : new[] { "Brand", "Model", "Supplier", "Color", "Size", "Material" };
        if (kind == StockTakeReportKind.WorkBook)
        {
            return prefix.Concat(new[] { "Stock Take Qty", "SKU No.", "Retail Price" }).ToArray();
        }
        if (!amountLine)
        {
            return prefix.Concat(new[]
            {
                "SKU No.", "Av.Cost", "Book Qty", "Take Qty", "Diff. Qty",
            }).ToArray();
        }
        return prefix.Concat(new[]
        {
            "SKU No.", "Av.Cost", "Book Amt", "Take Amt", "Diff. Amt",
        }).ToArray();
    }

    private static IReadOnlyList<string> WorkBookLine(StockTakeReportRowDto row, bool lens) =>
        Prefix(row, lens).Concat(new[]
        {
            string.Empty,
            row.Sku,
            row.RetailPrice.ToString(MoneyFmt, CultureInfo.InvariantCulture),
        }).ToArray();

    /// <summary>
    /// One Journal/Exceptional item. The descriptive columns are printed once
    /// on the left; the quantity line and amount line are stacked on the right,
    /// so a wrapped supplier name never pushes the amounts to a third line.
    /// </summary>
    private static void JournalItem(
        ColumnDescriptor section, ColumnSpec spec, StockTakeReportRowDto row,
        bool lens, string kind)
    {
        var takeQty = row.PhysicalQty ?? 0;
        var diffQty = RowDifference(row, kind);
        var prefix = Prefix(row, lens);
        var prefixWidth = spec.Widths.Take(prefix.Count).Sum();
        var suffixWidth = spec.Widths.Skip(prefix.Count).Sum();
        section.Item().Row(item =>
        {
            item.ConstantItem(prefixWidth).Row(left =>
            {
                for (var i = 0; i < prefix.Count; i++)
                {
                    left.ConstantItem(spec.Widths[i]).PaddingHorizontal(3).PaddingVertical(3)
                        .Text(prefix[i]);
                }
            });
            item.ConstantItem(suffixWidth).Column(right =>
            {
                right.Item().Row(qty => ValueCells(qty, spec, prefix.Count, new[]
                {
                    row.Sku,
                    row.AverageCost.ToString(MoneyFmt, CultureInfo.InvariantCulture),
                    Fmt(row.ComputerQty, QtyFmt),
                    Fmt(takeQty, QtyFmt),
                    Fmt(diffQty, QtyFmt),
                }));
                right.Item().Row(amt => ValueCells(amt, spec, prefix.Count, new[]
                {
                    string.Empty,
                    string.Empty,
                    Money(row.ComputerQty, row.AverageCost),
                    Money(takeQty, row.AverageCost),
                    Money(diffQty, row.AverageCost),
                }));
            });
        });
    }

    private static void ValueCells(
        RowDescriptor row, ColumnSpec spec, int start, IReadOnlyList<string> values)
    {
        for (var i = 0; i < values.Count; i++)
        {
            var column = start + i;
            IContainer cell = row.ConstantItem(spec.Widths[column]);
            cell = cell.PaddingHorizontal(3).PaddingVertical(3);
            if (spec.RightAligned[column]) cell = cell.AlignRight();
            cell.Text(values[i]);
        }
    }

    private static IReadOnlyList<string> Prefix(StockTakeReportRowDto row, bool lens) => lens
        ? new[]
        {
            row.Brand, row.Model, row.Supplier, row.Color,
            Fmt(row.Sphere, "0.00"), Fmt(row.Cylinder, "0.00"),
            Fmt(row.BaseCurve, "0.0"), Fmt(row.Diameter, "0.00"),
        }
        : new[]
        {
            row.Brand, row.Model, row.Supplier, row.Color, row.Size, row.Material,
        };

    private static double RowDifference(StockTakeReportRowDto row, string kind) =>
        kind == StockTakeReportKind.Exceptional
            ? row.DiffQty ?? 0
            : (row.PhysicalQty ?? 0) - row.ComputerQty;

    private static double Difference(IEnumerable<StockTakeReportRowDto> rows, string kind) =>
        kind == StockTakeReportKind.Exceptional
            ? rows.Sum(row => row.DiffQty ?? 0)
            : rows.Sum(row => (row.PhysicalQty ?? 0) - row.ComputerQty);

    private static int prefixLength(bool lens) => lens ? 8 : 6;

    private static void Line(
        RowDescriptor row, ColumnSpec spec, IReadOnlyList<string> values,
        bool bold = false, bool header = false, int? borderColumn = null)
    {
        for (var i = 0; i < spec.Widths.Count; i++)
        {
            IContainer cell = row.ConstantItem(spec.Widths[i]);
            cell = cell.PaddingHorizontal(3).PaddingVertical(header ? 4 : 3);
            if (header && !string.IsNullOrWhiteSpace(values[i]))
                cell = cell.BorderBottom(0.75f).BorderColor(Colors.Black);
            if (borderColumn == i)
                cell = cell.Border(1.2f).BorderColor(Colors.Black).PaddingVertical(5);
            if (spec.RightAligned[i]) cell = cell.AlignRight();
            cell.Text(text => { if (bold) text.Span(values[i]).Bold(); else text.Span(values[i]); });
        }
    }

    private static void TotalsRow(
        RowDescriptor row, ColumnSpec spec, string label,
        string book, string take, string diff, bool bold = false)
    {
        var count = spec.Widths.Count;
        row.RelativeItem().AlignRight().PaddingHorizontal(3).PaddingVertical(3)
            .Text(text => { if (bold) text.Span(label).Bold(); else text.Span(label); });
        foreach (var value in new[] { book, take, diff })
        {
            row.ConstantItem(spec.Widths[count - 3]).AlignRight()
                .PaddingHorizontal(3).PaddingVertical(3)
                .Text(text => { if (bold) text.Span(value).Bold(); else text.Span(value); });
        }
    }

    private static bool IsLens(string classCode) =>
        classCode.Equals("LN", StringComparison.OrdinalIgnoreCase)
        || classCode.Equals("CN", StringComparison.OrdinalIgnoreCase);

    private static string Fmt(double? value, string format) =>
        value.HasValue ? value.Value.ToString(format, CultureInfo.InvariantCulture) : string.Empty;

    private static string Money(double quantity, decimal unitCost) =>
        decimal.Round((decimal)quantity * unitCost, 2)
            .ToString(MoneyFmt, CultureInfo.InvariantCulture);

}
