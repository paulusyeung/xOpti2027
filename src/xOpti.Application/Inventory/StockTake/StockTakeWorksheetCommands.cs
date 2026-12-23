using System.Text.Json;
using FluentValidation;
using xOpti.Application.Authorization;
using xOpti.Application.Common;
using xOpti.Application.Pipeline;
using xOpti.Application.Inventory.AdjustStock;
using xOpti.Application.Ports;

namespace xOpti.Application.Inventory.StockTake;

public sealed record GetStockTakeWorksheetsQuery(
    string? Search, int Page, int PageSize, string? SortBy, string? SortDirection)
    : IQuery<StockTakeWorksheetListPage>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.InventoryAdjust };
}

public sealed record GetStockTakeWorksheetQuery(
    int HeaderId, string? Search, string? FindBy, bool DiffOnly, int Skip, int Take)
    : IQuery<StockTakeWorksheetPageDto>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.InventoryAdjust };
}

public sealed record GetStockTakeFilterOptionsQuery(string Kind, StockTakeSkuFilter Filter)
    : IQuery<IReadOnlyList<StockTakeFilterOption>>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.InventoryAdjust };
}

public sealed record CreateStockTakeWorksheetCommand(string Name, string Reason)
    : ICommand<StockTakeWorksheetDto>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.InventoryAdjust };
}

public sealed record AddStockTakeSkusCommand(
    int HeaderId, StockTakeSkuFilter Filter, string Reason)
    : ICommand<int>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.InventoryAdjust };
}

public sealed record SetStockTakeCountCommand(
    int HeaderId, string Sku, double PhysicalQty, string Reason)
    : ICommand<StockTakeWorksheetRowDto>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.InventoryAdjust };
}

public sealed record SetStockTakeWorksheetStatusCommand(
    int HeaderId, short Status, string Reason)
    : ICommand<StockTakeWorksheetDto>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.InventoryAdjust };
}

public sealed record SelectStockTakeImportCommand(
    int HeaderId, string FileName, string Content, string Reason)
    : ICommand<StockTakeImportSelectResult>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.InventoryAdjust };
}

public sealed record GetStockTakeImportErrorsQuery(int HeaderId)
    : IQuery<IReadOnlyList<StockTakeImportErrorDto>>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.InventoryAdjust };
}

public sealed record WriteStockTakeImportCommand(int HeaderId, string Reason)
    : ICommand<StockTakeImportWriteResult>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.InventoryAdjust };
}

public sealed record UpdateStockTakeWorksheetCommand(int HeaderId, string Reason)
    : ICommand<StockTakeWorksheetUpdateResult>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.InventoryAdjust };
}

public static class StockTakeWorksheetValidation
{
    public static ValidationFailedException Error(string field, string code, string message) =>
        new(new[] { new ValidationFieldError(field, code, message) });
}

public sealed class CreateStockTakeWorksheetCommandValidator
    : AbstractValidator<CreateStockTakeWorksheetCommand>
{
    public CreateStockTakeWorksheetCommandValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(30);
        RuleFor(x => x.Reason).NotEmpty().MinimumLength(3).MaximumLength(500);
    }
}

public sealed class SelectStockTakeImportCommandValidator
    : AbstractValidator<SelectStockTakeImportCommand>
{
    public SelectStockTakeImportCommandValidator()
    {
        RuleFor(x => x.HeaderId).GreaterThan(0);
        RuleFor(x => x.Content).NotEmpty();
        RuleFor(x => x.Reason).NotEmpty().MinimumLength(3).MaximumLength(500);
    }
}

public sealed class WriteStockTakeImportCommandValidator
    : AbstractValidator<WriteStockTakeImportCommand>
{
    public WriteStockTakeImportCommandValidator()
    {
        RuleFor(x => x.HeaderId).GreaterThan(0);
        RuleFor(x => x.Reason).NotEmpty().MinimumLength(3).MaximumLength(500);
    }
}

public sealed class UpdateStockTakeWorksheetCommandValidator
    : AbstractValidator<UpdateStockTakeWorksheetCommand>
{
    public UpdateStockTakeWorksheetCommandValidator()
    {
        RuleFor(x => x.HeaderId).GreaterThan(0);
        RuleFor(x => x.Reason).NotEmpty().MinimumLength(3).MaximumLength(500);
    }
}

