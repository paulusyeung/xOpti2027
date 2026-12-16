using Microsoft.EntityFrameworkCore;
using xOpti.Application.Reporting;
using xOpti.Infrastructure.Persistence;

namespace xOpti.Infrastructure.Repositories;

/// <summary>
/// OLAP Order In Progress feed: open SA sales orders from the legacy
/// "OlapOrderInProgress" record source (OLAPOrderInProgress.Frm),
/// selected by header date range. Replicates the migrated
/// public.olap_order_in_progress view over the base tables: customer
/// name and phone, order number, date parts and the Gross Sale,
/// Deposit and Balance measures. The pivot component aggregates these
/// rows into the legacy Year/Quarter/Month/Day × Customer/Order No
/// layout.
/// </summary>
public sealed class EfOlapOrderInProgressStore(XOptiDbContext context) : IOlapOrderInProgressStore
{
    internal const int RowCap = 20_000;

    private const string DetailSql = """
        SELECT DISTINCT
               concat_ws(' (H): ', c.full_name, c.home_phone) AS "customer",
               h.tx_number AS "order_no",
               EXTRACT(YEAR FROM h.date_of_entry)::int AS "year",
               EXTRACT(QUARTER FROM h.date_of_entry)::int AS "quarter",
               EXTRACT(MONTH FROM h.date_of_entry)::int AS "month",
               h.date_of_entry::date AS "day",
               COALESCE(h.gross_sale, 0) AS "gross_sale",
               COALESCE(h.this_paid, 0) AS "deposit",
               COALESCE(h.gross_sale, 0) - COALESCE(h.this_paid, 0) AS "balance"
        FROM public.customer AS c
        INNER JOIN public.tx_header AS h ON c.id = h.customer_id
        WHERE h.tx_type = 'SA' AND h.status = '1'
          AND h.date_of_entry >= {0} AND h.date_of_entry < {1}
        ORDER BY "day", "order_no"
        LIMIT {2}
        """;

    public async Task<OlapOrderInProgressDto> QueryAsync(
        DateOnly dateFrom, DateOnly dateTo, CancellationToken cancellationToken)
    {
        if (dateFrom > dateTo) (dateFrom, dateTo) = (dateTo, dateFrom);

        var rows = await context.Database
            .SqlQueryRaw<DetailRow>(DetailSql, dateFrom, dateTo.AddDays(1), RowCap + 1)
            .ToListAsync(cancellationToken);

        var truncated = rows.Count > RowCap;
        if (truncated) rows.RemoveAt(rows.Count - 1);

        return new OlapOrderInProgressDto(
            dateFrom, dateTo,
            rows.Select(row => new OlapOrderInProgressRowDto(
                row.Customer, row.OrderNo,
                row.Year, row.Quarter, row.Month, row.Day,
                row.GrossSale, row.Deposit, row.Balance)).ToList(),
            truncated, RowCap);
    }

    private sealed class DetailRow
    {
        public string Customer { get; set; } = string.Empty;
        public string OrderNo { get; set; } = string.Empty;
        public int Year { get; set; }
        public int Quarter { get; set; }
        public int Month { get; set; }
        public DateOnly Day { get; set; }
        public decimal GrossSale { get; set; }
        public decimal Deposit { get; set; }
        public decimal Balance { get; set; }
    }
}
