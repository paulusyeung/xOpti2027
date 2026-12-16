using xOpti.Application.Authorization;
using xOpti.Application.Common;
using xOpti.Application.Pipeline;

namespace xOpti.Application.Reporting;

/// <summary>
/// One open order in the shape of the legacy OLAP
/// "OlapOrderInProgress" record source: customer and order number,
/// Year/Quarter/Month/Day and the Gross Sale, Deposit and Balance
/// measures the pivot table aggregates.
/// </summary>
public sealed record OlapOrderInProgressRowDto(
    string Customer,
    string OrderNo,
    int Year,
    int Quarter,
    int Month,
    DateOnly Day,
    decimal GrossSale,
    decimal Deposit,
    decimal Balance);

public sealed record OlapOrderInProgressDto(
    DateOnly DateFrom,
    DateOnly DateTo,
    IReadOnlyList<OlapOrderInProgressRowDto> Rows,
    bool Truncated,
    int RowCap);

public interface IOlapOrderInProgressStore
{
    Task<OlapOrderInProgressDto> QueryAsync(
        DateOnly dateFrom, DateOnly dateTo, CancellationToken cancellationToken);
}

public sealed record GetOlapOrderInProgressQuery(DateOnly DateFrom, DateOnly DateTo)
    : IQuery<OlapOrderInProgressDto>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.ReportFinancial };
}

public sealed class GetOlapOrderInProgressHandler(IOlapOrderInProgressStore store)
    : IRequestHandler<GetOlapOrderInProgressQuery, OlapOrderInProgressDto>
{
    public Task<OlapOrderInProgressDto> Handle(
        GetOlapOrderInProgressQuery request, CancellationToken cancellationToken) =>
        store.QueryAsync(request.DateFrom, request.DateTo, cancellationToken);
}

/// <summary>The sample report period used when the page is first opened or reset.</summary>
public static class OlapOrderInProgressDefaults
{
    public static DateOnly From => new(2019, 12, 1);
    public static DateOnly To => new(2019, 12, 31);
}