public sealed class GetStockTakeWorksheetsHandler(IStockTakeWorksheetStore store)
    : IRequestHandler<GetStockTakeWorksheetsQuery, StockTakeWorksheetListPage>
{
    public Task<StockTakeWorksheetListPage> Handle(
        GetStockTakeWorksheetsQuery request, CancellationToken ct) =>
        store.ListWorksheetsAsync(request.Search, Math.Max(1, request.Page),
            Math.Clamp(request.PageSize, 1, 100), request.SortBy, request.SortDirection, ct);
}

public sealed class GetStockTakeWorksheetHandler(IStockTakeWorksheetStore store)
    : IRequestHandler<GetStockTakeWorksheetQuery, StockTakeWorksheetPageDto>
{
    public Task<StockTakeWorksheetPageDto> Handle(
        GetStockTakeWorksheetQuery request, CancellationToken ct) =>
        store.GetRowsAsync(request.HeaderId, request.Search, request.FindBy, request.DiffOnly,
            Math.Max(0, request.Skip), Math.Clamp(request.Take, 1, 200), ct);
}

public sealed class GetStockTakeFilterOptionsHandler(IStockTakeWorksheetStore store)
    : IRequestHandler<GetStockTakeFilterOptionsQuery, IReadOnlyList<StockTakeFilterOption>>
{
    public Task<IReadOnlyList<StockTakeFilterOption>> Handle(
        GetStockTakeFilterOptionsQuery request, CancellationToken ct) =>
        store.FilterOptionsAsync(request.Kind, request.Filter, ct);
}

public sealed class CreateStockTakeWorksheetHandler(
    IUnitOfWork unitOfWork, IStockTakeWorksheetStore store, IAuditRecorder audit, IClock clock)
    : IRequestHandler<CreateStockTakeWorksheetCommand, StockTakeWorksheetDto>
{
    public Task<StockTakeWorksheetDto> Handle(
        CreateStockTakeWorksheetCommand request, CancellationToken ct) =>
        unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            var now = DateTime.SpecifyKind(clock.UtcNow.UtcDateTime, DateTimeKind.Unspecified);
            var id = await store.CreateWorksheetAsync(request.Name.Trim(), now, token);
            await audit.RecordAsync(new AuditRecord("stocktake.worksheet.add", "InvtSTHeader",
                id.ToString(), JsonSerializer.Serialize(new { request.Name, request.Reason })), token);
            return await store.GetWorksheetAsync(id, token)
                ?? throw StockTakeWorksheetValidation.Error("Name", "not-found",
                    "The worksheet was not found after creation.");
        }, ct);
}

public sealed class AddStockTakeSkusHandler(
    IUnitOfWork unitOfWork, IStockTakeWorksheetStore store, IAuditRecorder audit)
    : IRequestHandler<AddStockTakeSkusCommand, int>
{
    public Task<int> Handle(AddStockTakeSkusCommand request, CancellationToken ct) =>
        unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            var header = await store.GetWorksheetAsync(request.HeaderId, token)
                ?? throw StockTakeWorksheetValidation.Error("HeaderId", "not-found",
                    "Stock take worksheet was not found.");
            if (StockTakeWorksheetStatus.IsTerminal(header.Status))
                throw StockTakeWorksheetValidation.Error("HeaderId", "not-editable",
                    "Updated or deleted worksheets cannot be changed.");

            var added = await store.AddSkusAsync(request.HeaderId, request.Filter, token);
            await audit.RecordAsync(new AuditRecord("stocktake.worksheet.add-skus",
                "InvtSTHeader", request.HeaderId.ToString(),
                JsonSerializer.Serialize(new { request.Reason, added, request.Filter })), token);
            return added;
        }, ct);
}

