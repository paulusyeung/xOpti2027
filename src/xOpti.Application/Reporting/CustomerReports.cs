using FluentValidation;
using xOpti.Application.Authorization;
using xOpti.Application.Common;
using xOpti.Application.Pipeline;
using xOpti.Application.Ports;

namespace xOpti.Application.Reporting;

/// <summary>The seven legacy Report &gt; Customer listings.</summary>
public enum CustomerReportKind
{
    BirthdayReminder,
    CustomerListingActive,
    CustomerListingGeneral,
    CustomerListingInactive,
    InsuranceReminder,
    PrescriptionReminder,
    VipListingInactive,
}

/// <summary>
/// One legacy customer listing row, already projected the way the Crystal
/// reports display it (name, address, phone and date formatting included).
/// </summary>
public sealed record CustomerReportRowDto(
    int CustomerId,
    string? VipCard,
    decimal NetPurchase,
    decimal PurchaseAmount,
    decimal RefundAmount,
    decimal MarkdownSave,
    decimal CouponSave,
    string? Name,
    string? Birthday,
    string? Country,
    string? Address,
    string? HomePhone,
    string? OfficePhone,
    string? JoinDate,
    string? LastPurchase,
    string? InsuranceDate,
    double? VipDiscountPct,
    string? PrescriptionReminder)
    : ICanMaskPii<CustomerReportRowDto>
{
    public CustomerReportRowDto WithoutPii() => this with
    {
        Name = Name is null ? null : "***",
        Birthday = null,
        Address = null,
        HomePhone = null,
        OfficePhone = null,
        PrescriptionReminder = null,
    };
}

public sealed record CustomerReportPageDto(
    IReadOnlyList<CustomerReportRowDto> Items,
    int TotalCount);

public sealed record CustomerReportCountryDto(string Code, string Name);

public sealed record CustomerReportOptionsDto(
    IReadOnlyList<CustomerReportCountryDto> Countries,
    IReadOnlyList<string> LastNames);

public sealed record CustomerReportExportResult(string FileName, string ContentType, byte[] Content);

public enum CustomerReportExportFormat
{
    Text,
    Currency,
    Percent,
    Number,
}

public sealed record CustomerReportExportColumn(
    string Header,
    Func<CustomerReportRowDto, object?> Value,
    CustomerReportExportFormat Format = CustomerReportExportFormat.Text);

public interface ICustomerReportStore
{
    Task<CustomerReportPageDto> QueryAsync(
        CustomerReportKind kind,
        int days,
        bool includeZeroPurchase,
        string? country,
        string? lastName,
        int page,
        int pageSize,
        string? sortBy,
        string? sortDirection,
        CancellationToken cancellationToken);

    Task<CustomerReportOptionsDto> GetOptionsAsync(
        bool includeLastNames, CancellationToken cancellationToken);
}

public sealed record GetCustomerReportQuery(
    CustomerReportKind Kind,
    int Days = 30,
    bool IncludeZeroPurchase = true,
    string? Country = null,
    string? LastName = null,
    int Page = 1,
    int PageSize = 50,
    string? SortBy = null,
    string? SortDirection = null)
    : IQuery<CustomerReportPageDto>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.SalesOrderCreate };
}

public sealed class GetCustomerReportQueryValidator : AbstractValidator<GetCustomerReportQuery>
{
    public GetCustomerReportQueryValidator()
    {
        RuleFor(x => x.Kind).IsInEnum();
        RuleFor(x => x.Days).InclusiveBetween(0, 150);
        RuleFor(x => x.Country).MaximumLength(8);
        RuleFor(x => x.LastName).MaximumLength(40);
        RuleFor(x => x.Page).GreaterThan(0);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 200);
        RuleFor(x => x.SortBy).MaximumLength(40);
        RuleFor(x => x.SortDirection).Must(value =>
            value is null || value.Equals("asc", StringComparison.OrdinalIgnoreCase)
            || value.Equals("desc", StringComparison.OrdinalIgnoreCase));
    }
}

