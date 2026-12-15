using xOpti.Application.Authorization;
using xOpti.Application.Common;
using xOpti.Application.Pipeline;

namespace xOpti.Application.Reporting;

/// <summary>
/// One sale line in the shape of the legacy OLAP "OlapSales" record
/// source: dimension names plus Year/Quarter/Month and the Qty, Cost,
/// Sales and Margin measures the pivot table aggregates. Margin is
/// Sales minus Cost for the line; the Ratio measure in the legacy
/// grid is a calculated field (Margin*100/Sales) applied by the pivot
/// component to its aggregated cells, not sent from the server.
/// </summary>
public sealed record OlapSalesByCostRowDto(
    string Department,
    string Class,
    string Category,
    string Supplier,
    string Brand,
    string Model,
    string Color,
    string Size,
    int Year,
    int Quarter,
    int Month,
    int Qty,
    decimal Cost,
    decimal Sales,
    decimal Margin);

public sealed record OlapSalesByCostDto(
    DateOnly DateFrom,
    DateOnly DateTo,
    IReadOnlyList<OlapSalesByCostRowDto> Rows,
    bool Truncated,
    int RowCap);

public interface IOlapSalesByCostStore
{
    Task<OlapSalesByCostDto> QueryAsync(
        DateOnly dateFrom, DateOnly dateTo, CancellationToken cancellationToken);
}

public sealed record GetOlapSalesByCostQuery(DateOnly DateFrom, DateOnly DateTo)
    : IQuery<OlapSalesByCostDto>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.ReportFinancial };
}

public sealed class GetOlapSalesByCostHandler(IOlapSalesByCostStore store)
    : IRequestHandler<GetOlapSalesByCostQuery, OlapSalesByCostDto>
{
    public Task<OlapSalesByCostDto> Handle(
        GetOlapSalesByCostQuery request, CancellationToken cancellationToken) =>
        store.QueryAsync(request.DateFrom, request.DateTo, cancellationToken);
}

/// <summary>The sample report period used when the page is first opened or reset.</summary>
public static class OlapSalesByCostDefaults
{
    public static DateOnly From => new(2019, 12, 1);
    public static DateOnly To => new(2019, 12, 31);
}