public sealed class SetStockTakeCountHandler(
    IUnitOfWork unitOfWork, IStockTakeWorksheetStore store, IAuditRecorder audit)
    : IRequestHandler<SetStockTakeCountCommand, StockTakeWorksheetRowDto>
{
    public Task<StockTakeWorksheetRowDto> Handle(
        SetStockTakeCountCommand request, CancellationToken ct) =>
        unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            var header = await store.GetWorksheetAsync(request.HeaderId, token)
                ?? throw StockTakeWorksheetValidation.Error("HeaderId", "not-found",
                    "Stock take worksheet was not found.");
            if (header.Status != StockTakeWorksheetStatus.Edit)
                throw StockTakeWorksheetValidation.Error("HeaderId", "not-editable",
                    "Start editing the worksheet before changing stock take quantities.");
            if (request.PhysicalQty < 0)
                throw StockTakeWorksheetValidation.Error("PhysicalQty", "negative",
                    "Stock take quantity must not be negative.");

            var row = await store.SetPhysicalQtyAsync(
                request.HeaderId, request.Sku.Trim(), request.PhysicalQty, token)
                ?? throw StockTakeWorksheetValidation.Error("Sku", "not-found",
                    "The SKU is not in this worksheet.");
            await audit.RecordAsync(new AuditRecord("stocktake.worksheet.count",
                "InvtSTHeader", request.HeaderId.ToString(),
                JsonSerializer.Serialize(new
                {
                    request.Reason, row.Sku, request.PhysicalQty, row.DiffQty,
                })), token);
            return row;
        }, ct);
}

public sealed class SetStockTakeWorksheetStatusHandler(
    IUnitOfWork unitOfWork, IStockTakeWorksheetStore store, IAuditRecorder audit, IClock clock)
    : IRequestHandler<SetStockTakeWorksheetStatusCommand, StockTakeWorksheetDto>
{
    public Task<StockTakeWorksheetDto> Handle(
        SetStockTakeWorksheetStatusCommand request, CancellationToken ct) =>
        unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            var header = await store.GetWorksheetAsync(request.HeaderId, token)
                ?? throw StockTakeWorksheetValidation.Error("HeaderId", "not-found",
                    "Stock take worksheet was not found.");
            // Updated (3) is set only by the Update command; Deleted (4) is a
            // soft delete that still needs to be reachable from a live header.
            if (StockTakeWorksheetStatus.IsTerminal(header.Status)
                || request.Status == StockTakeWorksheetStatus.Updated)
                throw StockTakeWorksheetValidation.Error("Status", "not-editable",
                    "Updated or deleted worksheets cannot change status.");

            var now = DateTime.SpecifyKind(clock.UtcNow.UtcDateTime, DateTimeKind.Unspecified);
            await store.SetStatusAsync(request.HeaderId, request.Status, now, token);
            await audit.RecordAsync(new AuditRecord("stocktake.worksheet.status",
                "InvtSTHeader", request.HeaderId.ToString(),
                JsonSerializer.Serialize(new
                {
                    request.Reason, from = header.Status, to = request.Status,
                })), token);
            return await store.GetWorksheetAsync(request.HeaderId, token)
                ?? header with { Status = request.Status, StatusText = StockTakeWorksheetStatus.Label(request.Status) };
        }, ct);
}

public sealed class SelectStockTakeImportHandler(
    IUnitOfWork unitOfWork, IStockTakeWorksheetStore store, IAuditRecorder audit)
    : IRequestHandler<SelectStockTakeImportCommand, StockTakeImportSelectResult>
{
    public Task<StockTakeImportSelectResult> Handle(
        SelectStockTakeImportCommand request, CancellationToken ct) =>
        unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            var header = await store.GetWorksheetAsync(request.HeaderId, token)
                ?? throw StockTakeWorksheetValidation.Error("HeaderId", "not-found",
                    "Stock take worksheet was not found.");
            if (StockTakeWorksheetStatus.IsTerminal(header.Status))
                throw StockTakeWorksheetValidation.Error("HeaderId", "not-editable",
                    "Updated or deleted worksheets cannot be changed.");

            var result = await store.SelectImportFileAsync(request.HeaderId, request.Content, token);
            await audit.RecordAsync(new AuditRecord("stocktake.worksheet.import-select",
                "InvtSTHeader", request.HeaderId.ToString(),
                JsonSerializer.Serialize(new
                {
                    request.Reason, request.FileName, result.TotalLines,
                    result.Accepted, result.Rejected,
                })), token);
            return result;
        }, ct);
}

public sealed class GetStockTakeImportErrorsHandler(IStockTakeWorksheetStore store)
    : IRequestHandler<GetStockTakeImportErrorsQuery, IReadOnlyList<StockTakeImportErrorDto>>
{
    public Task<IReadOnlyList<StockTakeImportErrorDto>> Handle(
        GetStockTakeImportErrorsQuery request, CancellationToken ct) =>
        store.GetImportErrorsAsync(request.HeaderId, ct);
}