public sealed class GetCustomerReportHandler(
    ICustomerReportStore store, ICurrentPrincipal principal)
    : IRequestHandler<GetCustomerReportQuery, CustomerReportPageDto>
{
    public async Task<CustomerReportPageDto> Handle(
        GetCustomerReportQuery request, CancellationToken cancellationToken)
    {
        var result = await store.QueryAsync(
            request.Kind,
            request.Days,
            request.IncludeZeroPurchase,
            request.Country,
            request.LastName,
            request.Page,
            request.PageSize,
            request.SortBy,
            request.SortDirection,
            cancellationToken);
        return result with { Items = result.Items.MaskPii(principal) };
    }
}

public sealed record GetCustomerReportOptionsQuery
    : IQuery<CustomerReportOptionsDto>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.SalesOrderCreate };
}

public sealed class GetCustomerReportOptionsHandler(
    ICustomerReportStore store, ICurrentPrincipal principal)
    : IRequestHandler<GetCustomerReportOptionsQuery, CustomerReportOptionsDto>
{
    public Task<CustomerReportOptionsDto> Handle(
        GetCustomerReportOptionsQuery request, CancellationToken cancellationToken) =>
        // The legacy last-name picker exposes customer names; withhold it when
        // the operator cannot read customer PII.
        store.GetOptionsAsync(principal.HasPermission(PermissionNames.CustomerPii), cancellationToken);
}

public sealed record ExportCustomerReportQuery(
    CustomerReportKind Kind,
    int Days = 30,
    bool IncludeZeroPurchase = true,
    string? Country = null,
    string? LastName = null,
    string? SortBy = null,
    string? SortDirection = null)
    : IQuery<CustomerReportExportResult>, IHasPermissions
{
    public const string ContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.SalesOrderCreate };
}

public sealed class ExportCustomerReportQueryValidator : AbstractValidator<ExportCustomerReportQuery>
{
    public ExportCustomerReportQueryValidator()
    {
        RuleFor(x => x.Kind).IsInEnum();
        RuleFor(x => x.Days).InclusiveBetween(0, 150);
        RuleFor(x => x.Country).MaximumLength(8);
        RuleFor(x => x.LastName).MaximumLength(40);
        RuleFor(x => x.SortBy).MaximumLength(40);
        RuleFor(x => x.SortDirection).Must(value =>
            value is null || value.Equals("asc", StringComparison.OrdinalIgnoreCase)
            || value.Equals("desc", StringComparison.OrdinalIgnoreCase));
    }
}

public interface ICustomerReportExportWriter
{
    byte[] Write(
        string sheetName,
        IReadOnlyList<CustomerReportExportColumn> columns,
        IReadOnlyList<CustomerReportRowDto> rows);
}

public sealed class ExportCustomerReportHandler(
    ICustomerReportStore store,
    ICustomerReportExportWriter writer,
    ICurrentPrincipal principal)
    : IRequestHandler<ExportCustomerReportQuery, CustomerReportExportResult>
{
    public async Task<CustomerReportExportResult> Handle(
        ExportCustomerReportQuery request, CancellationToken cancellationToken)
    {
        // Export the whole filtered result, not just the grid's current page.
        var result = await store.QueryAsync(
            request.Kind,
            request.Days,
            request.IncludeZeroPurchase,
            request.Country,
            request.LastName,
            page: 1,
            pageSize: int.MaxValue,
            request.SortBy,
            request.SortDirection,
            cancellationToken);

        var rows = result.Items.MaskPii(principal);
        var content = writer.Write(
            CustomerReportColumns.Title(request.Kind),
            CustomerReportColumns.For(request.Kind),
            rows);
        return new CustomerReportExportResult(
            $"{CustomerReportColumns.Title(request.Kind)}.xlsx",
            ExportCustomerReportQuery.ContentType,
            content);
    }
}

