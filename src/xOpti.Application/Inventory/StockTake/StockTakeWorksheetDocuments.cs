using System.Text.Json;
using FluentValidation;
using xOpti.Application.Authorization;
using xOpti.Application.Common;
using xOpti.Application.Pipeline;
using xOpti.Application.Ports;
using xOpti.Application.Reporting;
using xOpti.Application.Sales.Documents;

namespace xOpti.Application.Inventory.StockTake;

public static class StockTakeReportKind
{
    public const string WorkBook = "workbook";
    public const string Journal = "journal";
    public const string Exceptional = "exceptional";

    public static string Normalize(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        Journal => Journal,
        Exceptional => Exceptional,
        _ => WorkBook,
    };

    public static string Title(string kind) => kind switch
    {
        Journal => "Stock Take Journal",
        Exceptional => "Stock Take Exceptional Report",
        _ => "Stock Take Work Book",
    };
}

public sealed record StockTakeRenderDto(
    StockTakeWorksheetDto Worksheet, string Report, bool Duplicate,
    IReadOnlyList<StockTakeReportRowDto> Rows, ReportLetterheadDto Letterhead);

public sealed record StockTakePrintResult(
    int HeaderId, string Report, bool Duplicate, string FileName,
    string ContentType, byte[] Content);

public interface IStockTakeDocumentRenderer
{
    RenderedDocument Render(StockTakeRenderDto document);
}

public sealed record GetStockTakeRenderQuery(int HeaderId, string? Report)
    : IQuery<StockTakeRenderDto>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.InventoryAdjust };
}

public sealed record PrintStockTakeWorksheetCommand(
    int HeaderId, string? Report, bool Reprint, string? TerminalCode, string Reason)
    : ICommand<StockTakePrintResult>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.InventoryAdjust };
}

public sealed class PrintStockTakeWorksheetCommandValidator
    : AbstractValidator<PrintStockTakeWorksheetCommand>
{
    public PrintStockTakeWorksheetCommandValidator()
    {
        RuleFor(x => x.HeaderId).GreaterThan(0);
        RuleFor(x => x.TerminalCode).MaximumLength(20);
        RuleFor(x => x.Reason).NotEmpty().MinimumLength(3).MaximumLength(500);
    }
}

public sealed class GetStockTakeRenderHandler(
    IStockTakeWorksheetStore store, xOpti.Application.Settings.IPreferencesStore preferences)
    : IRequestHandler<GetStockTakeRenderQuery, StockTakeRenderDto>
{
    public async Task<StockTakeRenderDto> Handle(
        GetStockTakeRenderQuery request, CancellationToken ct)
    {
        var worksheet = await store.GetWorksheetAsync(request.HeaderId, ct)
            ?? throw StockTakeWorksheetValidation.Error("HeaderId", "not-found",
                "Stock take worksheet was not found.");
        var report = StockTakeReportKind.Normalize(request.Report);
        var rows = await store.ReportRowsAsync(request.HeaderId, report, ct);
        var letterhead = ReportLetterheadDto.From(await preferences.GetAsync(ct));
        return new StockTakeRenderDto(worksheet, report, false, rows, letterhead);
    }
}

public sealed class PrintStockTakeWorksheetHandler(
    IUnitOfWork unitOfWork, IStockTakeWorksheetStore store,
    xOpti.Application.Settings.IPreferencesStore preferences,
    IStockTakeDocumentRenderer renderer, IAuditRecorder audit, IClock clock)
    : IRequestHandler<PrintStockTakeWorksheetCommand, StockTakePrintResult>
{
    public Task<StockTakePrintResult> Handle(
        PrintStockTakeWorksheetCommand request, CancellationToken ct) =>
        unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            var worksheet = await store.GetWorksheetAsync(request.HeaderId, token)
                ?? throw StockTakeWorksheetValidation.Error("HeaderId", "not-found",
                    "Stock take worksheet was not found.");
            var report = StockTakeReportKind.Normalize(request.Report);
            var rows = await store.ReportRowsAsync(request.HeaderId, report, token);

            // Legacy DoPrint marks the header as Printed (status 2) unless it is
            // already Updated (3) or Deleted (4).
            if (!StockTakeWorksheetStatus.IsTerminal(worksheet.Status)
                && worksheet.Status != StockTakeWorksheetStatus.Printed)
            {
                await store.SetStatusAsync(request.HeaderId, StockTakeWorksheetStatus.Printed,
                    DateTime.SpecifyKind(clock.UtcNow.UtcDateTime, DateTimeKind.Unspecified), token);
            }

            var letterhead = ReportLetterheadDto.From(await preferences.GetAsync(token));
            var rendered = renderer.Render(new StockTakeRenderDto(
                worksheet, report, request.Reprint, rows, letterhead));
            var fileName = $"stock-take-{worksheet.Id}-{report}"
                + $"{(request.Reprint ? "-duplicate" : string.Empty)}.pdf";
            await audit.RecordAsync(new AuditRecord(
                request.Reprint ? "stocktake.worksheet.reprint" : "stocktake.worksheet.print",
                "InvtSTHeader", worksheet.Id.ToString(),
                JsonSerializer.Serialize(new
                {
                    request.Reason, report, request.TerminalCode, rows = rows.Count,
                })), token);
            return new StockTakePrintResult(worksheet.Id, report, request.Reprint,
                fileName, rendered.ContentType, rendered.Content);
        }, ct);
}
