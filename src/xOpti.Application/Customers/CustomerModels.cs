using xOpti.Application.Authorization;

namespace xOpti.Application.Customers;

/// <summary>Search/list projection. Contact fields are masked without customer:pii.</summary>
public sealed record CustomerSummaryDto(
    int Id, string? VipCode, string? DisplayName, string? HomePhone, string? Email,
    string? HomeCity, string? AccountNumber, string? FirstName = null,
    string? LastName = null, string? BizPhone = null, string? Cellular = null,
    string? HomeAddress = null, string? Remarks = null)
    : ICanMaskPii<CustomerSummaryDto>
{
    public CustomerSummaryDto WithoutPii() => this with
    {
        DisplayName = DisplayName is null ? null : "***",
        HomePhone = null,
        Email = null,
        HomeCity = null,
        AccountNumber = null,
        FirstName = FirstName is null ? null : "***",
        LastName = LastName is null ? null : "***",
        BizPhone = null,
        Cellular = null,
        HomeAddress = HomeAddress is null ? null : "***",
        Remarks = null,
    };
}

/// <summary>Customer detail projection; protected fields are cleared without customer:pii.</summary>
public sealed record CustomerDetailDto(
    int Id, string? VipCode, string? Salutation, string? FirstName, string? Initial,
    string? LastName, string? FullName, DateTimeOffset? Birthday,
    string? HomeAddress, int HomeCity, string? HomeProvince, string? HomePostalCode,
    string? HomeCountry, string? HomePhone, string? HomeFax, string? Cellular, string? Email,
    string? BizCompanyName, string? BizJobTitle, string? BizAddress, int BizCity,
    string? BizProvince, string? BizPostalCode, string? BizCountry, string? BizPhone,
    string? BizFax, decimal CreditLimit, string? PaymentTerms, double VipMarkDownPct,
    bool? SummaryFlag, bool? AccountingFlag, string? Remarks,
    DateTimeOffset? JointDate = null,
    string? HomeCityName = null, string? HomeProvinceName = null,
    string? HomeCountryName = null, string? HomeCountryPhoneCode = null,
    string? HomeCityPhoneCode = null,
    string? BizCityName = null, string? BizProvinceName = null,
    string? BizCountryName = null, string? BizCountryPhoneCode = null,
    string? BizCityPhoneCode = null)
    : ICanMaskPii<CustomerDetailDto>
{
    public CustomerDetailDto WithoutPii() => this with
    {
        Salutation = null,
        FirstName = FirstName is null ? null : "***",
        Initial = null,
        LastName = LastName is null ? null : "***",
        FullName = FullName is null ? null : "***",
        Birthday = null,
        HomeAddress = null,
        HomeCity = 0,
        HomeProvince = null,
        HomePostalCode = null,
        HomeCountry = null,
        HomePhone = null,
        HomeFax = null,
        Cellular = null,
        Email = null,
        BizCompanyName = null,
        BizJobTitle = null,
        BizAddress = null,
        BizCity = 0,
        BizProvince = null,
        BizPostalCode = null,
        BizCountry = null,
        BizPhone = null,
        BizFax = null,
        Remarks = null,
        JointDate = null,
        HomeCityName = null,
        HomeProvinceName = null,
        HomeCountryName = null,
        HomeCountryPhoneCode = null,
        HomeCityPhoneCode = null,
        BizCityName = null,
        BizProvinceName = null,
        BizCountryName = null,
        BizCountryPhoneCode = null,
        BizCityPhoneCode = null,
    };
}

public sealed record CustomerAccountDto(
    int CustomerId, DateTimeOffset? JointDate,
    decimal TtlAmtPurchased, decimal TtlAmtRefund, decimal TtlAmtMrkdwnApplied,
    decimal TtlAmtCpnUsed, decimal YtdAmtPurchased, decimal YtdAmtRefund,
    decimal YtdAmtMrkdwnApplied, decimal YtdAmtCpnUsed, DateTimeOffset? LastPurchaseDate);

public sealed record CustomerMedicalDto(
    int CustomerId, DateTimeOffset? InsMaturityDate, string? CareCardNo,
    string? CareCardValidPeriod, string? CareCardType, bool? PrescriptionLensFlag,
    bool? PrescriptionContactFlag);

public sealed record CustomerPrescriptionSummaryDto(
    int CustomerId, string Type, DateTimeOffset? IssuedOn, int IssuedBy,
    string Summary);

