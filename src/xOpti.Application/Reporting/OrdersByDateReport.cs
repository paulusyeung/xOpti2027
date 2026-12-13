using xOpti.Application.Authorization;
using xOpti.Application.Common;
using xOpti.Application.Pipeline;

namespace xOpti.Application.Reporting;

public sealed record OrdersByDateRowDto(
    string RowKind,
    string SortOrder,
    string Date,
    string OrderNumber,
    string StaffCode,
    string Particulars,
    IReadOnlyList<string> Skus,
    string DepositMethod,
    string InvoiceNumber,
    decimal OrderAmount,
    decimal DepositReceived,
    decimal BalanceDue,
    decimal SalesAmount,
    decimal SalesDeposit);

public sealed record OrdersByDateDto(
    DateOnly DateFrom,
    DateOnly DateTo,
    IReadOnlyList<OrdersByDateRowDto> Rows,
    decimal TotalOrderAmount,
    decimal TotalDepositReceived,
    decimal TotalBalanceDue,
    decimal TotalSalesAmount,
    decimal TotalSalesDeposit,
    int OrderCount,
    int VoidCount,
    decimal AverageGrossSalesPerOrder,
    decimal GrossSalesTotal);

public interface IOrdersByDateReportStore
{
    Task<OrdersByDateDto> QueryAsync(
        DateOnly dateFrom, DateOnly dateTo, CancellationToken cancellationToken);
}

public sealed record GetOrdersByDateQuery(DateOnly DateFrom, DateOnly DateTo)
    : IQuery<OrdersByDateDto>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.ReportFinancial };
}

public sealed class GetOrdersByDateHandler(IOrdersByDateReportStore store)
    : IRequestHandler<GetOrdersByDateQuery, OrdersByDateDto>
{
    public Task<OrdersByDateDto> Handle(
        GetOrdersByDateQuery request, CancellationToken cancellationToken) =>
        store.QueryAsync(request.DateFrom, request.DateTo, cancellationToken);
}

public sealed record ExportOrdersByDateQuery(DateOnly DateFrom, DateOnly DateTo)
    : IQuery<OrdersByDateExportResult>, IHasPermissions
{
    public const string ContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    public const string FileName = "Orders Report (By Date).xlsx";

    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.ReportFinancial };
}

public sealed record OrdersByDateExportResult(
    string FileName, string ContentType, byte[] Content);

public interface IOrdersByDateExportWriter
{
    byte[] Write(OrdersByDateDto report);
}

public sealed class ExportOrdersByDateHandler(
    IOrdersByDateReportStore store,
    IOrdersByDateExportWriter writer)
    : IRequestHandler<ExportOrdersByDateQuery, OrdersByDateExportResult>
{
    public async Task<OrdersByDateExportResult> Handle(
        ExportOrdersByDateQuery request, CancellationToken cancellationToken)
    {
        var report = await store.QueryAsync(request.DateFrom, request.DateTo, cancellationToken);
        var content = writer.Write(report);
        return new OrdersByDateExportResult(
            ExportOrdersByDateQuery.FileName,
            ExportOrdersByDateQuery.ContentType,
            content);
    }
}

/// <summary>The sample report period used when the page is first opened or reset.</summary>
public static class OrdersByDateDefaults
{
    public static DateOnly From => new(2019, 12, 1);
    public static DateOnly To => new(2019, 12, 31);
}
