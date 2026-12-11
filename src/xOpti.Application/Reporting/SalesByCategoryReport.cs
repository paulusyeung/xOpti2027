using xOpti.Application.Authorization;
using xOpti.Application.Common;
using xOpti.Application.Pipeline;

namespace xOpti.Application.Reporting;

public sealed record SalesByCategoryRowDto(
    string RowKind,
    string SortOrder,
    string GoodsAndServices,
    decimal Quantity,
    decimal Sales,
    decimal Cost,
    decimal Margin,
    decimal GrossMarginPercent);

public sealed record SalesByCategoryDto(
    IReadOnlyList<SalesByCategoryRowDto> Rows,
    decimal TotalQuantity,
    decimal TotalSales,
    decimal TotalCost,
    decimal TotalMargin);

public interface ISalesByCategoryStore
{
    Task<SalesByCategoryDto> QueryAsync(CancellationToken cancellationToken);
}

public sealed record GetSalesByCategoryQuery()
    : IQuery<SalesByCategoryDto>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.ReportFinancial };
}

public sealed class GetSalesByCategoryHandler(ISalesByCategoryStore store)
    : IRequestHandler<GetSalesByCategoryQuery, SalesByCategoryDto>
{
    public Task<SalesByCategoryDto> Handle(
        GetSalesByCategoryQuery request, CancellationToken cancellationToken) =>
        store.QueryAsync(cancellationToken);
}

public sealed record ExportSalesByCategoryQuery()
    : IQuery<SalesByCategoryExportResult>, IHasPermissions
{
    public const string ContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    public const string FileName = "Sales by Category.xlsx";

    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.ReportFinancial };
}

public sealed record SalesByCategoryExportResult(
    string FileName, string ContentType, byte[] Content);

public interface ISalesByCategoryExportWriter
{
    byte[] Write(SalesByCategoryDto report);
}

public sealed class ExportSalesByCategoryHandler(
    ISalesByCategoryStore store,
    ISalesByCategoryExportWriter writer)
    : IRequestHandler<ExportSalesByCategoryQuery, SalesByCategoryExportResult>
{
    public async Task<SalesByCategoryExportResult> Handle(
        ExportSalesByCategoryQuery request, CancellationToken cancellationToken)
    {
        var report = await store.QueryAsync(cancellationToken);
        var content = writer.Write(report);
        return new SalesByCategoryExportResult(
            ExportSalesByCategoryQuery.FileName,
            ExportSalesByCategoryQuery.ContentType,
            content);
    }
}
