using xOpti.Application.Authorization;
using xOpti.Application.Common;
using xOpti.Application.Pipeline;

namespace xOpti.Application.Reporting;

public sealed record OrdersByOrderNoRowDto(
    string RowKind,
    string SortOrder,
    string OrderNumber,
    string Date,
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

public sealed record OrdersByOrderNoDto(
    string TxNumberFrom,
    string TxNumberTo,
    IReadOnlyList<OrdersByOrderNoRowDto> Rows,
    decimal TotalOrderAmount,
    decimal TotalDepositReceived,
    decimal TotalBalanceDue,
    decimal TotalSalesAmount,
    decimal TotalSalesDeposit,
    int OrderCount,
    int VoidCount,
    decimal AverageGrossSalesPerOrder,
    decimal GrossSalesTotal);

public interface IOrdersByOrderNoReportStore
{
    Task<OrdersByOrderNoDto> QueryAsync(
        string txNumberFrom, string txNumberTo, CancellationToken cancellationToken);
}

public sealed record GetOrdersByOrderNoQuery(string TxNumberFrom, string TxNumberTo)
    : IQuery<OrdersByOrderNoDto>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.ReportFinancial };
}

public sealed class GetOrdersByOrderNoHandler(IOrdersByOrderNoReportStore store)
    : IRequestHandler<GetOrdersByOrderNoQuery, OrdersByOrderNoDto>
{
    public Task<OrdersByOrderNoDto> Handle(
        GetOrdersByOrderNoQuery request, CancellationToken cancellationToken) =>
        store.QueryAsync(request.TxNumberFrom, request.TxNumberTo, cancellationToken);
}

public sealed record ExportOrdersByOrderNoQuery(string TxNumberFrom, string TxNumberTo)
    : IQuery<OrdersByOrderNoExportResult>, IHasPermissions
{
    public const string ContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    public const string FileName = "Orders Report (By Order No.).xlsx";

    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.ReportFinancial };
}

public sealed record OrdersByOrderNoExportResult(
    string FileName, string ContentType, byte[] Content);

public interface IOrdersByOrderNoExportWriter
{
    byte[] Write(OrdersByOrderNoDto report);
}

public sealed class ExportOrdersByOrderNoHandler(
    IOrdersByOrderNoReportStore store,
    IOrdersByOrderNoExportWriter writer)
    : IRequestHandler<ExportOrdersByOrderNoQuery, OrdersByOrderNoExportResult>
{
    public async Task<OrdersByOrderNoExportResult> Handle(
        ExportOrdersByOrderNoQuery request, CancellationToken cancellationToken)
    {
        var report = await store.QueryAsync(
            request.TxNumberFrom, request.TxNumberTo, cancellationToken);
        var content = writer.Write(report);
        return new OrdersByOrderNoExportResult(
            ExportOrdersByOrderNoQuery.FileName,
            ExportOrdersByOrderNoQuery.ContentType,
            content);
    }
}

/// <summary>
/// The sample order-number range used when the page is first opened or
/// reset (the range printed on the sample report).
/// </summary>
public static class OrdersByOrderNoDefaults
{
    public const string From = "SA160170";
    public const string To = "SA160180";
}