/// <summary>Grid/export column sets mirrored from the legacy Crystal layouts.</summary>
public static class CustomerReportColumns
{
    public static string Title(CustomerReportKind kind) => kind switch
    {
        CustomerReportKind.BirthdayReminder => "Birthday Reminder",
        CustomerReportKind.CustomerListingActive => "Customer Listing (Active)",
        CustomerReportKind.CustomerListingGeneral => "Customer Listing (General)",
        CustomerReportKind.CustomerListingInactive => "Customer Listing (Inactive)",
        CustomerReportKind.InsuranceReminder => "Insurance Reminder",
        CustomerReportKind.PrescriptionReminder => "Prescription Reminder",
        CustomerReportKind.VipListingInactive => "VIP Listing (Inactive)",
        _ => kind.ToString(),
    };

    public static IReadOnlyList<CustomerReportExportColumn> For(CustomerReportKind kind) => kind switch
    {
        CustomerReportKind.BirthdayReminder =>
        [
            new("Customer No.", row => row.CustomerId, CustomerReportExportFormat.Number),
            new("VIP Card", row => row.VipCard),
            new("Year-to-date Purchase Amounts", row => row.NetPurchase, CustomerReportExportFormat.Currency),
            new("Name", row => row.Name),
            new("Birthday", row => row.Birthday),
            new("Address", row => row.Address),
            new("Home", row => row.HomePhone),
            new("Office", row => row.OfficePhone),
            new("JoinDate", row => row.JoinDate),
            new("Purchased Last On", row => row.LastPurchase),
        ],
        CustomerReportKind.InsuranceReminder =>
        [
            new("Customer No.", row => row.CustomerId, CustomerReportExportFormat.Number),
            new("VIP Card", row => row.VipCard),
            new("Year-to-date Purchase Amounts", row => row.NetPurchase, CustomerReportExportFormat.Currency),
            new("Name", row => row.Name),
            new("Address", row => row.Address),
            new("Home", row => row.HomePhone),
            new("Office", row => row.OfficePhone),
            new("JoinDate", row => row.JoinDate),
            new("Purchased Last On", row => row.LastPurchase),
            new("Insurance Date", row => row.InsuranceDate),
        ],
        CustomerReportKind.CustomerListingGeneral =>
        [
            new("Customer No.", row => row.CustomerId, CustomerReportExportFormat.Number),
            new("Country", row => row.Country),
            new("Birthday", row => row.Birthday),
            new("Name", row => row.Name),
            new("JoinDate", row => row.JoinDate),
            new("Address", row => row.Address),
            new("Last Purchase", row => row.LastPurchase),
            new("Purchase Amount", row => row.PurchaseAmount, CustomerReportExportFormat.Currency),
            new("Refund Amount", row => row.RefundAmount, CustomerReportExportFormat.Currency),
            new("Markdown Save", row => row.MarkdownSave, CustomerReportExportFormat.Currency),
            new("Coupon Save", row => row.CouponSave, CustomerReportExportFormat.Currency),
            new("Home", row => row.HomePhone),
            new("Office", row => row.OfficePhone),
            new("Card No", row => row.VipCard),
            new("Disc %", row => row.VipDiscountPct, CustomerReportExportFormat.Percent),
            new("Insurance Date", row => row.InsuranceDate),
            new("Prescription Reminder", row => row.PrescriptionReminder),
        ],
        _ =>
        [
            new("Customer No.", row => row.CustomerId, CustomerReportExportFormat.Number),
            new("VIP Card", row => row.VipCard),
            new("Year-to-date Purchase Amounts", row => row.NetPurchase, CustomerReportExportFormat.Currency),
            new("Name", row => row.Name),
            new("Address", row => row.Address),
            new("Home", row => row.HomePhone),
            new("Office", row => row.OfficePhone),
            new("JoinDate", row => row.JoinDate),
            new("Purchased Last On", row => row.LastPurchase),
        ],
    };
}
