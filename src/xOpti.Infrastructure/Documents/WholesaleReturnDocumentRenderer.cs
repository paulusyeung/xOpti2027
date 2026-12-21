using System.Globalization;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using xOpti.Application.Reporting;
using xOpti.Application.Sales.Documents;
using xOpti.Application.Wholesale;

namespace xOpti.Infrastructure.Documents;

public sealed class WholesaleReturnDocumentRenderer(InfrastructureOptions options)
    : IWholesaleReturnDocumentRenderer
{
    private static readonly byte[] OpticalCentreLogo = LoadOpticalCentreLogo();

    private const float QtyColumn = 60f;
    private const float PriceColumn = 85f;
    private const float TotalColumn = 85f;

    public RenderedDocument Render(
        WholesaleReturnDto document, bool duplicate, ReportLetterheadDto letterhead)
    {
        _ = new QuestPdfDocumentRenderer(options);
        var now = DateTime.Now;
        var status = string.IsNullOrWhiteSpace(document.Status)
            ? string.Empty
            : char.ToUpperInvariant(document.Status[0]) + document.Status[1..];
        var buyer = document.SupplierName ?? document.CustomerName ?? string.Empty;
        var pageWidth = PageSizes.Letter.Width - 64f;
        var fileName = $"{document.TxNumber}-wholesale-return"
            + $"{(duplicate ? "-duplicate" : string.Empty)}.pdf";

        var pdf = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.Letter);
                page.Margin(32);
                page.DefaultTextStyle(style => style.FontSize(9));

                page.Header().Row(row =>
                {
                    row.ConstantItem(68).Column(logo =>
                    {
                        logo.Item().Width(56).Height(48).Image(OpticalCentreLogo);
                        logo.Item().Width(56).AlignRight().Text("™").FontSize(8);
                    });
                    row.RelativeItem().Column(header =>
                    {
                        header.Item().AlignCenter().Text(
                            letterhead.LegalName.ToUpperInvariant()).Bold().FontSize(11);
                        header.Item().AlignCenter().Text(
                            $"({letterhead.ShopName.ToUpperInvariant()})").FontSize(9);
                        header.Item().AlignCenter().Text(letterhead.Address).FontSize(8);
                        header.Item().Row(line =>
                        {
                            line.RelativeItem().AlignRight()
                                .Text($"Phone: {letterhead.Phone}").FontSize(8);
                            line.ConstantItem(20);
                            line.RelativeItem().AlignLeft()
                                .Text($"Fax: {letterhead.Fax}").FontSize(8);
                        });
                    });
                });

                page.Content().Column(column =>
                {
                    column.Item().PaddingTop(10).Row(row =>
                    {
                        row.RelativeItem().Text($"G.S.T. NO. {letterhead.GstNumber}");
                        row.RelativeItem().AlignCenter().Text("WHOLESALES CREDIT RETURN").Bold().FontSize(12);
                        row.RelativeItem().AlignRight().Text("Page: 1");
                    });

                    column.Item().PaddingTop(12).Text(text =>
                    {
                        text.Span("RETURN FROM: ").Bold();
                        text.Span(buyer);
                    });

                    column.Item().PaddingTop(10).Row(row =>
                    {
                        row.RelativeItem().Text(
                            $"Returned on: {document.DateOfEntry.ToString("MMMM dd, yyyy", CultureInfo.InvariantCulture)}");
                        row.ConstantItem(140).Text(
                            $"A/C NO. {document.SupplierAccountNo ?? document.SupplierCode ?? string.Empty}");
                        row.ConstantItem(225).Text($"CREDIT RETURN NO. {document.TxNumber}");
                    });

                    column.Item().PaddingTop(2).Row(row =>
                    {
                        row.RelativeItem().Text(
                            $"Ref. Invoice No.: {document.OriginalInvoiceNumber}");
                        if (!string.IsNullOrWhiteSpace(document.Particulars))
                        {
                            row.RelativeItem().Text($"Particular: {document.Particulars}");
                        }
                    });

                    column.Item().PaddingTop(10).Table(table =>
                    {
                        table.ColumnsDefinition(columns =>
                        {
                            columns.ConstantColumn(70);
                            columns.ConstantColumn(QtyColumn);
                            columns.ConstantColumn(90);
                            columns.RelativeColumn();
                            columns.ConstantColumn(PriceColumn);
                            columns.ConstantColumn(TotalColumn);
                        });
                        table.Header(header =>
                        {
                            HeaderCell(table, "SKU");
                            HeaderCell(table, "QUANTITY", true);
                            HeaderCell(table, "BRAND NAME");
                            HeaderCell(table, "DESCRIPTION");
                            HeaderCell(table, "UNIT\nCOST", true);
                            HeaderCell(table, "TOTAL COST", true);
                        });
                        foreach (var line in document.Lines)
                        {
                            // Quantities are stored negated on a return; the
                            // legacy report prints that stored value as-is.
                            DataCell(table, line.Sku);
                            DataCell(table, (-line.Quantity).ToString(), true);
                            DataCell(table, line.Brand ?? string.Empty);
                            DataCell(table, line.Description ?? string.Empty);
                            DataCell(table, line.UnitCost.ToString("0.00"), true);
                            DataCell(table, line.Amount.ToString("0.00"), true);
                        }
                    });

                    column.Item().PaddingTop(8).Row(totalRow =>
                    {
                        totalRow.ConstantItem(70).Text("Total Qty:").Bold();
                        totalRow.ConstantItem(QtyColumn).PaddingRight(3).AlignRight()
                            .Text((-document.Lines.Sum(line => line.Quantity)).ToString()).Bold();
                        totalRow.RelativeItem();
                    });

                    column.Item().PaddingTop(12).Table(totals =>
                    {
                        totals.ColumnsDefinition(columns =>
                        {
                            columns.ConstantColumn(70);
                            columns.ConstantColumn(QtyColumn);
                            columns.ConstantColumn(90);
                            columns.RelativeColumn();
                            columns.ConstantColumn(PriceColumn);
                            columns.ConstantColumn(TotalColumn);
                        });
                        TotalRow(totals, "Net Return:", document.TotalSale);
                        TotalRow(totals, "Total Tax:", document.TaxA + document.TaxB);
                        TotalRow(totals, "Freight:", document.Freight);
                        TotalRow(totals, "TOTAL:", document.TotalAmount, bold: true);
                    });

                    column.Item().PaddingTop(80).Width(pageWidth * 0.4f).Column(signature =>
                    {
                        signature.Item().LineHorizontal(0.75f);
                        signature.Item().AlignCenter()
                            .Text("SIGNED WITH COMPANY CHOP").FontSize(8);
                        signature.Item().AlignCenter()
                            .Text("(RECEIVED THE ABOVE IN GOOD CONDITION)").FontSize(8);
                    });
                });

                page.Footer().Row(footer =>
                {
                    footer.RelativeItem().AlignCenter()
                        .Text($"STATUS: {status.ToUpperInvariant()}").FontSize(4);
                    footer.RelativeItem().AlignRight().Text(
                        $"Printed on: {now:MMM dd, yyyy}  {now:hh:mm tt}").FontSize(4);
                });
            });
        })
        .WithMetadata(new DocumentMetadata
        {
            Title = $"Wholesale return {document.TxNumber}",
            Author = "xOpti",
            Subject = duplicate ? "Duplicate wholesale return" : "Wholesale return",
            Creator = "xOpti Wholesale",
            Producer = "QuestPDF",
            CreationDate = document.DateOfEntry.UtcDateTime,
        })
        .GeneratePdf();
        return new RenderedDocument(pdf, "application/pdf", fileName);
    }

    private static void TotalRow(
        TableDescriptor table, string label, decimal value, bool bold = false)
    {
        table.Cell();
        table.Cell();
        table.Cell();
        table.Cell();
        table.Cell().AlignRight().PaddingVertical(3).PaddingHorizontal(3)
            .Text(text => { if (bold) text.Span(label).Bold(); else text.Span(label); });
        table.Cell().AlignRight().BorderBottom(0.5f).BorderColor(Colors.Grey.Medium)
            .PaddingVertical(3).PaddingHorizontal(3)
            .Text(text =>
            {
                var amount = value.ToString("#,##0.00", CultureInfo.InvariantCulture);
                if (bold) text.Span(amount).Bold(); else text.Span(amount);
            });
    }

    private static void HeaderCell(
        TableDescriptor table, string text, bool alignRight = false)
    {
        var cell = table.Cell().PaddingHorizontal(3)
            .BorderBottom(0.75f).BorderColor(Colors.Black).PaddingBottom(2);
        if (alignRight) cell = cell.AlignRight();
        cell.Text(text).Bold();
    }

    private static void DataCell(
        TableDescriptor table, string text, bool alignRight = false)
    {
        var cell = table.Cell().PaddingHorizontal(3).PaddingVertical(2);
        if (alignRight) cell = cell.AlignRight();
        cell.Text(text);
    }

    private static byte[] LoadOpticalCentreLogo()
    {
        using var stream = typeof(QuestPdfReportRenderer).Assembly.GetManifestResourceStream(
            "xOpti.Infrastructure.Documents.Assets.optical-centre-logo.png")
            ?? throw new InvalidOperationException("Embedded optical centre logo is missing.");
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }
}
