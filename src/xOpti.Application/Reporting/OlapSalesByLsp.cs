using xOpti.Application.Authorization;
using xOpti.Application.Common;
using xOpti.Application.Pipeline;

namespace xOpti.Application.Reporting;

/// <summary>
/// One sale line in the shape of the legacy OLAP "OlapSalesLSP" record
/// source: dimension names plus Year/Month/Quarter and the Qty, LSP,
/// Sales and Margin measures the pivot table aggregates. LSP cost is
/// qty × unit LSP and Margin is Sales minus LSP cost for the line;
/// the Ratio measure in the legacy grid is a calculated field
/// (Margin*100/Sales) applied by the pivot component to its
/// aggregated cells, not sent from the server.
/// </summary>
public sealed record OlapSalesByLspRowDto(
    string Department,
    string Class,
    string Category,
    string Supplier,
    string Brand,
    string Model,
    string Color,
    string Size,
    int Year,
    int Month,
    int Quarter,
    int Qty,
    decimal Lsp,
    decimal Sales,
    decimal Margin);

public sealed record OlapSalesByLspDto(
    DateOnly DateFrom,
    DateOnly DateTo,
    IReadOnlyList<OlapSalesByLspRowDto> Rows,
    bool Truncated,
    int RowCap);

public interface IOlapSalesByLspStore
{
    Task<OlapSalesByLspDto> QueryAsync(
        DateOnly dateFrom, DateOnly dateTo, CancellationToken cancellationToken);
}

public sealed record GetOlapSalesByLspQuery(DateOnly DateFrom, DateOnly DateTo)
    : IQuery<OlapSalesByLspDto>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.ReportFinancial };
}

public sealed class GetOlapSalesByLspHandler(IOlapSalesByLspStore store)
    : IRequestHandler<GetOlapSalesByLspQuery, OlapSalesByLspDto>
{
    public Task<OlapSalesByLspDto> Handle(
        GetOlapSalesByLspQuery request, CancellationToken cancellationToken) =>
        store.QueryAsync(request.DateFrom, request.DateTo, cancellationToken);
}

/// <summary>The sample report period used when the page is first opened or reset.</summary>
public static class OlapSalesByLspDefaults
{
    public static DateOnly From => new(2019, 12, 1);
    public static DateOnly To => new(2019, 12, 31);
}