public sealed class WriteStockTakeImportHandler(
    IUnitOfWork unitOfWork, IStockTakeWorksheetStore store, IAuditRecorder audit)
    : IRequestHandler<WriteStockTakeImportCommand, StockTakeImportWriteResult>
{
    public Task<StockTakeImportWriteResult> Handle(
        WriteStockTakeImportCommand request, CancellationToken ct) =>
        unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            var header = await store.GetWorksheetAsync(request.HeaderId, token)
                ?? throw StockTakeWorksheetValidation.Error("HeaderId", "not-found",
                    "Stock take worksheet was not found.");
            if (StockTakeWorksheetStatus.IsTerminal(header.Status))
                throw StockTakeWorksheetValidation.Error("HeaderId", "not-editable",
                    "Updated or deleted worksheets cannot be changed.");

            var result = await store.WriteImportAsync(request.HeaderId, token);
            await audit.RecordAsync(new AuditRecord("stocktake.worksheet.import-write",
                "InvtSTHeader", request.HeaderId.ToString(),
                JsonSerializer.Serialize(new
                {
                    request.Reason, result.AppliedRows, result.TotalCounted,
                })), token);
            return result;
        }, ct);
}

public sealed class UpdateStockTakeWorksheetHandler(
    IUnitOfWork unitOfWork, IStockTakeWorksheetStore store,
    IRequestDispatcher dispatcher, IAuditRecorder audit, IClock clock,
    ICurrentPrincipal principal)
    : IRequestHandler<UpdateStockTakeWorksheetCommand, StockTakeWorksheetUpdateResult>
{
    public Task<StockTakeWorksheetUpdateResult> Handle(
        UpdateStockTakeWorksheetCommand request, CancellationToken ct) =>
        unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            var header = await store.GetWorksheetAsync(request.HeaderId, token)
                ?? throw StockTakeWorksheetValidation.Error("HeaderId", "not-found",
                    "Stock take worksheet was not found.");
            if (StockTakeWorksheetStatus.IsTerminal(header.Status))
                throw StockTakeWorksheetValidation.Error("HeaderId", "not-editable",
                    "This worksheet has already been updated or deleted.");

            var variances = await store.VarianceLinesAsync(request.HeaderId, token);
            if (variances.Count == 0)
                throw StockTakeWorksheetValidation.Error("HeaderId", "no-variance",
                    "There are no stock take differences to update.");

            // Reuse the standard SJ draft/post workflow so inventory, lots,
            // branches and summaries are posted exactly like a manual adjustment.
            var lines = variances.Select(row => new SaveAdjustmentDocumentLine(
                row.Sku, row.Quantity > 0 ? row.Quantity : 0,
                row.Quantity < 0 ? -row.Quantity : 0, header.Name)).ToList();
            var adjustedOn = DateOnly.FromDateTime(
                header.DateOfCreation is { } created ? created : clock.UtcNow.UtcDateTime);
            // Adjustment documents store a legacy short staff code (max 4),
            // while ASP.NET principal ids are GUIDs.
            var staffCode = principal.UserId is { Length: <= 4 } shortId ? shortId : null;
            var draft = await dispatcher.DispatchAsync(new SaveAdjustmentDocumentCommand(
                null, staffCode, header.Id.ToString(), header.Name,
                adjustedOn, lines, Guid.NewGuid().ToString("N")), token);
            await dispatcher.DispatchAsync(new PostAdjustmentDocumentCommand(
                draft.TxNumber, principal.BranchCode ?? "01"), token);

            var now = DateTime.SpecifyKind(clock.UtcNow.UtcDateTime, DateTimeKind.Unspecified);
            await store.SetStatusAsync(request.HeaderId, StockTakeWorksheetStatus.Updated, now, token);
            var result = new StockTakeWorksheetUpdateResult(
                header.Id, draft.TxNumber, lines.Count, variances.Sum(row => row.Quantity));
            await audit.RecordAsync(new AuditRecord("stocktake.worksheet.update",
                "InvtSTHeader", header.Id.ToString(),
                JsonSerializer.Serialize(new
                {
                    request.Reason, result.TxNumber, result.VarianceRows, result.TotalDifference,
                })), token);
            return result;
        }, ct);
}
