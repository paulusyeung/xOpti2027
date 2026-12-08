using System.Globalization;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using xOpti.Application.Reporting;

namespace xOpti.Infrastructure.Documents;

/// <summary>
/// QuestPDF-backed PDF export of the Inventory Ledger. Each SKU is rendered as
/// a parent block with its transaction/on-hand lines underneath, mirroring the
/// legacy Crystal parent-child layout.
/// </summary>
public sealed class QuestPdfInventoryLedgerExportWriter : IInventoryLedgerExportWriter
{
    private const string FontFamily = "Liberation Sans";
    private const string HeaderBackground = "#E8EEF7";

    static QuestPdfInventoryLedgerExportWriter()
    {
        QuestPDF.Settings.License = LicenseType.Community;
        RegisterFont("xOpti.Infrastructure.Documents.Assets.LiberationSans-Regular.ttf");
        RegisterFont("xOpti.Infrastructure.Documents.Assets.LiberationSans-Bold.ttf");
    }

    private static void RegisterFont(string resourceName)
    {
        using var stream = typeof(QuestPdfInventoryLedgerExportWriter).Assembly
            .GetManifestResourceStream(resourceName);
        if (stream is not null) QuestPDF.Drawing.FontManager.RegisterFontFromStream(stream);
    }

    public byte[] Write(
        string title,
        string selection,
        IReadOnlyList<(InventoryLedgerRowDto Parent, IReadOnlyList<InventoryLedgerLineDto> Lines)> rows)
    {
        var document = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4.Landscape());
                page.Margin(12, Unit.Millimetre);
                page.DefaultTextStyle(style => style.FontFamily(FontFamily).FontSize(8));

                page.Header().Column(header =>
                {
                    header.Item().Text(title).Bold().FontSize(14);
                    header.Item().Text(selection).FontSize(8);
                    header.Item().PaddingBottom(4).BorderBottom(1)
                        .BorderColor(Colors.Grey.Lighten2);
                });

                page.Content().Column(column =>
                {
                    var first = true;
                    foreach (var (parent, lines) in rows)
                    {
                        if (!first) column.Item().PageBreak();
                        first = false;

                        var sku = parent;
                        column.Item().Table(table =>
                        {
                            table.ColumnsDefinition(columns =>
                            {
                                columns.RelativeColumn(2);
                                columns.RelativeColumn(2);
                                columns.RelativeColumn(2);
                                columns.RelativeColumn(2);
                            });

                            Cell(table, $"Department: {sku.DepartmentName ?? "-"}");
                            Cell(table, $"Class: {sku.ClassName ?? "-"}");
                            Cell(table, $"Category: {sku.CategoryName ?? "-"}");
                            Cell(table, string.Empty);

                            Cell(table, $"Supplier: {sku.SupplierName ?? "-"}");
                            Cell(table, $"Brand: {sku.BrandDescription ?? "-"}");
                            Cell(table, $"Model: {sku.Model ?? "-"}");
                            Cell(table, string.Empty);

                            Cell(table, $"Colour: {sku.Color ?? "-"}");
                            Cell(table, $"Size: {sku.Size ?? "-"}");
                            Cell(table, $"Material: {sku.MaterialDescription ?? "-"}");
                            Cell(table, $"Description: {sku.Description ?? "-"}");

                            Cell(table, $"SKU No. {sku.Sku}", bold: true);
                            Cell(table, $"C/D Quantity: {sku.QtyOnHand}");
                            Cell(table, $"Average Cost: {Money(sku.AverageCost)}");
                            Cell(table, $"C/D Amounts: {Money(sku.CurrentValue)}");

                            Cell(table, $"Re-order Level: {sku.ReorderLevel}");
                            Cell(table, $"Re-order Qty: {sku.ReorderQty}");
                            Cell(table, $"Sale-order Qty: {sku.SaleOrderQty}");
                            Cell(table, $"Hold Qty: {sku.HoldQty}");

                            Cell(table, $"Last Sales Date: {sku.LastIssued ?? "-"}");
                            Cell(table, $"Last Received Date: {sku.LastReceived ?? "-"}");
                        });

                        column.Item().PaddingTop(4).PaddingBottom(2)
                            .Text("Transaction Details / On Hand Details").Bold().FontSize(9);

                        column.Item().Table(table =>
                        {
                            table.ColumnsDefinition(columns =>
                            {
                                columns.ConstantColumn(58);
                                columns.ConstantColumn(44);
                                columns.RelativeColumn(1.4f);
                                columns.RelativeColumn(1.2f);
                                columns.ConstantColumn(42);
                                columns.ConstantColumn(48);
                                columns.ConstantColumn(55);
                                columns.ConstantColumn(44);
                                columns.ConstantColumn(50);
                                columns.ConstantColumn(55);
                            });

                            table.Header(header =>
                            {
                                header.Cell().Background(HeaderBackground).Padding(3).Text("Date").Bold();
                                header.Cell().Background(HeaderBackground).Padding(3).Text("Type").Bold();
                                header.Cell().Background(HeaderBackground).Padding(3).Text("TransNumber").Bold();
                                header.Cell().Background(HeaderBackground).Padding(3).Text("Reference").Bold();
                                header.Cell().Background(HeaderBackground).Padding(3).AlignRight().Text("Qty").Bold();
                                header.Cell().Background(HeaderBackground).Padding(3).AlignRight().Text("Net Cost").Bold();
                                header.Cell().Background(HeaderBackground).Padding(3).AlignRight().Text("Amount").Bold();
                                header.Cell().Background(HeaderBackground).Padding(3).AlignRight().Text("Qty").Bold();
                                header.Cell().Background(HeaderBackground).Padding(3).AlignRight().Text("Avg Cost").Bold();
                                header.Cell().Background(HeaderBackground).Padding(3).AlignRight().Text("Amount").Bold();
                            });

                            foreach (var line in lines)
                            {
                                Line(table, line.Date);
                                Line(table, line.Type);
                                Line(table, line.TxNumber);
                                Line(table, line.Reference ?? string.Empty);
                                Line(table, line.Quantity.ToString(), right: true);
                                Line(table, line.NetCost == 0 ? string.Empty : Money(line.NetCost), right: true);
                                Line(table, line.Amount == 0 ? string.Empty : Money(line.Amount), right: true);
                                Line(table, line.OnHandQuantity.ToString(), right: true);
                                Line(table, line.OnHandAverageCost == 0 ? string.Empty : Money(line.OnHandAverageCost), right: true);
                                Line(table, line.OnHandAmount == 0 ? string.Empty : Money(line.OnHandAmount), right: true);
                            }
                        });
                    }

                    if (rows.Count == 0) column.Item().Text("No ledger records.").Italic();
                });

                page.Footer().AlignRight().Text(text =>
                {
                    text.Span("Page ");
                    text.CurrentPageNumber();
                });
            });
        });

        return document.GeneratePdf();
    }

    private static void Cell(TableDescriptor table, string text, bool bold = false)
    {
        var cell = table.Cell().Padding(2).BorderBottom(1).BorderColor(Colors.Grey.Lighten3);
        if (bold) cell.Text(text).Bold(); else cell.Text(text);
    }

    private static void Line(TableDescriptor table, string text, bool right = false)
    {
        var cell = table.Cell().Padding(2).BorderBottom(1).BorderColor(Colors.Grey.Lighten4);
        if (right) cell.AlignRight().Text(text); else cell.Text(text);
    }

    private static string Money(decimal value) =>
        value.ToString("#,##0.00;(#,##0.00)", CultureInfo.InvariantCulture);
}
