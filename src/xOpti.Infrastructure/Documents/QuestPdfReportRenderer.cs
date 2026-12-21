using System.Globalization;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using xOpti.Application.Customers;
using xOpti.Application.Reporting;
using xOpti.Application.Sales.Documents;
using xOpti.Application.Wholesale;

namespace xOpti.Infrastructure.Documents;

public sealed class QuestPdfReportRenderer(InfrastructureOptions options) : IReportRenderer
{
    private const string ReportFontFamily = "Liberation Sans";

    private static readonly byte[] OpticalCentreLogo = LoadOpticalCentreLogo();

    static QuestPdfReportRenderer()
    {
        RegisterReportFont("xOpti.Infrastructure.Documents.Assets.LiberationSans-Regular.ttf");
        RegisterReportFont("xOpti.Infrastructure.Documents.Assets.LiberationSans-Bold.ttf");
    }

    private static void RegisterReportFont(string resourceName)
    {
        using var stream = typeof(QuestPdfReportRenderer).Assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Embedded font is missing: {resourceName}");
        QuestPDF.Drawing.FontManager.RegisterFontFromStream(stream);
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

    public RenderedDocument RenderPackingList(
        WholesalePackingListDto document, bool duplicate, ReportLetterheadDto letterhead)
    {
        _ = new QuestPdfDocumentRenderer(options);
        var now = DateTime.Now;
        var status = string.IsNullOrWhiteSpace(document.Status)
            ? string.Empty
            : char.ToUpperInvariant(document.Status[0]) + document.Status[1..];
        var pageWidth = PageSizes.Letter.Width - 64f;

        var pdf = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.Letter);
                page.Margin(32);
                page.DefaultTextStyle(style => style.FontFamily(ReportFontFamily).FontSize(9));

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
                        row.RelativeItem().AlignCenter().Text("PACKING LIST").Bold().FontSize(12);
                        row.RelativeItem().AlignRight().Text("Page: 1");
                    });

                    column.Item().PaddingTop(12).Text(text =>
                    {
                        text.Span("SHIP TO: ").Bold();
                        text.Span(document.SupplierName ?? document.CustomerName ?? string.Empty);
                    });

                    column.Item().PaddingTop(10).Row(row =>
                    {
                        row.RelativeItem().Text(
                            $"Date: {document.DateOfEntry.ToString("MMMM dd, yyyy", CultureInfo.InvariantCulture)}");
                        row.ConstantItem(140).Text(
                            $"A/C NO. {document.SupplierAccountNo ?? document.SupplierCode ?? string.Empty}");
                        row.ConstantItem(195).Text($"PACKING LIST NO. {document.TxNumber}");
                    });

                    if (!string.IsNullOrWhiteSpace(document.RefNumber))
                    {
                        column.Item().PaddingTop(2).Text($"Ref. No.: {document.RefNumber}");
                    }

                    if (!string.IsNullOrWhiteSpace(document.ShipToAddress))
                    {
                        column.Item().Text(document.ShipToAddress);
                    }
                    if (!string.IsNullOrWhiteSpace(document.ShippingInstructions))
                    {
                        column.Item().Text($"Instructions: {document.ShippingInstructions}");
                    }

                    column.Item().PaddingTop(10).Table(table =>
                    {
                        table.ColumnsDefinition(columns =>
                        {
                            columns.ConstantColumn(70);
                            columns.ConstantColumn(60);
                            columns.ConstantColumn(90);
                            columns.RelativeColumn();
                        });
                        table.Header(header =>
                        {
                            PackingHeaderCell(table, "SKU");
                            PackingHeaderCell(table, "QUANTITY", true);
                            PackingHeaderCell(table, "BRAND NAME");
                            PackingHeaderCell(table, "DESCRIPTION");
                        });
                        foreach (var line in document.Lines)
                        {
                            var description = string.Join(" ", new[]
                            {
                                line.CategoryName, line.Model, line.Color, line.Size,
                            }.Where(value => !string.IsNullOrWhiteSpace(value)));
                            if (string.IsNullOrWhiteSpace(description))
                            {
                                description = line.Description ?? string.Empty;
                            }

                            PackingDataCell(table, line.Sku);
                            PackingDataCell(table, line.Quantity.ToString(), true);
                            PackingDataCell(table, line.BrandDescription ?? string.Empty);
                            PackingDataCell(table, description);
                        }
                    });

                    column.Item().PaddingTop(8).Row(row =>
                    {
                        row.ConstantItem(70).Text("Total Qty:").Bold();
                        row.ConstantItem(60).PaddingRight(3).AlignRight()
                            .Text(document.Lines.Sum(line => line.Quantity).ToString()).Bold();
                        row.RelativeItem();
                    });

                    // Leave room for the customer's signature and chop.
                    column.Item().PaddingTop(140);
                    column.Item().Width(pageWidth * 0.4f).Column(signature =>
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
            Title = $"Packing list {document.TxNumber}",
            Author = "xOpti",
            Subject = duplicate ? "Duplicate packing list" : "Packing list",
            Creator = "xOpti Reporting",
            Producer = "QuestPDF",
            CreationDate = document.DateOfEntry.UtcDateTime,
        })
        .GeneratePdf();
        return new RenderedDocument(pdf, "application/pdf",
            $"{document.TxNumber}-packing{(duplicate ? "-duplicate" : string.Empty)}.pdf");
    }

    private static void PackingHeaderCell(
        TableDescriptor table, string text, bool alignRight = false)
    {
        var cell = table.Cell().PaddingHorizontal(3)
            .BorderBottom(0.75f).BorderColor(Colors.Black).PaddingBottom(2);
        if (alignRight) cell = cell.AlignRight();
        cell.Text(text).Bold();
    }

    private static void PackingDataCell(
        TableDescriptor table, string text, bool alignRight = false)
    {
        var cell = table.Cell().PaddingHorizontal(3).PaddingVertical(2);
        if (alignRight) cell = cell.AlignRight();
        cell.Text(text);
    }

    public RenderedDocument RenderWholesaleStatement(WholesaleStatementDto statement,
        bool duplicate)
    {
        _ = new QuestPdfDocumentRenderer(options);
        var pdf = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(18, Unit.Millimetre);
                page.DefaultTextStyle(style => style.FontSize(10));
                page.Content().Column(column =>
                {
                    column.Item().Text("xOpti wholesale statement").Bold().FontSize(18);
                    if (duplicate)
                        column.Item().Background(Colors.Red.Lighten3).Padding(3)
                            .Text("DUPLICATE WHOLESALE STATEMENT").Bold();
                    column.Item().PaddingTop(8).Text(
                        $"Customer {statement.CustomerName} (#{statement.CustomerId})");
                    column.Item().Text($"{statement.From:yyyy-MM-dd} to {statement.To:yyyy-MM-dd}");
                    column.Item().Text($"Opening {statement.OpeningBalance:0.0000}");
                    column.Item().Text($"Invoiced {statement.Invoiced:0.0000}");
                    column.Item().Text($"Returned {statement.Returned:0.0000}");
                    column.Item().Text($"Payments {statement.Payments:0.0000}");
                    column.Item().Text($"Closing {statement.ClosingBalance:0.0000}").Bold();
                    column.Item().Text($"Credit limit {statement.CreditLimit:0.0000}"
                        + (statement.OverCreditLimit ? " · over limit" : string.Empty));

                    column.Item().PaddingTop(8).Table(table =>
                    {
                        table.ColumnsDefinition(columns =>
                        {
                            columns.ConstantColumn(80);
                            columns.RelativeColumn(3);
                            columns.ConstantColumn(80);
                            columns.ConstantColumn(90);
                        });
                        table.Header(header =>
                        {
                            header.Cell().Text("Date").Bold();
                            header.Cell().Text("Document").Bold();
                            header.Cell().Text("Type").Bold();
                            header.Cell().AlignRight().Text("Amount").Bold();
                        });
                        foreach (var item in statement.Items)
                        {
                            table.Cell().Text(item.Date.ToString("yyyy-MM-dd"));
                            table.Cell().Text(item.TxNumber);
                            table.Cell().Text(item.DocumentType);
                            table.Cell().AlignRight().Text(item.Amount.ToString("0.0000"));
                        }
                    });
                    column.Item().PaddingTop(16).Text(duplicate ? "DUPLICATE" : "CUSTOMER COPY")
                        .FontSize(8);
                });
            });
        })
        .WithMetadata(new DocumentMetadata
        {
            Title = $"Wholesale statement {statement.CustomerId}",
            Author = "xOpti",
            Subject = duplicate ? "Duplicate wholesale statement" : "Wholesale statement",
            Creator = "xOpti Reporting",
            Producer = "QuestPDF",
            CreationDate = DateTime.UtcNow,
        })
        .GeneratePdf();
        return new RenderedDocument(pdf, "application/pdf",
            $"wholesale-statement-{statement.CustomerId}"
            + $"{(duplicate ? "-duplicate" : string.Empty)}.pdf");
    }

    public RenderedDocument RenderReport(ReportDocument document)
    {
        _ = new QuestPdfDocumentRenderer(options);
        var pdf = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(16, Unit.Millimetre);
                page.DefaultTextStyle(style => style.FontFamily("Lato").FontSize(9));
                QuestPdfReportComponents.PageNumbers(page);
                page.Content().Column(column =>
                {
                    QuestPdfReportComponents.Header(column, document.Entry.Title,
                        document.Entry.LogicalName, document.AsOf, document.Duplicate);
                    if (document.Parameters.Count > 0)
                    {
                        column.Item().PaddingTop(6).Text(string.Join(" · ",
                            document.Parameters.OrderBy(pair => pair.Key)
                                .Where(pair => pair.Value is not null)
                                .Select(pair => $"{pair.Key}={pair.Value}"))).FontSize(8);
                    }
                    QuestPdfReportComponents.DataTable(column, document.Columns, document.Rows);
                    if (document.Truncated)
                        column.Item().PaddingTop(8).Background(Colors.Orange.Lighten3)
                            .Padding(4).Text($"Truncated at {document.AppliedCap} rows; "
                                + "narrow the parameters or export the underlying data.")
                            .Bold();
                    if (document.Stale)
                        column.Item().PaddingTop(4).Text("Stale read model; refresh before relying on this output.")
                            .FontColor(Colors.Red.Darken2).Bold();
                });
            });
        })
        .WithMetadata(new DocumentMetadata
        {
            Title = $"{document.Entry.Id} {document.Entry.LogicalName}",
            Author = "xOpti",
            Subject = document.Entry.Title,
            Creator = "xOpti Reporting",
            Producer = "QuestPDF",
            CreationDate = document.AsOf.UtcDateTime,
        })
        .GeneratePdf();
        return new RenderedDocument(pdf, "application/pdf",
            $"{document.Entry.Id}{(document.Duplicate ? "-duplicate" : string.Empty)}.pdf");
    }


    public RenderedDocument RenderCustomerStatement(CustomerStatementDto statement, bool duplicate)
    {
        _ = new QuestPdfDocumentRenderer(options);
        var pdf = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(16, Unit.Millimetre);
                page.DefaultTextStyle(style => style.FontFamily("Lato").FontSize(9));
                QuestPdfReportComponents.PageNumbers(page);
                page.Content().Column(column =>
                {
                    QuestPdfReportComponents.Header(column, "Customer statement",
                        $"Customer #{statement.CustomerId} {statement.CustomerName}", DateTimeOffset.UtcNow,
                        duplicate);
                    column.Item().PaddingTop(4).Text($"{statement.From:yyyy-MM-dd} to {statement.To:yyyy-MM-dd}");
                    column.Item().Text($"Opening {statement.OpeningBalance:0.0000}");
                    column.Item().Text($"Charges {statement.Charges:0.0000}");
                    column.Item().Text($"Payments {statement.Payments:0.0000}");
                    column.Item().Text($"Refunds {statement.Refunds:0.0000}");
                    column.Item().Text($"Closing {statement.ClosingBalance:0.0000}").Bold();
                    column.Item().PaddingTop(8).Table(table =>
                    {
                        table.ColumnsDefinition(columns =>
                        {
                            columns.ConstantColumn(60);
                            columns.RelativeColumn(2);
                            columns.ConstantColumn(50);
                            columns.ConstantColumn(70);
                        });
                        table.Header(header =>
                        {
                            header.Cell().Text("Date").Bold();
                            header.Cell().Text("Document").Bold();
                            header.Cell().Text("Type").Bold();
                            header.Cell().AlignRight().Text("Amount").Bold();
                        });
                        foreach (var item in statement.Items)
                        {
                            table.Cell().Text(item.DateOfEntry.UtcDateTime.ToString("yyyy-MM-dd"));
                            table.Cell().Text(item.TxNumber);
                            table.Cell().Text(item.TxType);
                            table.Cell().AlignRight().Text(item.TotalAmount.ToString("0.0000"));
                        }
                    });
                });
            });
        })
        .WithMetadata(new DocumentMetadata
        {
            Title = $"Customer statement {statement.CustomerId}",
            Author = "xOpti",
            Subject = duplicate ? "Duplicate customer statement" : "Customer statement",
            Creator = "xOpti Reporting",
            Producer = "QuestPDF",
            CreationDate = DateTime.UnixEpoch,
        })
        .GeneratePdf();
        return new RenderedDocument(pdf, "application/pdf",
            $"customer-statement-{statement.CustomerId}"
            + $"{(duplicate ? "-duplicate" : string.Empty)}.pdf");
    }

    public RenderedDocument RenderBarCodeTags(
        BarCodeTagDocument document, ReportLetterheadDto letterhead)
    {
        _ = new QuestPdfDocumentRenderer(options);

        var pages = new List<List<BarCodeTagLabel>>();
        for (var offset = 0; offset < document.Labels.Count; offset += 20)
        {
            // Legacy Crystal fills all 4 x 5 cells left-to-right, top-to-bottom.
            pages.Add(document.Labels.Skip(offset).Take(20).ToList());
        }

        var pdf = Document.Create(container =>
        {
            foreach (var pageLabels in pages)
            {
                container.Page(page =>
                {
                    // Legacy Crystal output: US Letter, 4 x 5 labels, L-to-R rows.
                    page.Size(PageSizes.Letter);
                    page.MarginLeft(34.8f);
                    page.MarginRight(22.8f);
                    page.MarginTop(66f);
                    page.MarginBottom(38.5f);
                    page.DefaultTextStyle(style => style.FontFamily(ReportFontFamily).FontSize(7));

                    page.Content().Table(table =>
                    {
                        table.ColumnsDefinition(columns =>
                        {
                            for (var i = 0; i < 4; i++)
                            {
                                columns.ConstantColumn(138.6f);
                            }
                        });

                        foreach (var label in pageLabels)
                        {
                            table.Cell().Height(137f)
                                .Element(cell => ComposeBarCodeLabel(cell, label, letterhead));
                        }
                    });
                });
            }
        })
        .WithMetadata(new DocumentMetadata
        {
            Title = $"Bar code tags {document.FromTxNumber}-{document.ToTxNumber}",
            Author = "xOpti",
            Subject = "Bar Code Tag",
            Creator = "xOpti Reporting",
            Producer = "QuestPDF",
            CreationDate = DateTime.UtcNow,
        })
        .GeneratePdf();

        return new RenderedDocument(pdf, "application/pdf",
            $"{document.FromTxNumber}-{document.ToTxNumber}-barcode-tags"
            + $"{(document.Duplicate ? "-duplicate" : string.Empty)}.pdf");
    }

    public RenderedDocument RenderInvoiceReport(InvoiceReport report, ReportLetterheadDto letterhead)
    {
        _ = new QuestPdfDocumentRenderer(options);

        var pdf = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.Letter);
                page.MarginLeft(54f);
                page.MarginRight(32f);
                page.MarginTop(59f);
                page.MarginBottom(42f);
                page.DefaultTextStyle(style => style.FontFamily(ReportFontFamily).FontSize(8.5f));

                page.Content().Column(column =>
                {
                    // Title block and the legacy Chinese shop logo.
                    column.Item().Row(row =>
                    {
                        row.RelativeItem().Column(title =>
                        {
                            title.Item().Text("Invoice").Bold().FontSize(28);
                            title.Item().PaddingTop(1).Width(168).BorderBottom(1)
                                .Height(1);
                            title.Item().PaddingTop(4).Row(meta =>
                            {
                                meta.ConstantItem(70).Text("Date:").Bold().FontSize(9.5f);
                                meta.RelativeItem().Text(report.DateOfEntry.ToString("MMMM dd, yyyy"))
                                    .FontSize(9.5f);
                            });
                            title.Item().PaddingTop(2).Row(meta =>
                            {
                                meta.ConstantItem(70).Text("Invoice No.:").Bold().FontSize(9.5f);
                                meta.RelativeItem().Text(report.TxNumber).FontSize(9.5f);
                            });
                        });
                        row.ConstantItem(160).Column(logo =>
                        {
                            logo.Item().AlignRight().Width(60).Height(60).Image(OpticalCentreLogo);
                            logo.Item().Width(60).AlignRight().PaddingRight(2).Text("TM").FontSize(6);
                        });
                    });

                    // Sold To / Ship To.
                    column.Item().PaddingTop(44).Row(row =>
                    {
                        row.RelativeItem().Column(party =>
                        {
                            party.Item().Row(label =>
                            {
                                label.ConstantItem(55).Text("Sold To:").Bold().FontSize(9.5f);
                                label.RelativeItem().AlignMiddle().LineHorizontal(1);
                            });
                            party.Item().PaddingTop(4).PaddingLeft(18)
                                .Text(report.CustomerName).Bold().FontSize(9.5f);
                            party.Item().PaddingTop(42).PaddingLeft(18)
                                .Text(report.CustomerPhone ?? string.Empty).Bold().FontSize(9.5f);
                        });
                        row.ConstantItem(10);
                        row.RelativeItem().Column(party =>
                        {
                            party.Item().Row(label =>
                            {
                                label.ConstantItem(55).Text("Ship To:").Bold().FontSize(9.5f);
                                label.RelativeItem().AlignMiddle().LineHorizontal(1);
                            });
                            party.Item().PaddingTop(4).PaddingLeft(18)
                                .Text(report.CustomerName).Bold().FontSize(9.5f);
                            party.Item().PaddingTop(42).PaddingLeft(18)
                                .Text(report.CustomerPhone ?? string.Empty).Bold().FontSize(9.5f);
                        });
                    });

                    // Order information grid.
                    column.Item()
                    .PaddingTop(20)
                    .BorderTop(0.75f)
                    .BorderLeft(0.75f)
                    .BorderColor(Colors.Black)
                    .Table(table =>
                    {
                        InvoiceColumns(table, 72, 95, 117, 113, 90, 39);

                        InvoiceGridRow(table, new[]
                        {
                            "VIP No.", "Order No.", "Sales Person", "Order Date", "Shipped Date", "Terms",
                        }, bold: true, fontSize: 8.5f, centered: true);

                        InvoiceGridRow(table, new[]
                        {
                            report.VipCode ?? string.Empty,
                            report.OrderNumber ?? string.Empty,
                            report.SalesPerson ?? string.Empty,
                            report.OrderDate is { } ordered ? FormatDate(ordered) : string.Empty,
                            FormatDate(report.DateOfEntry),
                            "C.O.D.",
                        }, centered: true);
                    });

                    // Line items.
                    column.Item()
                    .PaddingTop(20)
                    .BorderTop(0.75f)
                    .BorderColor(Colors.Black)
                    .Table(table =>
                    {
                        InvoiceColumns(table, 61, 25, 79, 35, 186, 33, 55, 52);
                        InvoiceGridRow(table, new[]
                        {
                            "Line No.", "Qty", "SKU Code", "Type", "Description",
                            "Tax", "Unit Price", "Amount",
                        }, bold: true, fontSize: 8.5f, leftBorder: true);
                        foreach (var line in report.Lines)
                        {
                            InvoiceGridRow(table, new[]
                            {
                                line.RowNo.ToString("0.0"),
                                line.Qty.ToString(),
                                line.Sku,
                                string.Empty,
                                line.Description ?? string.Empty,
                                line.TaxCode ?? string.Empty,
                                InvoiceMoney(line.UnitPrice),
                                InvoiceMoney(line.Amount),
                            }, boxed: false, rightAlignLastTwo: true);
                        }
                    });

                    // Payment details and totals.
                    column.Item().PaddingTop(22).Row(row =>
                    {
                        row.RelativeItem().PaddingLeft(4).Border(1).BorderColor(Colors.Black)
                            .Padding(6).Column(payment =>
                            {
                                payment.Item().AlignCenter().Text("THIS PAYMENT DETAILS")
                                    .Bold().FontSize(12);
                                payment.Item().PaddingTop(5).Row(head =>
                                {
                                    head.RelativeItem();
                                    head.ConstantItem(50).AlignRight().Text("Exchange").Bold().FontSize(8);
                                    head.ConstantItem(72).AlignRight().Text("Canadian").Bold().FontSize(8);
                                });
                                payment.Item().Row(head =>
                                {
                                    head.ConstantItem(70).Text("Type").Bold().FontSize(8);
                                    head.ConstantItem(110).Text("CardNumber/Authorization")
                                        .Bold().FontSize(8);
                                    head.RelativeItem().AlignRight().Text("Tender").Bold().FontSize(8);
                                    head.ConstantItem(35).AlignRight().Text("Rate").Bold().FontSize(8);
                                    head.ConstantItem(70).AlignRight().Text("Amounts").Bold().FontSize(8);
                                });
                                payment.Item().BorderBottom(1).BorderColor(Colors.Black).Height(1);
                                foreach (var tender in report.Payments)
                                {
                                    payment.Item().PaddingTop(3).Row(line =>
                                    {
                                        line.ConstantItem(70).Text(tender.Type).FontSize(9.5f);
                                        line.ConstantItem(100)
                                            .Text(tender.CardAuthorization ?? string.Empty).FontSize(9.5f);
                                        line.RelativeItem().AlignRight()
                                            .Text(tender.AmountTender.ToString("0.00")).FontSize(9.5f);
                                        line.ConstantItem(35).AlignRight()
                                            .Text(tender.ExchangeRate.ToString("0.00")).FontSize(9.5f);
                                        line.ConstantItem(70).AlignRight()
                                            .Text(tender.EqAmount.ToString("0.00")).FontSize(9.5f);
                                    });
                                }
                                payment.Item().PaddingTop(4).AlignRight().Width(70)
                                    .BorderBottom(1).BorderColor(Colors.Black);
                                payment.Item().PaddingTop(2).AlignRight().Width(70)
                                    .BorderBottom(1).BorderColor(Colors.Black);
                            });

                        row.ConstantItem(124).Table(table =>
                        {
                            InvoiceColumns(table, 68, 56);
                            InvoiceTotalRow(table, "Net Sales:", InvoiceMoney(report.NetSales),
                                topBorder: true);
                            InvoiceTotalRow(table, report.TaxALabel, InvoiceMoney(report.TaxAAmount));
                            if (report.TaxBLabel.Length > 0)
                                InvoiceTotalRow(table, report.TaxBLabel, InvoiceMoney(report.TaxBAmount));
                            InvoiceTotalRow(table, "Gross Sales:", InvoiceMoney(report.GrossSales));
                            InvoiceTotalRow(table, "Deposit:", InvoiceMoney(report.Deposit));
                            InvoiceTotalRow(table, "Balance:", InvoiceMoney(report.Balance));
                        });
                    });

                });

                // Anchored to the page bottom so its position never depends on
                // how many line items or payments the content area contains.
                page.Footer().Column(footer =>
                {
                    footer.Item().Text(
                        "30 DAYS WARRANTY ON CONTACT LENSES.  90 DAYS WARRANTY ON ALL OTHER "
                        + "PRESCRIPTION ITEMS.").FontSize(9.5f);
                    footer.Item().Text("NO CASH REFUNDS, EXCHANGES WITH RECEIPT ONLY.").FontSize(9.5f);
                    footer.Item().Row(notice =>
                    {
                        notice.RelativeItem().Text($"G.S.T. NO. {letterhead.GstNumber}").FontSize(9.5f);
                        notice.ConstantItem(130).AlignRight().Text(
                            $"{DateTime.Now:MMM dd, yyyy}  {DateTime.Now:hh:mm:ss}AM").FontSize(8);
                    });
                    footer.Item().LineHorizontal(1);
                    footer.Item().Column(identity =>
                    {
                        identity.Item().Text($"{letterhead.ShopName.ToUpperInvariant()}    "
                            + letterhead.LegalName.ToUpperInvariant()).Bold().FontSize(9.5f);
                        identity.Item().PaddingTop(2).Text(letterhead.Address).FontSize(9.5f);
                        identity.Item().Text($"Phone: {letterhead.Phone}       Fax: {letterhead.Fax}")
                            .FontSize(9.5f);
                    });
                });
            });
        })
        .WithMetadata(new DocumentMetadata
        {
            Title = $"Invoice {report.TxNumber}",
            Author = "xOpti",
            Subject = "Invoice",
            Creator = "xOpti Reporting",
            Producer = "QuestPDF",
            CreationDate = DateTime.UtcNow,
        })
        .GeneratePdf();

        return new RenderedDocument(pdf, "application/pdf", $"{report.TxNumber}-invoice.pdf");
    }

    private static void InvoiceGridRow(TableDescriptor table, string[] cells,
        bool bold = false, float fontSize = 8.5f, bool centered = false, bool leftBorder = false)
    {
        foreach (var text in cells)
        {
            var container = table.Cell()
                .BorderBottom(0.75f)          // Bottom line of each cell
                .BorderRight(0.75f)           // Right line of each cell
                .BorderColor(Colors.Black);
            if (leftBorder) container = container.BorderLeft(0.75f).BorderColor(Colors.Black);
            container = container
                .PaddingVertical(3)           // Inner spacing (MUST be after Border)
                .PaddingHorizontal(4)
                .AlignMiddle();
            if (centered) container = container.AlignCenter();
            container.Text(t =>
            {
                var span = t.Span(text).FontSize(fontSize);
                if (bold)
                    span.Bold();
            });
        }
    }

    private static string FormatDate(DateTimeOffset value) => value.ToString("MMMM dd, yyyy");

    private static string InvoiceMoney(decimal value) =>
        value.ToString("#,##0.00", System.Globalization.CultureInfo.InvariantCulture);

    private static void InvoiceColumns(TableDescriptor table, params float[] widths)
    {
        table.ColumnsDefinition(columns =>
        {
            foreach (var width in widths) columns.ConstantColumn(width);
        });
    }

    private static void InvoiceGridRow(TableDescriptor table, IReadOnlyList<string> cells,
        bool bold = false, bool boxed = true, float fontSize = 9.5f,
        bool rightAlignLastTwo = false)
    {
        for (var index = 0; index < cells.Count; index++)
        {
            var container = table.Cell().PaddingHorizontal(4).PaddingVertical(3);
            if (boxed) container = container.Border(0.6f).BorderColor(Colors.Black);
            if (rightAlignLastTwo && index >= cells.Count - 2) container = container.AlignRight();
            var text = container.Text(cells[index]).FontSize(fontSize);
            if (bold) text.Bold();
        }
    }

    private static void InvoiceGridSeparator(TableDescriptor table, int cellCount)
    {
        for (var i = 0; i < cellCount; i++)
            table.Cell().BorderBottom(0.6f).BorderColor(Colors.Black).Height(1);
    }

    private static void InvoiceTotalRow(TableDescriptor table, string label, string amount,
        bool topBorder = false)
    {
        var labelCell = table.Cell().BorderBottom(1).BorderColor(Colors.Black);
        if (topBorder) labelCell = labelCell.BorderTop(1).BorderColor(Colors.Black);
        labelCell.PaddingHorizontal(4).PaddingVertical(3).Text(label).Bold().FontSize(9.5f);

        var valueCell = table.Cell().BorderBottom(1).BorderRight(1).BorderColor(Colors.Black);
        if (topBorder) valueCell = valueCell.BorderTop(1).BorderColor(Colors.Black);
        valueCell.PaddingHorizontal(4).PaddingVertical(3).AlignRight().Text(amount).FontSize(9.5f);
    }

    public RenderedDocument RenderOrderReport(OrderReport report, ReportLetterheadDto letterhead)
    {
        _ = new QuestPdfDocumentRenderer(options);

        var pdf = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.Letter);
                page.MarginLeft(54f);
                page.MarginRight(32f);
                page.MarginTop(59f);
                page.MarginBottom(42f);
                page.DefaultTextStyle(style => style.FontFamily(ReportFontFamily).FontSize(8.5f));

                if (report.IsVoid)
                {
                    page.Background()
                        .AlignCenter()
                        .AlignMiddle()
                        .Rotate(-30)
                        .Text("VOID")
                        .FontSize(120)
                        .Bold()
                        .FontColor(Colors.Red.Lighten3);
                }

                page.Content().Column(column =>
                {
                    // Title block and the legacy Chinese shop logo.
                    column.Item().Row(row =>
                    {
                        row.RelativeItem().Column(title =>
                        {
                            title.Item().Text("Sale Order").Bold().FontSize(28);
                            title.Item().PaddingTop(1).Width(168).BorderBottom(1)
                                .Height(1);
                            title.Item().PaddingTop(4).Row(meta =>
                            {
                                meta.ConstantItem(70).Text("Date:").Bold().FontSize(9.5f);
                                meta.RelativeItem().Text(report.DateOfEntry.ToString("MMMM dd, yyyy"))
                                    .FontSize(9.5f);
                            });
                            title.Item().PaddingTop(2).Row(meta =>
                            {
                                meta.ConstantItem(70).Text("Order No.:").Bold().FontSize(9.5f);
                                meta.RelativeItem().Text(report.TxNumber).FontSize(9.5f);
                            });
                        });
                        row.ConstantItem(160).Column(logo =>
                        {
                            logo.Item().AlignRight().Width(60).Height(60).Image(OpticalCentreLogo);
                            logo.Item().Width(60).AlignRight().PaddingRight(2).Text("TM").FontSize(6);
                        });
                    });

                    // Sold To / Ship To.
                    column.Item().PaddingTop(44).Row(row =>
                    {
                        row.RelativeItem().Column(party =>
                        {
                            party.Item().Row(label =>
                            {
                                label.ConstantItem(55).Text("Sold To:").Bold().FontSize(9.5f);
                                label.RelativeItem().AlignMiddle().LineHorizontal(1);
                            });
                            party.Item().PaddingTop(4).PaddingLeft(18)
                                .Text(report.CustomerName).Bold().FontSize(9.5f);
                            party.Item().PaddingTop(1).PaddingLeft(18)
                                .Text(report.CustomerCity ?? string.Empty).FontSize(9.5f);
                            party.Item().PaddingTop(18).PaddingLeft(18)
                                .Text(report.CustomerPhone ?? string.Empty).Bold().FontSize(9.5f);
                        });
                        row.ConstantItem(10);
                        row.RelativeItem().Column(party =>
                        {
                            party.Item().Row(label =>
                            {
                                label.ConstantItem(55).Text("Ship To:").Bold().FontSize(9.5f);
                                label.RelativeItem().AlignMiddle().LineHorizontal(1);
                            });
                            party.Item().PaddingTop(4).PaddingLeft(18)
                                .Text(report.CustomerName).Bold().FontSize(9.5f);
                            party.Item().PaddingTop(1).PaddingLeft(18)
                                .Text(report.CustomerCity ?? string.Empty).FontSize(9.5f);
                            party.Item().PaddingTop(18).PaddingLeft(18)
                                .Text(report.CustomerPhone ?? string.Empty).Bold().FontSize(9.5f);
                        });
                    });

                    // Order information grid.
                    column.Item()
                    .PaddingTop(20)
                    .BorderTop(0.75f)
                    .BorderLeft(0.75f)
                    .BorderColor(Colors.Black)
                    .Table(table =>
                    {
                        InvoiceColumns(table, 72, 95, 117, 113, 90, 39);

                        InvoiceGridRow(table, new[]
                        {
                            "VIP No.", "Reference No.", "Sales Person", "Order Date", "Required Date", "Terms",
                        }, bold: true, fontSize: 8.5f, centered: true);

                        InvoiceGridRow(table, new[]
                        {
                            report.VipCode ?? string.Empty,
                            report.RefNumber ?? string.Empty,
                            report.SalesPerson ?? string.Empty,
                            FormatDate(report.DateOfEntry),
                            report.RequiredDate is { } required ? FormatDate(required) : string.Empty,
                            "C.O.D.",
                        }, centered: true);
                    });

                    // Line items.
                    column.Item()
                    .PaddingTop(20)
                    .BorderTop(0.75f)
                    .BorderColor(Colors.Black)
                    .Table(table =>
                    {
                        InvoiceColumns(table, 61, 25, 79, 35, 186, 33, 55, 52);
                        InvoiceGridRow(table, new[]
                        {
                            "Line No.", "Qty", "SKU Code", "Type", "Description",
                            "Tax", "Unit Price", "Amount",
                        }, bold: true, fontSize: 8.5f, leftBorder: true);
                        foreach (var line in report.Lines)
                        {
                            InvoiceGridRow(table, new[]
                            {
                                line.RowNo.ToString("0.0"),
                                line.Qty.ToString(),
                                line.Sku,
                                string.Empty,
                                line.Description ?? string.Empty,
                                line.TaxCode ?? string.Empty,
                                InvoiceMoney(line.UnitPrice),
                                InvoiceMoney(line.Amount),
                            }, boxed: false, rightAlignLastTwo: true);
                        }
                    });

                    // Payment details and totals.
                    column.Item().PaddingTop(22).Row(row =>
                    {
                        row.RelativeItem().PaddingLeft(4).Border(1).BorderColor(Colors.Black)
                            .Padding(6).Column(payment =>
                            {
                                payment.Item().AlignCenter().Text("THIS PAYMENT DETAILS")
                                    .Bold().FontSize(12);
                                payment.Item().PaddingTop(5).Row(head =>
                                {
                                    head.RelativeItem();
                                    head.ConstantItem(50).AlignRight().Text("Exchange").Bold().FontSize(8);
                                    head.ConstantItem(72).AlignRight().Text("Canadian").Bold().FontSize(8);
                                });
                                payment.Item().Row(head =>
                                {
                                    head.ConstantItem(70).Text("Type").Bold().FontSize(8);
                                    head.ConstantItem(110).Text("CardNumber/Authorization")
                                        .Bold().FontSize(8);
                                    head.RelativeItem().AlignRight().Text("Tender").Bold().FontSize(8);
                                    head.ConstantItem(35).AlignRight().Text("Rate").Bold().FontSize(8);
                                    head.ConstantItem(70).AlignRight().Text("Amounts").Bold().FontSize(8);
                                });
                                payment.Item().BorderBottom(1).BorderColor(Colors.Black).Height(1);
                                foreach (var tender in report.Payments)
                                {
                                    payment.Item().PaddingTop(3).Row(line =>
                                    {
                                        line.ConstantItem(70).Text(tender.Type).FontSize(9.5f);
                                        line.ConstantItem(100)
                                            .Text(tender.CardAuthorization ?? string.Empty).FontSize(9.5f);
                                        line.RelativeItem().AlignRight()
                                            .Text(tender.AmountTender.ToString("0.00")).FontSize(9.5f);
                                        line.ConstantItem(35).AlignRight()
                                            .Text(tender.ExchangeRate.ToString("0.00")).FontSize(9.5f);
                                        line.ConstantItem(70).AlignRight()
                                            .Text(tender.EqAmount.ToString("0.00")).FontSize(9.5f);
                                    });
                                }
                                payment.Item().PaddingTop(4).AlignRight().Width(70)
                                    .BorderBottom(1).BorderColor(Colors.Black);
                                payment.Item().PaddingTop(2).AlignRight().Width(70)
                                    .BorderBottom(1).BorderColor(Colors.Black);
                            });

                        row.ConstantItem(124).Table(table =>
                        {
                            InvoiceColumns(table, 68, 56);
                            InvoiceTotalRow(table, "Net Sales:", InvoiceMoney(report.NetSales),
                                topBorder: true);
                            InvoiceTotalRow(table, report.TaxALabel, InvoiceMoney(report.TaxAAmount));
                            if (report.TaxBLabel.Length > 0)
                                InvoiceTotalRow(table, report.TaxBLabel, InvoiceMoney(report.TaxBAmount));
                            InvoiceTotalRow(table, "Gross Sales:", InvoiceMoney(report.GrossSales));
                            InvoiceTotalRow(table, "Deposit:", InvoiceMoney(report.Deposit));
                            InvoiceTotalRow(table, "Balance:", InvoiceMoney(report.Balance));
                        });
                    });

                });

                // Anchored to the page bottom so its position never depends on
                // how many line items or payments the content area contains.
                page.Footer().Column(footer =>
                {
                    footer.Item().Text(
                        "30 DAYS WARRANTY ON CONTACT LENSES.  90 DAYS WARRANTY ON ALL OTHER "
                        + "PRESCRIPTION ITEMS.").FontSize(9.5f);
                    footer.Item().Text("NO CASH REFUNDS, EXCHANGES WITH RECEIPT ONLY.").FontSize(9.5f);
                    footer.Item().Row(notice =>
                    {
                        notice.RelativeItem().Text($"G.S.T. NO. {letterhead.GstNumber}").FontSize(9.5f);
                        notice.ConstantItem(130).AlignRight().Text(
                            $"{DateTime.Now:MMM dd, yyyy}  {DateTime.Now:hh:mm:ss}AM").FontSize(8);
                    });
                    footer.Item().LineHorizontal(1);
                    footer.Item().Column(identity =>
                    {
                        identity.Item().Text($"{letterhead.ShopName.ToUpperInvariant()}    "
                            + letterhead.LegalName.ToUpperInvariant()).Bold().FontSize(9.5f);
                        identity.Item().PaddingTop(2).Text(letterhead.Address).FontSize(9.5f);
                        identity.Item().Text($"Phone: {letterhead.Phone}       Fax: {letterhead.Fax}")
                            .FontSize(9.5f);
                    });
                });
            });
        })
        .WithMetadata(new DocumentMetadata
        {
            Title = $"Order {report.TxNumber}",
            Author = "xOpti",
            Subject = "Order",
            Creator = "xOpti Reporting",
            Producer = "QuestPDF",
            CreationDate = DateTime.UtcNow,
        })
        .GeneratePdf();

        return new RenderedDocument(pdf, "application/pdf", $"{report.TxNumber}-order.pdf");
    }

    public RenderedDocument RenderPrescriptionReport(
        PrescriptionReportDto report, ReportLetterheadDto letterhead)
    {
        _ = new QuestPdfDocumentRenderer(options);

        var pages = report.Pages.Count == 0
            ? new[] { new RxPrescriptionPage(string.Empty, RxPrescriptionTable.Empty, RxPrescriptionTable.Empty) }
            : report.Pages;

        var pdf = Document.Create(container =>
        {
            foreach (var entry in pages)
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.Letter);
                    page.MarginLeft(64f);
                    page.MarginRight(64f);
                    page.MarginTop(57f);
                    page.MarginBottom(40f);
                    page.DefaultTextStyle(style => style.FontFamily(ReportFontFamily).FontSize(8.5f));

                    page.Content().Column(column =>
                    {
                        // Shop letterhead.
                        column.Item().Row(row =>
                        {
                            row.ConstantItem(100).Column(logo =>
                            {
                                logo.Item().Width(60).Height(56).Image(OpticalCentreLogo);
                                logo.Item().Width(60).AlignRight().PaddingRight(2).Text("TM").FontSize(6);
                            });
                            row.RelativeItem().Column(header =>
                            {
                                header.Item().AlignCenter()
                                    .Text(letterhead.ShopName.ToUpperInvariant()).Bold().FontSize(14.5f);
                                header.Item().AlignCenter()
                                    .Text(letterhead.LegalName.ToUpperInvariant()).FontSize(10);
                                header.Item().AlignCenter().Text(letterhead.Address).FontSize(10);
                                header.Item().AlignCenter()
                                    .Text($"Phone: {letterhead.Phone}       Fax: {letterhead.Fax}").FontSize(10);
                                header.Item().AlignCenter()
                                    .Text($"G.S.T. NO. {letterhead.GstNumber}").FontSize(10);
                            });
                        });

                        column.Item().PaddingTop(19).AlignCenter()
                            .Text($"The Optical Centre, Robson - Customer's Prescription")
                            .Bold().FontSize(14.5f);

                        column.Item().PaddingTop(13).Row(row =>
                        {
                            row.RelativeItem().Column(party =>
                            {
                                party.Item().Text(report.LastName).FontSize(10);
                                party.Item().LineHorizontal(0.75f);
                                party.Item().Text("LAST").Bold().FontSize(10);
                            });
                            row.RelativeItem().Column(party =>
                            {
                                party.Item().Text(report.FirstName).FontSize(10);
                                party.Item().LineHorizontal(0.75f);
                                party.Item().Text("FIRST").Bold().FontSize(10);
                            });
                            row.RelativeItem().Column(party =>
                            {
                                party.Item().Text(report.HomePhone ?? string.Empty).FontSize(10);
                                party.Item().LineHorizontal(0.75f);
                                party.Item().Text("HOME PHONE").Bold().FontSize(10);
                            });
                        });

                        column.Item().PaddingTop(6).Row(row =>
                        {
                            row.ConstantItem(90).Text("Reference No.:").Bold().FontSize(10);
                            row.RelativeItem().Text(entry.ReferenceText).FontSize(10);
                        });

                        column.Item().PaddingTop(4).Text("I. Lens").Bold().FontSize(10);
                        RxEyeTable(column, entry.Lens, includeStyle: true);

                        column.Item().PaddingTop(4).Text("II. Contact/Disposal Lens").Bold().FontSize(10);
                        RxContactTable(column, entry.Contact);

                        column.Item().PaddingTop(4).Column(notes =>
                        {
                            foreach (var label in new[]
                            {
                                "History:", "Medications:", "Allergies:", "Reason for fitting:",
                                "Evaluation and diagnosis:", "Vision test with spectacles:",
                            })
                            {
                                notes.Item().Row(note =>
                                {
                                    note.ConstantItem(170).Text(label).FontSize(8.5f);
                                    note.RelativeItem().BorderBottom(0.5f).BorderColor(Colors.Black);
                                });
                            }
                        });

                        column.Item().PaddingTop(16).Text("Latest prescription details as per our record:")
                            .Bold().FontSize(11);

                        column.Item().PaddingTop(6).Text(
                            "I. Lens" + RxIssue(report.LatestLens)).Bold().FontSize(10);
                        RxEyeTable(column, report.LatestLens, includeStyle: false);

                        column.Item().PaddingTop(6).Text(
                            "II. Contact/Disposal Lens" + RxIssue(report.LatestContact))
                            .Bold().FontSize(10);
                        RxContactTable(column, report.LatestContact);
                    });
                });
            }
        })
        .WithMetadata(new DocumentMetadata
        {
            Title = $"Prescription customer {report.CustomerId}",
            Author = "xOpti",
            Subject = "Customer's Prescription",
            Creator = "xOpti Reporting",
            Producer = "QuestPDF",
            CreationDate = DateTime.UtcNow,
        })
        .GeneratePdf();

        return new RenderedDocument(pdf, "application/pdf", $"customer-{report.CustomerId}-prescription.pdf");
    }

    private static string RxIssue(RxPrescriptionTable table)
    {
        var text = string.Empty;
        if (!string.IsNullOrWhiteSpace(table.IssuedBy)) text += " - issued by " + table.IssuedBy;
        if (table.IssuedOn is { } date) text += " dated " + date.ToString("MMM dd, yyyy");
        return text;
    }

    private static void RxTable(
        ColumnDescriptor column, float[] widths, IReadOnlyList<IReadOnlyList<string>> rows)
    {
        column.Item().Table(table =>
        {
            table.ColumnsDefinition(columns =>
            {
                foreach (var width in widths) columns.ConstantColumn(width);
            });
            for (var rowIndex = 0; rowIndex < rows.Count; rowIndex++)
            {
                for (var index = 0; index < rows[rowIndex].Count; index++)
                {
                    var cell = table.Cell().Border(0.75f).BorderColor(Colors.Black)
                        .PaddingHorizontal(3).PaddingVertical(3);
                    if (rowIndex == 0) cell = cell.AlignCenter();
                    else if (index > 0) cell = cell.AlignRight();
                    cell.Text(rows[rowIndex][index]).FontSize(9);
                }
            }
        });
    }

    private static void RxEyeTable(ColumnDescriptor column, RxPrescriptionTable table, bool includeStyle)
    {
        RxTable(column, new float[] { 30, 45, 54, 42, 44, 48, 40, 47, 42 },
        [
            ["Rx", "Sphere", "Cylinder", "Axis", "PD Dist", "PD Near", "Prism", "Add", "Pupil"],
            ["R", table.Right.Sphere ?? "", table.Right.Cylinder ?? "", table.Right.Axis ?? "",
                table.Right.PdDist ?? "", table.Right.PdNear ?? "", table.Right.Prism ?? "",
                table.Right.Add ?? "", table.Right.Pupil ?? ""],
            ["L", table.Left.Sphere ?? "", table.Left.Cylinder ?? "", table.Left.Axis ?? "",
                table.Left.PdDist ?? "", table.Left.PdNear ?? "", table.Left.Prism ?? "",
                table.Left.Add ?? "", table.Left.Pupil ?? ""],
        ]);
        if (includeStyle)
        {
            // The legacy sheet merges the Sphere/Cylinder/Axis columns into one
            // wide "Lens Style" cell on both the heading and R/L rows.
            column.Item().Table(styleTable =>
            {
                styleTable.ColumnsDefinition(columns =>
                {
                    foreach (var width in new float[] { 30, 45, 54, 42, 44, 48, 40, 47, 42 })
                        columns.ConstantColumn(width);
                });
                RxStyleCell(styleTable.Cell(), string.Empty, center: true);
                RxStyleCell(styleTable.Cell().ColumnSpan(3), "Lens Style", center: true);
                RxStyleCell(styleTable.Cell(), "Seg HT", center: true);
                RxStyleCell(styleTable.Cell(), "OC", center: true);
                RxStyleCell(styleTable.Cell(), "Base", center: true);
                RxStyleCell(styleTable.Cell(), "VD", center: true);
                RxStyleCell(styleTable.Cell(), string.Empty, center: true);

                RxStyleCell(styleTable.Cell(), "R");
                RxStyleCell(styleTable.Cell().ColumnSpan(3), table.Right.Style ?? string.Empty);
                RxStyleCell(styleTable.Cell(), table.Right.SegHt ?? string.Empty, right: true);
                RxStyleCell(styleTable.Cell(), table.Right.Oc ?? string.Empty, right: true);
                RxStyleCell(styleTable.Cell(), table.Right.Base ?? string.Empty, right: true);
                RxStyleCell(styleTable.Cell(), table.Right.Vd ?? string.Empty, right: true);
                RxStyleCell(styleTable.Cell(), string.Empty);

                RxStyleCell(styleTable.Cell(), "L");
                RxStyleCell(styleTable.Cell().ColumnSpan(3), table.Left.Style ?? string.Empty);
                RxStyleCell(styleTable.Cell(), table.Left.SegHt ?? string.Empty, right: true);
                RxStyleCell(styleTable.Cell(), table.Left.Oc ?? string.Empty, right: true);
                RxStyleCell(styleTable.Cell(), table.Left.Base ?? string.Empty, right: true);
                RxStyleCell(styleTable.Cell(), table.Left.Vd ?? string.Empty, right: true);
                RxStyleCell(styleTable.Cell(), string.Empty);
            });
        }
    }

    private static void RxStyleCell(IContainer container, string text,
        bool center = false, bool right = false)
    {
        var cell = container.Border(0.75f).BorderColor(Colors.Black)
            .PaddingHorizontal(3).PaddingVertical(3);
        if (center) cell = cell.AlignCenter();
        else if (right) cell = cell.AlignRight();
        cell.Text(text).FontSize(9);
    }

    private static void RxContactTable(ColumnDescriptor column, RxPrescriptionTable table) =>
        RxTable(column, new float[] { 30, 50, 55, 38, 70, 70, 60, 60, 50 },
        [
            ["Rx", "Sphere", "Cylinder", "Axis", "K-ReadingV", "K-ReadingH", "Palp Apert.",
                "Corn Dia.", "Pupil"],
            ["R", table.Right.Sphere ?? "", table.Right.Cylinder ?? "", table.Right.Axis ?? "",
                table.Right.KReadingV ?? "", table.Right.KReadingH ?? "", table.Right.Palp ?? "",
                table.Right.CornDia ?? "", table.Right.Pupil ?? ""],
            ["L", table.Left.Sphere ?? "", table.Left.Cylinder ?? "", table.Left.Axis ?? "",
                table.Left.KReadingV ?? "", table.Left.KReadingH ?? "", table.Left.Palp ?? "",
                table.Left.CornDia ?? "", table.Left.Pupil ?? ""],
        ]);

    public RenderedDocument RenderStockAdjustment(StockAdjustmentReport report)
    {
        _ = new QuestPdfDocumentRenderer(options);

        var now = DateTime.Now;
        var amPm = now.Hour < 12 ? "AM" : "PM";

        var pdf = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.Letter);
                page.MarginLeft(54f);
                page.MarginRight(66f);
                page.MarginTop(50f);
                page.MarginBottom(40f);
                page.DefaultTextStyle(style => style.FontFamily(ReportFontFamily).FontSize(9));

                page.Header().Column(header =>
                {
                    header.Item().Row(row =>
                    {
                        row.RelativeItem().Text("Rpt: Stock Adjustment");
                        row.RelativeItem().AlignRight().Text(text =>
                        {
                            text.Span($"Printed on: {now:MMM dd, yyyy}  {now:hh:mm} {amPm}");
                            text.Span("        Page : ");
                            text.CurrentPageNumber();
                        });
                    });

                    header.Item().PaddingTop(9).Text(text =>
                    {
                        text.Span("The Optical Centre, Richmond - Stock Adjustment")
                            .Bold().FontSize(11);
                        if (!string.IsNullOrWhiteSpace(report.StatusText))
                        {
                            text.Span($"    Status: {report.StatusText}").Bold().FontSize(11);
                        }
                    });

                    header.Item().PaddingTop(21).Table(table =>
                    {
                        table.ColumnsDefinition(columns =>
                        {
                            columns.ConstantColumn(90);
                            columns.ConstantColumn(36);
                            columns.ConstantColumn(72);
                            columns.RelativeColumn();
                            columns.ConstantColumn(55);
                            columns.ConstantColumn(50);
                        });
                        StockAdjustmentRow(table,
                            "Adjustment", "Staff", "Reference", string.Empty, string.Empty, string.Empty);
                        StockAdjustmentRow(table,
                            "Number", "Code", "Number", "Particulars", "Quantity", "Amount");
                    });
                });

                page.Content().Column(column =>
                {
                    column.Item().PreventPageBreak().Column(block =>
                    {
                        block.Item().PaddingTop(3).Text(
                            report.DateOfEntry.ToString("MMM dd, yyyy"));

                        block.Item().PaddingTop(7).Table(table =>
                        {
                            table.ColumnsDefinition(columns =>
                            {
                                columns.ConstantColumn(90);
                                columns.ConstantColumn(36);
                                columns.ConstantColumn(72);
                                columns.RelativeColumn();
                                columns.ConstantColumn(55);
                                columns.ConstantColumn(50);
                            });
                            StockAdjustmentRow(table,
                                report.TxNumber, report.StaffCode ?? string.Empty,
                                report.RefNumber ?? string.Empty,
                                report.Particulars ?? string.Empty,
                                string.Empty, string.Empty);
                        });
                    });

                    foreach (var line in report.Lines)
                    {
                        column.Item().Row(row =>
                        {
                            row.ConstantItem(48);
                            row.RelativeItem().Text(line.Description);
                            row.ConstantItem(9);
                            row.ConstantItem(55).AlignRight().Text(line.Qty.ToString());
                            row.ConstantItem(50).AlignRight()
                                .Text(StockAdjustmentMoney(line.Amount));
                        });
                    }

                    column.Item().PreventPageBreak().Column(totals =>
                    {
                        totals.Item().PaddingTop(4).PaddingLeft(300).LineHorizontal(0.75f);

                        totals.Item().PaddingTop(3).Row(row =>
                        {
                            row.RelativeItem();
                            row.ConstantItem(117).AlignRight()
                                .Text(report.DateOfEntry.ToString("MMM dd, yyyy"));
                            row.ConstantItem(55).AlignRight().Text(report.TotalQty.ToString());
                            row.ConstantItem(50).AlignRight()
                                .Text(StockAdjustmentMoney(report.TotalAmount));
                        });

                        totals.Item().PaddingTop(4).PaddingLeft(300).LineHorizontal(0.75f);

                        totals.Item().PaddingTop(9).Row(row =>
                        {
                            row.RelativeItem();
                            row.ConstantItem(117).AlignRight().Text("Grand Total:");
                            row.ConstantItem(55).AlignRight().Text(report.TotalQty.ToString());
                            row.ConstantItem(50).AlignRight()
                                .Text(StockAdjustmentMoney(report.TotalAmount));
                        });

                        totals.Item().PaddingTop(4).PaddingLeft(300).LineHorizontal(0.75f);
                        totals.Item().PaddingTop(2.5f).PaddingLeft(300).LineHorizontal(0.75f);
                    });
                });
            });
        })
        .WithMetadata(new DocumentMetadata
        {
            Title = $"Stock adjustment {report.TxNumber}",
            Author = "xOpti",
            Subject = "Stock Adjustment",
            Creator = "xOpti Reporting",
            Producer = "QuestPDF",
            CreationDate = DateTime.UtcNow,
        })
        .GeneratePdf();

        return new RenderedDocument(pdf, "application/pdf", $"{report.TxNumber}-stock-adjustment.pdf");
    }

    public RenderedDocument RenderStockReceived(StockReceivedReport report)
    {
        _ = new QuestPdfDocumentRenderer(options);

        var now = DateTime.Now;
        var amPm = now.Hour < 12 ? "AM" : "PM";
        var headerColor = Color.FromARGB(255, 192, 192, 192);

        var pdf = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.Letter.Landscape());
                page.MarginLeft(18f);
                page.MarginRight(18f);
                page.MarginTop(54f);
                page.MarginBottom(30f);
                page.DefaultTextStyle(style => style.FontFamily(ReportFontFamily).FontSize(9));

                page.Header().Column(header =>
                {
                    header.Item().Row(row =>
                    {
                        row.RelativeItem().Text(text => text.Span("Rpt: Stock Received").Bold());
                        row.RelativeItem().AlignRight().Text(text =>
                        {
                            text.Span($"Printed on: {now:MMM dd, yyyy}  {now:hh:mm} {amPm}").Bold();
                            text.Span("       Page : ").Bold();
                            text.CurrentPageNumber();
                        });
                    });

                    header.Item().PaddingTop(7).Text(text =>
                    {
                        text.Span("The Optical Centre, Richmond - Stock Received Journal")
                            .Bold().FontSize(11);
                        if (!string.IsNullOrWhiteSpace(report.StatusText))
                        {
                            text.Span($"    Status: {report.StatusText}").Bold().FontSize(11);
                        }
                    });

                    header.Item().PaddingTop(37).Table(table =>
                    {
                        StockReceivedColumns(table);
                        StockReceivedHeaderCell(table, "Received", "Number");
                        StockReceivedHeaderCell(table, "Staff", "Code");
                        StockReceivedHeaderCell(table, "Invoice", "Number");
                        StockReceivedHeaderCell(table, "Purchase", "Number");
                        StockReceivedHeaderCell(table, string.Empty, "Supplier");
                        StockReceivedHeaderCell(table, string.Empty, "Qty");
                        StockReceivedHeaderCell(table, "Unit", "LSP");
                        StockReceivedHeaderCell(table, "Unit", "Cost");
                        StockReceivedHeaderCell(table, "Net", "Purchase", 0, true);
                        StockReceivedHeaderCell(table, "All", "Tax", 0, true);
                        StockReceivedHeaderCell(table, string.Empty, "Frieght", 0, true);
                        StockReceivedHeaderCell(table, "Gross", "Purchase", 0, true);
                    });
                });

                page.Content().Column(column =>
                {
                    column.Item().PreventPageBreak().Column(block =>
                    {
                        block.Item().PaddingTop(4).Row(row =>
                        {
                            row.ConstantItem(75).Border(0.75f).BorderColor(Colors.Black)
                                .AlignMiddle().AlignCenter()
                                .Text(text => text.Span(
                                    report.DateOfEntry.ToString("MMM dd, yyyy")).Bold());
                        });

                        block.Item().PaddingTop(6).Table(table =>
                        {
                            StockReceivedColumns(table);
                            StockReceivedDataCell(table, report.TxNumber, false);
                            StockReceivedDataCell(table, report.StaffCode ?? string.Empty, false);
                            StockReceivedDataCell(table, report.InvoiceNumber ?? string.Empty, false);
                            StockReceivedDataCell(table, report.PurchaseNumber ?? string.Empty, false);
                            StockReceivedDataCell(table, report.SupplierName ?? string.Empty, false, 8);
                            StockReceivedDataCell(table, string.Empty, true);
                            StockReceivedDataCell(table, string.Empty, true);
                            StockReceivedDataCell(table, string.Empty, true);
                            StockReceivedDataCell(table, StockReceivedMoney(report.NetPurchase), true);
                            StockReceivedDataCell(table, StockReceivedMoney(report.AllTax), true);
                            StockReceivedDataCell(table, StockReceivedMoney(report.Freight), true);
                            StockReceivedDataCell(table, StockReceivedMoney(report.GrossPurchase), true);
                        });
                    });

                    column.Item().PaddingTop(2);

                    foreach (var line in report.Lines)
                    {
                        column.Item().Row(row =>
                        {
                            row.ConstantItem(382).Text(line.Description);
                            row.ConstantItem(25).AlignRight().PaddingRight(8).Text(line.Qty.ToString());
                            row.ConstantItem(47).AlignRight().PaddingRight(4)
                                .Text(StockReceivedMoney(line.UnitLsp));
                            row.ConstantItem(53).AlignRight().PaddingRight(3)
                                .Text(StockReceivedMoney(line.UnitCost));
                            row.RelativeItem();
                        });
                    }

                    column.Item().PaddingTop(9).PreventPageBreak().Column(totals =>
                    {
                        totals.Item().Row(row =>
                        {
                            row.ConstantItem(248);
                            StockReceivedBox(row, 75, report.DateOfEntry.ToString("MMM dd, yyyy"), false);
                            row.ConstantItem(31);
                            StockReceivedBox(row, 52, report.TotalQty.ToString(), true, 7);
                            row.ConstantItem(98);
                            StockReceivedBox(row, 76,
                                StockReceivedMoney(report.NetPurchase), true);
                            row.ConstantItem(2);
                            StockReceivedBox(row, 52,
                                StockReceivedMoney(report.AllTax, true), true, 7);
                            row.ConstantItem(2);
                            StockReceivedBox(row, 58,
                                StockReceivedMoney(report.Freight, true), true, 7);
                            row.ConstantItem(8);
                            StockReceivedBox(row, 54,
                                StockReceivedMoney(report.GrossPurchase, true), true);
                        });
                        totals.Item().PaddingTop(3).PaddingLeft(330).LineHorizontal(3.5f);

                        totals.Item().PaddingTop(9).Row(row =>
                        {
                            row.ConstantItem(246);
                            row.ConstantItem(57).AlignRight().Text(text => text.Span("Grand Total:").Bold());
                            row.ConstantItem(49);
                            row.ConstantItem(52).AlignRight().PaddingRight(5).Text(text => text.Span(report.TotalQty.ToString()).Bold());
                            row.ConstantItem(98);
                            row.ConstantItem(76).AlignRight()
                                .Text(text => text.Span(StockReceivedMoney(report.NetPurchase)).Bold());
                            row.ConstantItem(2);
                            row.ConstantItem(52).AlignRight().PaddingRight(3)
                                .Text(text => text.Span(StockReceivedMoney(report.AllTax, true)).Bold());
                            row.ConstantItem(2);
                            row.ConstantItem(58).AlignRight().PaddingRight(3)
                                .Text(text => text.Span(StockReceivedMoney(report.Freight, true)).Bold());
                            row.ConstantItem(8);
                            row.ConstantItem(54).AlignRight()
                                .Text(text => text.Span(StockReceivedMoney(report.GrossPurchase, true)).Bold());
                        });
                        totals.Item().PaddingTop(3).PaddingLeft(330).LineHorizontal(3.5f);
                    });
                });
            });
        })
        .WithMetadata(new DocumentMetadata
        {
            Title = $"Stock received {report.TxNumber}",
            Author = "xOpti",
            Subject = "Stock Received",
            Creator = "xOpti Reporting",
            Producer = "QuestPDF",
            CreationDate = DateTime.UtcNow,
        })
        .GeneratePdf();

        return new RenderedDocument(pdf, "application/pdf", $"{report.TxNumber}-stock-received.pdf");
    }

    public RenderedDocument RenderStockRejected(StockRejectedReport report)
    {
        _ = new QuestPdfDocumentRenderer(options);

        var now = DateTime.Now;
        var amPm = now.Hour < 12 ? "AM" : "PM";

        var pdf = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.Letter.Landscape());
                page.MarginLeft(18f);
                page.MarginRight(18f);
                page.MarginTop(54f);
                page.MarginBottom(30f);
                page.DefaultTextStyle(style => style.FontFamily(ReportFontFamily).FontSize(10));

                page.Header().Column(header =>
                {
                    header.Item().Row(row =>
                    {
                        row.RelativeItem().Text(text => text.Span("Rpt: Stock Rejected").Bold());
                        row.RelativeItem().AlignRight().Text(text =>
                        {
                            text.Span($"Printed on: {now:MMM dd, yyyy}  {now:hh:mm} {amPm}").Bold();
                            text.Span("       Page : ").Bold();
                            text.CurrentPageNumber();
                        });
                    });

                    header.Item().PaddingTop(7).Text(text =>
                    {
                        text.Span("The Optical Centre, Robson - Stock Rejected Journal")
                            .Bold().FontSize(11);
                        if (!string.IsNullOrWhiteSpace(report.StatusText))
                        {
                            text.Span($"    Status: {report.StatusText}").Bold().FontSize(11);
                        }
                    });

                    header.Item().PaddingTop(29).Table(table =>
                    {
                        StockRejectedColumns(table);
                        StockRejectedHeaderCell(table, "Reject", "Number");
                        StockRejectedHeaderCell(table, "Staff", "Code");
                        StockRejectedHeaderCell(table, "Purchase", "Number");
                        StockRejectedHeaderCell(table, string.Empty, "Supplier");
                        StockRejectedHeaderCell(table, string.Empty, string.Empty);
                        StockRejectedHeaderCell(table, string.Empty, "SKU Brief Note");
                        StockRejectedHeaderCell(table, string.Empty, "Quantity");
                        StockRejectedHeaderCell(table, "Unit", "Cost", false, 0, 26);
                        StockRejectedHeaderCell(table, "Net", "Amounts", true);
                        StockRejectedHeaderCell(table, string.Empty, "GST", true, 1);
                        StockRejectedHeaderCell(table, string.Empty, "PST", true);
                        StockRejectedHeaderCell(table, "Gross", "Amounts", true);
                    });
                });

                page.Content().Column(column =>
                {
                    column.Item().PaddingTop(2).Row(row =>
                    {
                        row.ConstantItem(3);
                        row.ConstantItem(72).Border(0.75f).BorderColor(Colors.Black)
                            .AlignMiddle()
                            .Text(text => text.Span(
                                report.DateOfEntry.ToString("MMM dd, yyyy")).Bold());
                    });

                    column.Item().PaddingTop(4);

                    foreach (var line in report.Lines)
                    {
                        column.Item().PaddingBottom(1).BorderBottom(0.75f).BorderColor(Colors.Black).Row(row =>
                        {
                            row.ConstantItem(60).Text(report.TxNumber);
                            row.ConstantItem(37).Text(report.StaffCode ?? string.Empty);
                            row.ConstantItem(66).Text(report.PurchaseNumber ?? string.Empty);
                            row.ConstantItem(65).Text(report.SupplierName ?? string.Empty);
                            row.ConstantItem(44);
                            row.ConstantItem(162).Text(line.Description);
                            row.ConstantItem(41).AlignRight().PaddingRight(4)
                                .Text(line.Qty.ToString());
                            row.ConstantItem(50).AlignRight().PaddingRight(4)
                                .Text(StockRejectedMoney(line.UnitCost));
                            row.ConstantItem(51).AlignRight()
                                .Text(StockRejectedMoney(line.NetAmount));
                            row.ConstantItem(61).AlignRight().PaddingRight(4)
                                .Text(StockRejectedMoney(line.Gst, true));
                            row.ConstantItem(54).AlignRight().PaddingRight(4)
                                .Text(StockRejectedMoney(line.Pst, true));
                            row.ConstantItem(65).AlignRight()
                                .Text(StockRejectedGross(line.GrossAmount));
                        });
                    }

                    column.Item().PaddingTop(3).PreventPageBreak().Column(totals =>
                    {
                        totals.Item().Row(row =>
                        {
                            row.ConstantItem(329);
                            StockRejectedBox(row, 71, report.DateOfEntry.ToString("MMM dd, yyyy"));
                            row.ConstantItem(20);
                            StockRejectedBox(row, 51, report.TotalQty.ToString());
                            row.ConstantItem(51);
                            StockRejectedBox(row, 54, StockRejectedMoney(report.TotalNet));
                            row.ConstantItem(10.6f);
                            StockRejectedBox(row, 49.4f, StockRejectedMoney(report.TotalGst, true), 3);
                            row.ConstantItem(6);
                            StockRejectedBox(row, 48, StockRejectedMoney(report.TotalPst, true), 3);
                            row.ConstantItem(6);
                            StockRejectedBox(row, 60, StockRejectedGross(report.TotalGross), 3);
                        });
                        totals.Item().PaddingTop(3).PaddingLeft(330).LineHorizontal(3.5f);

                        totals.Item().PaddingTop(9).Row(row =>
                        {
                            row.ConstantItem(334);
                            row.ConstantItem(62).AlignRight()
                                .Text(text => text.Span("Grand Total:").Bold());
                            row.ConstantItem(24);
                            row.ConstantItem(51).AlignRight()
                                .Text(text => text.Span(report.TotalQty.ToString()).Bold());
                            row.ConstantItem(51);
                            row.ConstantItem(54).AlignRight()
                                .Text(text => text.Span(StockRejectedMoney(report.TotalNet)).Bold());
                            row.ConstantItem(10.6f);
                            row.ConstantItem(49.4f).AlignRight().PaddingRight(3)
                                .Text(text => text.Span(StockRejectedMoney(report.TotalGst, true)).Bold());
                            row.ConstantItem(6);
                            row.ConstantItem(48).AlignRight().PaddingRight(3)
                                .Text(text => text.Span(StockRejectedMoney(report.TotalPst, true)).Bold());
                            row.ConstantItem(6);
                            row.ConstantItem(60).AlignRight()
                                .Text(text => text.Span(StockRejectedGross(report.TotalGross)).Bold());
                        });
                        totals.Item().PaddingTop(3).PaddingLeft(330).LineHorizontal(3.5f);
                    });
                });
            });
        })
        .WithMetadata(new DocumentMetadata
        {
            Title = $"Stock rejected {report.TxNumber}",
            Author = "xOpti",
            Subject = "Stock Rejected",
            Creator = "xOpti Reporting",
            Producer = "QuestPDF",
            CreationDate = DateTime.UtcNow,
        })
        .GeneratePdf();

        return new RenderedDocument(pdf, "application/pdf", $"{report.TxNumber}-stock-rejected.pdf");
    }

    private static void StockRejectedColumns(TableDescriptor table)
    {
        table.ColumnsDefinition(columns =>
        {
            columns.ConstantColumn(60);
            columns.ConstantColumn(37);
            columns.ConstantColumn(66);
            columns.ConstantColumn(65);
            columns.ConstantColumn(44);
            columns.ConstantColumn(162);
            columns.ConstantColumn(41);
            columns.ConstantColumn(50);
            columns.ConstantColumn(51);
            columns.ConstantColumn(61);
            columns.ConstantColumn(54);
            columns.ConstantColumn(65);
        });
    }

    private static void StockRejectedHeaderCell(
        TableDescriptor table, string first, string second,
        bool right = false, float rightPadding = 0, float leftPadding = 0)
    {
        IContainer cell = table.Cell()
            .Background(Color.FromARGB(255, 192, 192, 192)).PaddingVertical(3);
        if (leftPadding > 0) cell = cell.PaddingLeft(leftPadding);
        if (right || rightPadding > 0) cell = cell.PaddingRight(rightPadding);
        if (right) cell = cell.AlignRight();
        cell.Text(text => text.Span(
            second.Length > 0 ? first + "\n" + second : first).Bold().FontSize(10));
    }

    private static void StockRejectedBox(
        RowDescriptor row, float width, string value, float rightPadding = 0)
    {
        row.ConstantItem(width)
            .BorderTop(0.75f).BorderLeft(0.75f).BorderBottom(1f).BorderRight(1f)
            .BorderColor(Colors.Black).PaddingRight(rightPadding).PaddingVertical(1)
            .AlignRight().Text(text => text.Span(value).Bold());
    }

    private static string StockRejectedMoney(decimal value, bool currency = false) =>
        (currency && value >= 0 ? "$" : string.Empty)
        + value.ToString("#,##0.00", System.Globalization.CultureInfo.InvariantCulture);

    private static string StockRejectedGross(decimal value) =>
        value < 0
            ? $"(${Math.Abs(value):#,##0.00})"
            : $"${value:#,##0.00}";

    private static void StockReceivedColumns(TableDescriptor table)
    {
        table.ColumnsDefinition(columns =>
        {
            columns.ConstantColumn(95);
            columns.ConstantColumn(37);
            columns.ConstantColumn(72);
            columns.ConstantColumn(78);
            columns.ConstantColumn(104);
            columns.ConstantColumn(45);
            columns.ConstantColumn(54);
            columns.ConstantColumn(49);
            columns.ConstantColumn(42);
            columns.ConstantColumn(55);
            columns.ConstantColumn(60);
            columns.ConstantColumn(65);
        });
    }

    private static void StockReceivedHeaderCell(
        TableDescriptor table, string first, string second,
        float rightPadding = 0, bool right = false)
    {
        IContainer cell = table.Cell()
            .Background(Color.FromARGB(255, 192, 192, 192)).PaddingVertical(3);
        if (rightPadding > 0 || right) cell = cell.PaddingRight(rightPadding).AlignRight();
        cell.Text(text => text.Span(
            second.Length > 0 ? first + "\n" + second : first).Bold().FontSize(9));
    }

    private static void StockReceivedDataCell(
        TableDescriptor table, string value, bool right, float size = 9, float rightPadding = 0)
    {
        IContainer cell = table.Cell();
        if (rightPadding > 0) cell = cell.PaddingRight(rightPadding);
        if (right) cell = cell.AlignRight();
        cell.Text(text => text.Span(value).Bold().FontSize(size));
    }

    private static void StockReceivedBox(
        RowDescriptor row, float width, string value, bool right, float rightPadding = 3)
    {
        IContainer cell = row.ConstantItem(width)
            .BorderTop(0.75f).BorderLeft(0.75f).BorderBottom(1f).BorderRight(1f)
            .BorderColor(Colors.Black).PaddingLeft(3).PaddingRight(rightPadding)
            .PaddingVertical(1);
        if (right) cell = cell.AlignRight();
        cell.Text(text => text.Span(value).Bold());
    }

    private static string StockReceivedMoney(decimal value, bool currency = false) =>
        (currency ? "$" : string.Empty)
        + value.ToString("#,##0.00", System.Globalization.CultureInfo.InvariantCulture);

    private static void StockAdjustmentRow(TableDescriptor table,
        string first, string second, string third, string fourth, string fifth, string sixth)
    {
        table.Cell().Text(first);
        table.Cell().Text(second);
        table.Cell().Text(third);
        table.Cell().Text(fourth);
        table.Cell().AlignRight().Text(fifth);
        table.Cell().AlignRight().Text(sixth);
    }

    private static string StockAdjustmentMoney(decimal value) =>
        value.ToString("#,##0.00", System.Globalization.CultureInfo.InvariantCulture);

    public RenderedDocument RenderClaimReceiptReport(
        ClaimReceiptReport report, ReportLetterheadDto letterhead)
    {
        _ = new QuestPdfDocumentRenderer(options);

        var pdf = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.Letter);
                page.MarginLeft(54.8f);
                page.MarginRight(39.6f);
                page.MarginTop(57f);
                page.MarginBottom(45f);
                page.DefaultTextStyle(style => style.FontFamily(ReportFontFamily).FontSize(10f));

                page.Content().Column(column =>
                {
                    // Legacy reserves the left margin for the Chinese shop logo.
                    column.Item().Row(row =>
                    {
                        row.ConstantItem(75f).PaddingLeft(6f).PaddingTop(4f).Column(logo =>
                        {
                            logo.Item().Width(60f).Height(56f).Image(OpticalCentreLogo);
                            logo.Item().PaddingLeft(55f).Text("™").FontSize(8f);
                        });
                        row.RelativeItem().Column(header =>
                        {
                            header.Item().AlignCenter()
                                .Text(letterhead.ShopName.ToUpperInvariant()).Bold().FontSize(13f);
                            header.Item().PaddingTop(2).AlignCenter()
                                .Text(letterhead.LegalName.ToUpperInvariant()).FontSize(10f);
                            header.Item().PaddingTop(6).AlignCenter()
                                .Text(letterhead.Address).FontSize(10f);
                            header.Item().PaddingTop(2).Row(line =>
                            {
                                line.RelativeItem().AlignRight()
                                    .Text($"Phone: {letterhead.Phone}").FontSize(10f);
                                line.ConstantItem(40f);
                                line.RelativeItem().AlignLeft()
                                    .Text($"Fax: {letterhead.Fax}").FontSize(10f);
                            });
                            header.Item().PaddingTop(5).AlignCenter()
                                .Text($"G.S.T. No. {letterhead.GstNumber}").FontSize(10f);
                        });
                    });

                    column.Item().PaddingTop(11).AlignCenter()
                        .Text($"{letterhead.TitleName} - Optical Claims Receipt")
                        .Bold().FontSize(13f);

                    column.Item().PaddingTop(17).Text(
                        "This is to certify that our company has supplied the following "
                        + "optical products or services to:");

                    // The Crystal rule runs between the name and its LAST/FIRST
                    // caption, across the full width of the body.
                    column.Item().PaddingTop(31).Column(names =>
                    {
                        names.Item().Table(table =>
                        {
                            table.ColumnsDefinition(columns =>
                            {
                                columns.ConstantColumn(74f);
                                columns.ConstantColumn(80f);
                                columns.ConstantColumn(133.4f);
                                columns.ConstantColumn(60f);
                                columns.RelativeColumn();
                            });
                            table.Cell();
                            table.Cell().Text(report.LastName).FontSize(10f);
                            table.Cell();
                            table.Cell().Text(report.FirstName).FontSize(10f);
                            table.Cell();
                        });
                        names.Item().LineHorizontal(0.7f);
                        names.Item().PaddingTop(1).Table(table =>
                        {
                            table.ColumnsDefinition(columns =>
                            {
                                columns.ConstantColumn(74f);
                                columns.ConstantColumn(80f);
                                columns.ConstantColumn(133.4f);
                                columns.ConstantColumn(60f);
                                columns.RelativeColumn();
                            });
                            table.Cell();
                            table.Cell().Text("LAST").Bold().FontSize(10f);
                            table.Cell();
                            table.Cell().Text("FIRST").Bold().FontSize(10f);
                            table.Cell();
                        });
                    });

                    column.Item().PaddingTop(15).Text(
                        "who should be reimbursed to the extent of the coverage "
                        + "under their group health plan:");

                    column.Item().PaddingTop(14).AlignCenter()
                        .Text("DESCRIPTION OF MATERIAL AND/OR SERVICES SUPPLIED").FontSize(10f);

                    column.Item().PaddingTop(35).Row(row =>
                    {
                        row.RelativeItem().Text("ITEMS").Bold();
                        row.ConstantItem(100f).AlignRight().Text("PRICE").Bold();
                    });

                    foreach (var group in report.Classes)
                        ClaimReceiptItemRow(column, 14, group.Name, $"${group.Amount:0.00}");

                    ClaimReceiptItemRow(column, 13, "Other", string.Empty);

                    ClaimReceiptTotalRow(column, 40, "DISCOUNT", $"${report.Discount:0.00}");
                    ClaimReceiptTotalRow(column, 15, "TOTAL", $"${report.Total:0.00}");
                    ClaimReceiptTotalRow(column, 14, "DEPOSIT", $"{report.Deposit:0.00}");
                    ClaimReceiptTotalRow(column, 14, "BALANCE", $"${report.Total - report.Deposit:0.00}");

                    column.Item().PaddingTop(60).Text(
                        "INSURANCE COMPANY PLEASE NOTE: If we can be of any further "
                        + "assistance in supplying information required to process any "
                        + "claim, please call the above number.");

                    column.Item().PaddingTop(64).Column(footer =>
                    {
                        footer.Item().Row(row =>
                        {
                            row.ConstantItem(120f).Text("Date items supplied:");
                            row.ConstantItem(106f).Text(report.DateOfEntry.ToString("MMM dd, yyyy"));
                            // row.ConstantItem(12f);
                            row.ConstantItem(100f).Text(
                                string.IsNullOrWhiteSpace(report.StaffCode)
                                    ? $"({report.TxNumber})"
                                    : $"({report.TxNumber}/{report.StaffCode})");
                            row.RelativeItem();
                        });
                        // Single continuous rule that runs to the right edge.
                        footer.Item().PaddingTop(1).PaddingLeft(113).PaddingRight(2.4f)
                            .LineHorizontal(0.8f);
                        footer.Item().PaddingTop(4).PaddingRight(55).AlignRight()
                            .Text("Signature of dispensing optician");
                    });
                });
            });
        })
        .WithMetadata(new DocumentMetadata
        {
            Title = $"Claims receipt {report.TxNumber}",
            Author = "xOpti",
            Subject = "Optical Claims Receipt",
            Creator = "xOpti Reporting",
            Producer = "QuestPDF",
            CreationDate = DateTime.UtcNow,
        })
        .GeneratePdf();

        return new RenderedDocument(pdf, "application/pdf", $"{report.TxNumber}-claims-receipt.pdf");
    }

    private static void ClaimReceiptItemRow(
        ColumnDescriptor column, float topPadding, string label, string amount)
    {
        column.Item().PaddingTop(topPadding).Row(row =>
        {
            row.RelativeItem().Text(label);
            row.ConstantItem(100f).Column(value =>
            {
                value.Item().AlignRight().Text(amount);
                value.Item().LineHorizontal(0.7f);
            });
        });
    }

    private static void ClaimReceiptTotalRow(
        ColumnDescriptor column, float topPadding, string label, string amount)
    {
        column.Item().PaddingTop(topPadding).Row(row =>
        {
            row.RelativeItem();
            row.ConstantItem(55f).AlignRight().Text(label).Bold();
            row.ConstantItem(100f).Column(value =>
            {
                value.Item().AlignRight().Text(amount).Bold();
                value.Item().LineHorizontal(0.7f);
            });
        });
    }

    private static void ComposeBarCodeLabel(
        IContainer container, BarCodeTagLabel label, ReportLetterheadDto letterhead)
    {
        container.Column(column =>
        {
            column.Item().Row(row =>
            {
                row.ConstantItem(2.2f);
                row.ConstantItem(123f)
                    .Border(1).BorderColor(Colors.Black)
                    .Padding(2)
                    .Border(1).BorderColor(Colors.Black)
                    .Padding(2.5f)
                    .AlignCenter()
                    .Text(letterhead.ShopName.ToUpperInvariant()).Bold().FontSize(8.5f).LetterSpacing(0.09f);
            });

            column.Item().PaddingTop(11.8f).Row(row =>
            {
                row.ConstantItem(7.5f);
                row.ConstantItem(108.6f).AlignCenter()
                    .Text(label.Sku).Bold().FontSize(9.7f).LetterSpacing(0.37f);
            });

            column.Item().PaddingTop(23f)
                .Element(cell => QuestPdfReportComponents.Barcode(cell, label.Sku));

            column.Item().Row(row =>
            {
                row.ConstantItem(64).Column(left =>
                {
                    left.Item().Text(label.Sku).FontSize(6.1f).LineHeight(0.85f);
                    left.Item().Text(label.ClassName ?? string.Empty).FontSize(6.1f).LineHeight(0.85f);
                    left.Item().Text(label.Model ?? string.Empty).FontSize(6.1f).LineHeight(0.85f);
                    left.Item().Text($"${label.RetailPrice ?? 0m:0.00}").FontSize(6.1f).LineHeight(0.85f);
                });
                row.ConstantItem(63).Column(right =>
                {
                    right.Item().AlignRight().Text(label.Brand ?? string.Empty).FontSize(6.1f).LineHeight(0.85f);
                    right.Item().AlignRight().Text(label.Color ?? string.Empty).FontSize(6.1f).LineHeight(0.85f);
                    right.Item().AlignRight().Text(label.Size ?? string.Empty).FontSize(6.1f).LineHeight(0.85f);
                });
            });
        });
    }
}
