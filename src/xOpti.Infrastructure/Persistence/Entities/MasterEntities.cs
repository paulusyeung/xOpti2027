using xOpti.Domain.Values;

namespace xOpti.Infrastructure.Persistence.Entities;

public class Inventory
{
    public string Sku { get; set; } = string.Empty;

    public string DepartmentCode { get; set; } = string.Empty;

    public string ClassCode { get; set; } = string.Empty;

    public string CategoryCode { get; set; } = string.Empty;

    public string SupplierCode { get; set; } = string.Empty;

    public string BrandCode { get; set; } = string.Empty;

    public string? MaterialCode { get; set; }

    public string? Model { get; set; }

    public string? Color { get; set; }

    public string? Size { get; set; }

    public int? Bridge { get; set; }

    public int? Temple { get; set; }

    public double? Sphere { get; set; }

    public double? Cylinder { get; set; }

    public double? Diameter { get; set; }

    public double? BaseCurve { get; set; }

    public string? Remarks { get; set; }

    public int? ReorderLevel { get; set; }

    public int? ReorderQty { get; set; }

    public string? Name { get; set; }

    public Money AverageCost { get; set; }

    public int QtyTotalOnHand { get; set; }

    public int? QtySaleOrder { get; set; }

    public int? QtyPurchaseOrder { get; set; }

    public int? QtyHolded { get; set; }

    public int? QtyInTransit { get; set; }

    public DateTimeOffset? DateLastIssued { get; set; }

    public DateTimeOffset? DateLastReceived { get; set; }

    public bool? RetailPriceFlag { get; set; }

    public bool? WholesalePriceFlag { get; set; }

    public bool? InventoryLotFlag { get; set; }
}

public class InvtLotRecord
{
    public string Sku { get; set; } = string.Empty;

    public string LotNo { get; set; } = string.Empty;

    public DateTimeOffset DateReceived { get; set; }

    public string SupplierCode { get; set; } = string.Empty;

    public int QtyPurchased { get; set; }

    public int QtyUsed { get; set; }

    public int QtyOnHand { get; set; }

    public Money UnitAmountPurchased { get; set; }

    public Money TotalAmountPurchased { get; set; }
}

public class Branch
{
    public string BranchCode { get; set; } = string.Empty;

    public string BranchName { get; set; } = string.Empty;

    public string? ContactPerson { get; set; }

    public string? JobTitle { get; set; }

    public string? Address1 { get; set; }

    public string? Address2 { get; set; }

    public string? City { get; set; }

    public string? Province { get; set; }

    public string? PostalCode { get; set; }

    public string? Country { get; set; }

    public string? Phone { get; set; }

    public string? Fax { get; set; }

    public bool? SummaryFlag { get; set; }
}

public class Customer
{
    public int Id { get; set; }

    public string? VipCode { get; set; }

    public string? FirstName { get; set; }

    public string? Initial { get; set; }

    public string? LastName { get; set; }

    public string? FullName { get; set; }

    public string? Salutation { get; set; }

    public DateTimeOffset? Birthday { get; set; }

    public string? HomeAddress { get; set; }

    public int HomeCity { get; set; }

    public string? HomeProvince { get; set; }

    public string? HomePostalCode { get; set; }

    public string? HomeCountry { get; set; }

    public string? HomePhone { get; set; }

    public string? HomeFax { get; set; }

    public string? Cellular { get; set; }

    public string? Email { get; set; }

    public string? BizCompanyName { get; set; }

    public string? BizJobTitle { get; set; }

    public string? BizAddress { get; set; }

    public int BizCity { get; set; }

    public string? BizProvince { get; set; }

    public string? BizPostalCode { get; set; }

    public string? BizCountry { get; set; }

    public string? BizPhone { get; set; }

    public string? BizFax { get; set; }

    public Money CreditLimit { get; set; }

    public string? PaymentTerms { get; set; }

    public double VipMarkDownPct { get; set; }

    public bool? SummaryFlag { get; set; }

    public bool? AccountingFlag { get; set; }

    public string? Remarks { get; set; }
}

public class Preference
{
    public string SerialNumber { get; set; } = string.Empty;

    public string Platform { get; set; } = string.Empty;

    public string ProductName { get; set; } = string.Empty;

    public DateTime? DateOfInstallation { get; set; }

    public string UserName { get; set; } = string.Empty;

    public string? UserAddress { get; set; }

    public int? UserCityCode { get; set; }

    public string? UserProvince { get; set; }

    public string? UserPostalCode { get; set; }

    public string? UserCountryCode { get; set; }

    public string? UserPhone { get; set; }

    public string? UserFax { get; set; }

    public string? UserContactPerson { get; set; }

    public string OwnerName { get; set; } = string.Empty;

    public string? OwnerAddress { get; set; }

    public int? OwnerCityCode { get; set; }

    public string? OwnerProvince { get; set; }

    public string? OwnerPostalCode { get; set; }

    public string? OwnerCountry { get; set; }

    public string? OwnerPhone { get; set; }

    public string? OwnerFax { get; set; }

    public string? OwnerContactPerson { get; set; }

    public string? GstNumber { get; set; }

    public string? PstNumber { get; set; }

    public double TaxARate { get; set; }

    public double TaxBRate { get; set; }

    public string? CountryCode { get; set; }

    public DateTime? FiscalPeriod { get; set; }

    public DateTime? CurrentMonth { get; set; }

    public int NextInvoiceNumber { get; set; }

    public int NextInvtControlNumber { get; set; }

    public int NumberOfUser { get; set; }

    public string BranchNumber { get; set; } = string.Empty;

    public int NextInvtSku { get; set; }

    public int NextSalesOrderNumber { get; set; }
}

public class PrefTxNumber
{
    public string TxPrefix { get; set; } = string.Empty;

    public int TxNextNumber { get; set; }

    public string Description { get; set; } = string.Empty;

    public string? Value { get; set; }

    public string? Remarks { get; set; }
}
