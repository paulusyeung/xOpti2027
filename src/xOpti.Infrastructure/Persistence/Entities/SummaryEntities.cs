namespace xOpti.Infrastructure.Persistence.Entities;

/// <summary>Legacy monthly inventory summary cost layer (AppOLTP.bas).</summary>
public class InvtSummaryRow
{
    public string Sku { get; set; } = string.Empty;
    public int Year { get; set; }
    public int Month { get; set; }
    public DateTime FirstDateOfMonth { get; set; }
    public int? QtyCd { get; set; }
    public decimal? AmountCd { get; set; }
    public int? QtyRejected { get; set; }
    public decimal? AmountRejected { get; set; }
    public int? QtyAdjustedIncr { get; set; }
    public decimal? AmountAdjustedIncr { get; set; }
    public int? QtyAdjustedDecr { get; set; }
    public decimal? AmountAdjustedDecr { get; set; }
}

/// <summary>Legacy monthly category summary (AppOLTP.bas).</summary>
public class CategorySummaryRow
{
    public string DepartmentCode { get; set; } = string.Empty;
    public string ClassCode { get; set; } = string.Empty;
    public string CategoryCode { get; set; } = string.Empty;
    public int Year { get; set; }
    public int Month { get; set; }
    public DateTime FirstDateOfMonth { get; set; }
    public int? QtyCd { get; set; }
    public decimal? AmountCd { get; set; }
    public int? QtyRejected { get; set; }
    public decimal? AmountRejected { get; set; }
    public int? QtyAdjustedIncr { get; set; }
    public decimal? AmountAdjustedIncr { get; set; }
    public int? QtyAdjustedDecr { get; set; }
    public decimal? AmountAdjustedDecr { get; set; }
}
