using FluentValidation;
using xOpti.Application.Authorization;
using xOpti.Application.Common;

namespace xOpti.Application.Reference;

public sealed record ReferenceExportResult(string FileName, string ContentType, byte[] Content);

/// <summary>One spreadsheet column and the row value it reads.</summary>
public sealed record ReferenceExportColumn(string Header, Func<ReferenceItemDto, object?> Value);

/// <summary>Renders a reference listing as a spreadsheet workbook.</summary>
public interface IReferenceExportWriter
{
    byte[] Write(
        string sheetName,
        IReadOnlyList<ReferenceExportColumn> columns,
        IReadOnlyList<ReferenceItemDto> rows);
}

public sealed record ExportReferencesQuery(
    ReferenceKind Kind,
    string? Search = null,
    bool IncludeRetired = false,
    string? SortBy = null,
    string? SortDirection = null)
    : IQuery<ReferenceExportResult>, IHasPermissions
{
    public const string ContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.MasterDataMaintain };
}

public sealed class ExportReferencesQueryValidator : AbstractValidator<ExportReferencesQuery>
{
    public ExportReferencesQueryValidator()
    {
        RuleFor(x => x.Kind).IsInEnum();
        RuleFor(x => x.Search).MaximumLength(60);
        RuleFor(x => x.SortBy).MaximumLength(40);
        RuleFor(x => x.SortDirection).Must(value =>
            value is null || value.Equals("asc", StringComparison.OrdinalIgnoreCase)
            || value.Equals("desc", StringComparison.OrdinalIgnoreCase));
    }
}

public sealed class ExportReferencesHandler(
    IReferenceDirectory directory, IReferenceExportWriter writer)
    : IRequestHandler<ExportReferencesQuery, ReferenceExportResult>
{
    public async Task<ReferenceExportResult> Handle(
        ExportReferencesQuery request,
        CancellationToken cancellationToken)
    {
        // Reference listings are small, so the whole filtered result is exported
        // rather than only the grid's current page.
        var (rows, _) = await directory.PageAsync(
            request.Kind,
            request.Search,
            null,
            int.MaxValue,
            null,
            request.IncludeRetired,
            page: 1,
            request.SortBy,
            request.SortDirection,
            cancellationToken);

        var columns = ColumnsFor(request.Kind);
        var content = writer.Write(request.Kind.ToString(), columns, rows);
        return new ReferenceExportResult(
            $"{request.Kind}.xlsx", ExportReferencesQuery.ContentType, content);
    }

    private static IReadOnlyList<ReferenceExportColumn> ColumnsFor(ReferenceKind kind) => kind switch
    {
        ReferenceKind.City =>
        [
            new("Code", row => row.Key),
            new("City", row => row.Name),
            new("Province / Country", row => row.Parent),
            new("Phone Code", row => row.PhoneCode),
        ],
        ReferenceKind.Province =>
        [
            new("Code", row => row.Key),
            new("Province", row => row.Name),
        ],
        ReferenceKind.Country =>
        [
            new("Code", row => row.Key),
            new("Country", row => row.Name),
            new("Phone Code", row => row.PhoneCode),
        ],
        ReferenceKind.Department =>
        [
            new("Code", row => row.Key),
            new("Department", row => row.Name),
        ],
        ReferenceKind.Class =>
        [
            new("Code", row => row.Key),
            new("Class", row => row.Name),
            new("Department", row => row.Parent),
            new("Department Name", row => row.Detail),
        ],
        ReferenceKind.Category =>
        [
            new("Code", row => row.Key),
            new("Category", row => row.Name),
            new("Department Name", row => row.DepartmentName),
            new("Class Name", row => row.ClassName),
            new("Costing Method", row => row.CostingMethod),
            new("Inventory Method", row => row.InventoryMethod),
            new("Tax Method", row => row.TaxMethod),
        ],
        ReferenceKind.Brand =>
        [
            new("Code", row => row.Key),
            new("Brand", row => row.Name),
        ],
        ReferenceKind.Material =>
        [
            new("Code", row => row.Key),
            new("Material", row => row.Name),
        ],
        ReferenceKind.PaymentMethod =>
        [
            new("Code", row => row.Key),
            new("Payment Method", row => row.Name),
            new("Short name / rate", row => row.Detail),
        ],
        ReferenceKind.Add =>
        [
            new("Code", row => row.Key),
            new("Description", row => row.Name),
        ],
        ReferenceKind.Doctor =>
        [
            new("ID", row => row.Key),
            new("Doctor", row => row.Name),
            new("Address", row => row.Detail),
        ],
        ReferenceKind.Branch =>
        [
            new("Code", row => row.Key),
            new("Branch", row => row.Name),
            new("City", row => row.Parent),
            new("Phone", row => row.Detail),
        ],
        ReferenceKind.JobTitle =>
        [
            new("Code", row => row.Key),
            new("Job Title", row => row.Name),
        ],
        ReferenceKind.JobNature =>
        [
            new("Code", row => row.Key),
            new("Job Nature", row => row.Name),
        ],
        ReferenceKind.Salutation =>
        [
            new("Value", row => row.Key),
            new("Salutation", row => row.Name),
        ],
        _ =>
        [
            new("Code", row => row.Key),
            new("Name", row => row.Name),
        ],
    };
}
