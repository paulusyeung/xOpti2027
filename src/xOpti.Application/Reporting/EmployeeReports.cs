using FluentValidation;
using xOpti.Application.Authorization;
using xOpti.Application.Common;
using xOpti.Application.Pipeline;

namespace xOpti.Application.Reporting;

/// <summary>One row of the legacy Employee Listing report.</summary>
public sealed record EmployeeReportRowDto(
    string Code,
    string? Name,
    string? FirstName,
    string? LastName,
    string? Initial,
    string? JobTitle,
    string? Status,
    string? Sex,
    string? MaritalStatus,
    int Level,
    string? Sin,
    string? Birthday,
    string? Hired,
    string? Leaved,
    string? Address,
    string? HomePhone,
    string? HomeFax,
    decimal SalaryBasic,
    string? BankAccount,
    string? Salary,
    string? Pay,
    int CommissionRate,
    int CommissionBonus);

public sealed record EmployeeReportPageDto(
    IReadOnlyList<EmployeeReportRowDto> Items,
    int TotalCount);

public sealed record EmployeeReportExportResult(
    string FileName, string ContentType, byte[] Content);

public enum EmployeeReportExportFormat
{
    Text,
    Currency,
    Number,
}

public sealed record EmployeeReportExportColumn(
    string Header,
    Func<EmployeeReportRowDto, object?> Value,
    EmployeeReportExportFormat Format = EmployeeReportExportFormat.Text);

public interface IEmployeeReportStore
{
    Task<EmployeeReportPageDto> PageAsync(
        string? search,
        int page,
        int pageSize,
        string? sortBy,
        string? sortDirection,
        CancellationToken cancellationToken);
}

public sealed record GetEmployeeReportQuery(
    string? Search = null,
    int Page = 1,
    int PageSize = 50,
    string? SortBy = null,
    string? SortDirection = null)
    : IQuery<EmployeeReportPageDto>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.MasterDataMaintain };
}

public sealed class GetEmployeeReportQueryValidator : AbstractValidator<GetEmployeeReportQuery>
{
    public GetEmployeeReportQueryValidator()
    {
        RuleFor(x => x.Search).MaximumLength(60);
        RuleFor(x => x.Page).GreaterThan(0);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 200);
        RuleFor(x => x.SortBy).MaximumLength(40);
        RuleFor(x => x.SortDirection).Must(value =>
            value is null || value.Equals("asc", StringComparison.OrdinalIgnoreCase)
            || value.Equals("desc", StringComparison.OrdinalIgnoreCase));
    }
}

public sealed class GetEmployeeReportHandler(IEmployeeReportStore store)
    : IRequestHandler<GetEmployeeReportQuery, EmployeeReportPageDto>
{
    public Task<EmployeeReportPageDto> Handle(
        GetEmployeeReportQuery request, CancellationToken cancellationToken) =>
        store.PageAsync(
            request.Search, request.Page, request.PageSize,
            request.SortBy, request.SortDirection, cancellationToken);
}

public sealed record ExportEmployeeReportQuery(
    string? Search = null,
    string? SortBy = null,
    string? SortDirection = null)
    : IQuery<EmployeeReportExportResult>, IHasPermissions
{
    public const string ContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.MasterDataMaintain };
}

public sealed class ExportEmployeeReportQueryValidator : AbstractValidator<ExportEmployeeReportQuery>
{
    public ExportEmployeeReportQueryValidator()
    {
        RuleFor(x => x.Search).MaximumLength(60);
        RuleFor(x => x.SortBy).MaximumLength(40);
        RuleFor(x => x.SortDirection).Must(value =>
            value is null || value.Equals("asc", StringComparison.OrdinalIgnoreCase)
            || value.Equals("desc", StringComparison.OrdinalIgnoreCase));
    }
}

public interface IEmployeeReportExportWriter
{
    byte[] Write(
        IReadOnlyList<EmployeeReportExportColumn> columns,
        IReadOnlyList<EmployeeReportRowDto> rows);
}

public sealed class ExportEmployeeReportHandler(
    IEmployeeReportStore store, IEmployeeReportExportWriter writer)
    : IRequestHandler<ExportEmployeeReportQuery, EmployeeReportExportResult>
{
    public async Task<EmployeeReportExportResult> Handle(
        ExportEmployeeReportQuery request, CancellationToken cancellationToken)
    {
        var page = await store.PageAsync(
            request.Search, 1, int.MaxValue,
            request.SortBy, request.SortDirection, cancellationToken);
        var content = writer.Write(EmployeeReportColumns.All, page.Items);
        return new EmployeeReportExportResult(
            "Employee Listing.xlsx", ExportEmployeeReportQuery.ContentType, content);
    }
}

/// <summary>Columns in the same order as the legacy Crystal report.</summary>
public static class EmployeeReportColumns
{
    public static readonly IReadOnlyList<EmployeeReportExportColumn> All =
    [
        new("Code", row => row.Code),
        new("JobTitle", row => row.JobTitle),
        new("Hired", row => row.Hired),
        new("Name", row => row.Name),
        new("Initial", row => row.Initial),
        new("Status", row => row.Status),
        new("Sex", row => row.Sex),
        new("Marital Status", row => row.MaritalStatus),
        new("Level", row => row.Level, EmployeeReportExportFormat.Number),
        new("Birthday", row => row.Birthday),
        new("SIN", row => row.Sin),
        new("Salary", row => row.Salary),
        new("Address", row => row.Address),
        new("Pay", row => row.Pay),
        new("Home Phone", row => row.HomePhone),
        new("Home Fax", row => row.HomeFax),
        new("Salary Basic", row => row.SalaryBasic, EmployeeReportExportFormat.Currency),
        new("Bank Account", row => row.BankAccount),
        new("Commission Rate", row => row.CommissionRate, EmployeeReportExportFormat.Number),
        new("Commission Bonus", row => row.CommissionBonus, EmployeeReportExportFormat.Number),
        new("Leaved", row => row.Leaved),
    ];
}