public sealed record CustomerPrescriptionDetailDto(
    int CustomerId, string Type, DateTimeOffset? IssuedOn, int IssuedBy,
    double RightSphere, double RightCylinder, int RightAxis,
    double LeftSphere, double LeftCylinder, int LeftAxis,
    double? RightAdd, double? LeftAdd, double? RightPdDist, double? LeftPdDist,
    double? RightPrism, double? LeftPrism, string? Notes);

public sealed record CustomerViewDto(CustomerDetailDto Customer, int? ResolvedFrom);

public sealed record CustomerDuplicateDto(
    int Id, string? FullName, string? HomePhone, string? Email, string Reason)
    : ICanMaskPii<CustomerDuplicateDto>
{
    public CustomerDuplicateDto WithoutPii() => this with
    {
        FullName = FullName is null ? null : "***",
        HomePhone = null,
        Email = null,
    };
}

public sealed record CustomerBalanceDto(
    int CustomerId, decimal Charges, decimal Payments, decimal Refunds, decimal Balance,
    decimal CreditLimit, bool OverCreditLimit);

public sealed record CustomerPurchaseDto(
    string TxNumber, string TxType, DateTimeOffset DateOfEntry, decimal TotalSale,
    decimal TaxA, decimal TaxB, decimal TotalAmount, decimal Paid, string? Status,
    string? RefNumber, string? StatusText = null,
    string? SalesPerson = null, string? Particulars = null);

public enum SalesOrderStatus
{
    Draft = 0,
    Confirmed = 1,
    Cancelled = 2,
    Invoiced = 3,
}

public enum SalesInvoiceStatus
{
    Normal = 0,
    Refunded = -1,
}

/// <summary>Legacy tx_header.status labels, shared by history, statements and reports.</summary>
public static class SalesDocumentStatus
{
    private static readonly IReadOnlyDictionary<int, string> OrderLabels = new Dictionary<int, string>
    {
        [(int)SalesOrderStatus.Draft] = "Draft",
        [(int)SalesOrderStatus.Confirmed] = "Confirmed",
        [(int)SalesOrderStatus.Cancelled] = "Cancelled",
        [(int)SalesOrderStatus.Invoiced] = "Invoiced",
    };

    private static readonly IReadOnlyDictionary<int, string> InvoiceLabels = new Dictionary<int, string>
    {
        [(int)SalesInvoiceStatus.Normal] = "Normal",
        [(int)SalesInvoiceStatus.Refunded] = "Refunded",
    };

    public static string Describe(string? txType, string? status)
    {
        if (!int.TryParse(status, out var value)) return status ?? string.Empty;
        if (string.Equals(txType, "SA", StringComparison.OrdinalIgnoreCase))
        {
            return OrderLabels.TryGetValue(value, out var label) ? label : status!;
        }
        return InvoiceLabels.TryGetValue(value, out var invoiceLabel) ? invoiceLabel : status!;
    }
}

public sealed record CustomerHistoryDto(
    int CustomerId, IReadOnlyList<CustomerPurchaseDto> Items);

public sealed record CustomerStatementDto(
    int CustomerId, DateOnly From, DateOnly To, decimal OpeningBalance,
    decimal Charges, decimal Payments, decimal Refunds, decimal ClosingBalance,
    IReadOnlyList<CustomerPurchaseDto> Items, string? CustomerName = null);

public sealed record CustomerInput(
    string? VipCode, string? Salutation, string? FirstName, string? Initial,
    string? LastName, string? FullName, DateTimeOffset? Birthday,
    string? HomeAddress, int HomeCity, string? HomeProvince, string? HomePostalCode,
    string? HomeCountry, string? HomePhone, string? HomeFax, string? Cellular, string? Email,
    string? BizCompanyName, string? BizJobTitle, string? BizAddress, int BizCity,
    string? BizProvince, string? BizPostalCode, string? BizCountry, string? BizPhone,
    string? BizFax, decimal CreditLimit, string? PaymentTerms, double VipMarkDownPct,
    bool? SummaryFlag, bool? AccountingFlag, string? Remarks,
    DateTimeOffset? JointDate = null, string? InsMaturityDate = null);

public sealed record LocationOptionDto(string Key, string Name, string? Parent = null, string? PhoneCode = null);

public sealed record CustomerCodingOptionsDto(
    IReadOnlyList<LocationOptionDto> Cities,
    IReadOnlyList<LocationOptionDto> Provinces,
    IReadOnlyList<LocationOptionDto> Countries,
    IReadOnlyList<LocationOptionDto> Doctors);

