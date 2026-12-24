using System.Globalization;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using xOpti.Application.Reporting;
using xOpti.Application.Sales.Documents;

namespace xOpti.Infrastructure.Documents;

public sealed class QuestPdfDailyClosingReportPdfWriter : IDailyClosingReportPdfWriter
{
    private const string FontFamily = "Lato";
    private const string CurrencyFormat = "$#,##0.00;($#,##0.00)";
    private static readonly DateOnly TaxCutover = new(2010, 7, 1);

    public RenderedDocument DailyCashReceipts(DailyCashReceiptsDto report)
    {
        var includePst = report.DateFrom < TaxCutover;
        var headers = new List<string>
        {
            "Date", "Invoice Number", "Order Number", "Staff Code", "Particulars",
            "Sales", includePst ? "GST" : "HST",
        };
        if (includePst) headers.Add("PST");
        headers.AddRange(new[]
        {
            "Gross Sales", "Deposit to Sales", "Balance Received", "Deposit Received", "Total",
        });

        var rows = report.Rows.Select(row =>
        {
            var cells = new List<string>
            {
                DateLabel(row.Date), row.InvoiceNumber, row.OrderNumber, row.StaffCode,
                row.Particulars,
            };
            if (row.RowKind == "paymentMethod")
            {
                cells.AddRange(Enumerable.Repeat(string.Empty, headers.Count - cells.Count));
                return new PdfReportRow(cells, true);
            }

            cells.Add(Money(row.Sales));
            cells.Add(Money(row.Gst));
            if (includePst) cells.Add(Money(row.Pst));
            cells.AddRange(new[]
            {
                Money(row.GrossSales), Money(row.DepositToSales), Money(row.BalanceReceived),
                Money(row.DepositReceived), Money(row.RowTotal),
            });
            return new PdfReportRow(cells, row.RowKind != "detail");
        }).ToList();

        return Render("Daily Cash Receipts", report.DateFrom, headers, rows,
            "daily-cash-receipts",
            footer: new[]
            {
                $"Sales amount (excluding all taxes): {Money(report.NetSales)}",
            });
    }

    public RenderedDocument SalesReturnJournal(SalesReturnJournalDto report)
    {
        var includePst = report.DateFrom < TaxCutover;
        var headers = new List<string>
        {
            "Date", "Staff Code", "Return Number", "Reference Number", "Particulars",
            "Sales", includePst ? "GST" : "HST",
        };
        if (includePst) headers.Add("PST");
        headers.AddRange(new[]
        {
            "Gross Sales", "Deposit to Sales", "Refund Sales", "Advanced Deposit",
        });

        var rows = report.Rows.Select(row =>
        {
            var cells = new List<string>
            {
                DateLabel(row.Date), row.StaffCode, row.ReturnNumber, row.ReferenceNumber,
                row.Particulars, Money(row.Sales), Money(row.Gst),
            };
            if (includePst) cells.Add(Money(row.Pst));
            cells.AddRange(new[]
            {
                Money(row.GrossSales), Money(row.DepositToSales), Money(row.RefundSales),
                Money(row.AdvancedDeposit),
            });
            return new PdfReportRow(cells, row.RowKind != "detail");
        }).ToList();

        return Render("Sales Return Journal", report.DateFrom, headers, rows,
            "sales-return-journal");
    }

    public RenderedDocument Receipts(ReceiptsReportDto report)
    {
        var rows = report.Rows.Select(row => new PdfReportRow(new[]
        {
            DateLabel(row.Date), row.OrderNumber, row.InvoiceNumber, row.Particulars,
            Money(row.DepositToSales), Money(row.BalanceReceived),
            Money(row.DepositReceived), Money(row.RowTotal),
        }, row.RowKind != "detail")).ToList();

        var summaries = report.SummaryRows.Select(row => new PdfReportRow(new[]
        {
            DateLabel(row.Date), row.DepositMethod, Money(row.OriginalTender),
            Money(row.EquivalentAmounts), Money(row.ChangeAmounts),
            Money(row.NetEquivalentTender),
        }, row.RowKind != "detail")).ToList();

        return Render("Receipts Report", report.DateFrom,
            new[]
            {
                "Date", "Order Number", "Invoice Number", "Particulars",
                "Deposit to Sales", "Balance Received", "Deposit Received", "Total",
            },
            rows, "receipts-report",
            new PdfReportTable("Tender Summary",
                new[]
                {
                    "Date", "Payment Method", "Original Tender", "Equivalent Amount",
                    "Change", "Net Equivalent Tender",
                },
                summaries));
    }