public sealed record LegacyContactPrescriptionInput(
    DateTimeOffset? IssuedOn, int IssuedByDr,
    double RightPower, double RightCylinder, int RightAxis,
    double RightKReadingV, double RightKReadingH, double RightPalp, double RightCorn, double RightPupil,
    double LeftPower, double LeftCylinder, int LeftAxis,
    double LeftKReadingV, double LeftKReadingH, double LeftPalp, double LeftCorn, double LeftPupil,
    string? History, string? Medical, string? Allergy, string? Reason, string? Evaluation, string? Test);

public sealed record LegacyLensPrescriptionInput(
    DateTimeOffset? IssuedOn, int IssuedByDr,
    double RightSphere, double RightCylinder, int RightAxis,
    double RightPdDist, double RightPdNear, double RightPrism, double RightAdd, double RightPupil,
    double LeftSphere, double LeftCylinder, int LeftAxis,
    double LeftPdDist, double LeftPdNear, double LeftPrism, double LeftAdd, double LeftPupil);

public sealed record LegacyPrescriptionCodingInput(
    LegacyContactPrescriptionInput Contact, LegacyLensPrescriptionInput Lens);

public sealed record LegacyContactPrescriptionDto(
    DateTimeOffset? IssuedOn, int IssuedByDr, string? PrescriberName,
    double RightPower, double RightCylinder, int RightAxis,
    double RightKReadingV, double RightKReadingH, double RightPalp, double RightCorn, double RightPupil,
    double LeftPower, double LeftCylinder, int LeftAxis,
    double LeftKReadingV, double LeftKReadingH, double LeftPalp, double LeftCorn, double LeftPupil,
    string? History, string? Medical, string? Allergy, string? Reason, string? Evaluation, string? Test);

public sealed record LegacyLensPrescriptionDto(
    DateTimeOffset? IssuedOn, int IssuedByDr, string? PrescriberName,
    double RightSphere, double RightCylinder, int RightAxis,
    double RightPdDist, double RightPdNear, double RightPrism, double RightAdd, double RightPupil,
    double LeftSphere, double LeftCylinder, int LeftAxis,
    double LeftPdDist, double LeftPdNear, double LeftPrism, double LeftAdd, double LeftPupil);

public sealed record LegacyPrescriptionCodingDto(
    LegacyContactPrescriptionDto? Contact, LegacyLensPrescriptionDto? Lens);

public interface ICustomerStore
{
    Task<CustomerDetailDto?> GetAsync(int customerId, CancellationToken ct);
    Task<int?> ResolveCanonicalIdAsync(int customerId, CancellationToken ct);
    Task<IReadOnlyList<int>> ResolveGroupIdsAsync(int canonicalId, CancellationToken ct);
    Task<CustomerBalanceDto?> GetBalanceAsync(int canonicalId, CancellationToken ct);
    Task<IReadOnlyList<CustomerPurchaseDto>> GetHistoryAsync(
        IReadOnlyList<int> customerIds, DateOnly? from, DateOnly? to, CancellationToken ct);
    Task<(IReadOnlyList<CustomerSummaryDto> Items, bool HasMore, int TotalCount)> SearchAsync(
        string? search, int? afterId, int limit, int? page, string? sortBy,
        string? sortDirection, CancellationToken ct);
    Task<IReadOnlyList<CustomerDuplicateDto>> FindDuplicatesAsync(
        CustomerInput input, int? excludeCustomerId, CancellationToken ct);
    Task<int> CreateAsync(CustomerInput input, CancellationToken ct);
    Task UpdateAsync(int customerId, CustomerInput input, CancellationToken ct);
    Task<LegacyPrescriptionCodingDto> GetPrescriptionCodingAsync(int customerId, CancellationToken ct);
    Task SavePrescriptionCodingAsync(int customerId, LegacyPrescriptionCodingInput input, CancellationToken ct);
    Task SaveLensPrescriptionCodingAsync(
        int customerId, LegacyLensPrescriptionInput input, CancellationToken ct);
    Task SaveContactPrescriptionCodingAsync(
        int customerId, LegacyContactPrescriptionInput input, CancellationToken ct);
    Task MergeAsync(int sourceId, int targetId, string? phone, string? email, string? fullName,
        string reason, string? actor, CancellationToken ct);

    Task RetireAsync(int customerId, string reason, string? actor, CancellationToken ct);
}