    public RenderedDocument OrdersByDate(OrdersByDateDto report)
    {
        var rows = report.Rows.Select(row => new PdfReportRow(new[]
        {
            DateLabel(row.Date), row.OrderNumber, row.StaffCode, row.Particulars,
            row.DepositMethod, Money(row.OrderAmount), Money(row.DepositReceived),
            Money(row.BalanceDue), row.InvoiceNumber, Money(row.SalesAmount),
            Money(row.SalesDeposit),
        }, row.RowKind != "detail")).ToList();

        var footer = new List<string>
        {
            $"Order(s) counted: {report.OrderCount}",
            $"Void order(s) counted: {report.VoidCount}",
        };
        if (report.OrderCount > 0)
            footer.Add($"Average gross sales per order: {Money(report.AverageGrossSalesPerOrder)}");
        footer.Add($"Gross sales total (order in progress + sales): {Money(report.GrossSalesTotal)}");
        return Render("Orders Report (By Date)", report.DateFrom,
            new[]
            {
                "Date", "Order Number", "Staff Code", "Particulars", "Deposit Method",
                "Order Amount", "Deposit Received", "Balance Due", "Invoice Number",
                "Deposit + Sales", "Deposit Only",
            },
            rows, "orders-report-by-date", footer: footer);
    }

    private static RenderedDocument Render(
        string title, DateOnly date, IReadOnlyList<string> headers,
        IReadOnlyList<PdfReportRow> rows, string filePrefix,
        PdfReportTable? secondTable = null, IReadOnlyList<string>? footer = null)
    {
        QuestPDF.Settings.License = LicenseType.Community;
        var dateText = date.ToString("MMMM dd, yyyy", CultureInfo.InvariantCulture);
        var pdf = Document.Create(document =>
        {
            document.Page(page =>
            {
                page.Size(PageSizes.Letter.Landscape());
                page.Margin(24);
                page.DefaultTextStyle(style => style.FontFamily(FontFamily).FontSize(7));
                page.Header().Column(header =>
                {
                    header.Item().Row(row =>
                    {
                        row.RelativeItem().Text($"Rpt: {title}").Bold().FontSize(9);
                        row.RelativeItem().AlignRight().Text(
                            $"Printed on: {DateTime.Now:MMM dd, yyyy  hh:mm tt}");
                    });
                    header.Item().PaddingTop(5).Text($"The Optical Centre - {title}")
                        .Bold().FontSize(14);
                    header.Item().Text($"Date between {dateText} and {dateText}").FontSize(9);
                    header.Item().PaddingTop(5).BorderBottom(1)
                        .BorderColor(Colors.Grey.Darken2);
                });
                page.Content().Column(content =>
                {
                    AddTable(content, headers, rows);
                    if (footer is not null)
                    {
                        content.Item().PaddingTop(8).Column(lines =>
                        {
                            foreach (var line in footer)
                                lines.Item().AlignRight().Text(line).Bold();
                        });
                    }

                    if (secondTable is not null)
                    {
                        content.Item().PageBreak();
                        content.Item().Text(secondTable.Title).Bold().FontSize(11);
                        AddTable(content, secondTable.Headers, secondTable.Rows);
                    }
                });
                page.Footer().AlignRight().Text(text =>
                {
                    text.CurrentPageNumber();
                    text.Span(" / ");
                    text.TotalPages();
                });
            });
        })
        .WithMetadata(new DocumentMetadata
        {
            Title = title,
            Author = "xOpti",
            Subject = title,
            Creator = "xOpti Daily Closing",
            Producer = "QuestPDF",
            CreationDate = DateTime.UtcNow,
        })
        .GeneratePdf();

        var safeDate = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        return new RenderedDocument(pdf, "application/pdf", $"{filePrefix}-{safeDate}.pdf");
    }

    private static void AddTable(
        ColumnDescriptor content, IReadOnlyList<string> headers,
        IReadOnlyList<PdfReportRow> rows)
    {
        content.Item().PaddingTop(7).Table(table =>
        {
            table.ColumnsDefinition(columns =>
            {
                for (var index = 0; index < headers.Count; index++)
                    columns.RelativeColumn(index == 0 ? 1.1f : 1f);
            });
            table.Header(header =>
            {
                foreach (var label in headers)
                {
                    header.Cell().Background("#E8EEF7").Padding(3)
                        .Text(label).Bold().FontSize(7);
                }
            });

            foreach (var row in rows)
            {
                for (var index = 0; index < headers.Count; index++)
                {
                    var cell = table.Cell().BorderBottom(0.35f)
                        .BorderColor(Colors.Grey.Lighten2).Padding(3);
                    if (row.Bold)
                        cell.Text(row.Cells[index]).Bold().FontSize(7);
                    else
                        cell.Text(row.Cells[index]).FontSize(7);
                }
            }
        });
    }

    private static string Money(decimal amount) =>
        amount.ToString(CurrencyFormat, CultureInfo.InvariantCulture);

    private static string DateLabel(string value) =>
        DateOnly.TryParse(value, CultureInfo.InvariantCulture, out var date)
            ? date.ToString("MMM dd, yyyy", CultureInfo.InvariantCulture)
            : value;

    private sealed record PdfReportRow(IReadOnlyList<string> Cells, bool Bold);
    private sealed record PdfReportTable(
        string Title, IReadOnlyList<string> Headers, IReadOnlyList<PdfReportRow> Rows);
}
