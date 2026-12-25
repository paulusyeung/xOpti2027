using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using xOpti.Infrastructure.Identity;
using xOpti.Infrastructure.Persistence.Entities;

namespace xOpti.Infrastructure.Persistence;

public class XOptiDbContext(DbContextOptions<XOptiDbContext> options)
    : IdentityDbContext<XoptiUser, XoptiRole, string>(options)
{
    public DbSet<TxHeader> TxHeaders => Set<TxHeader>();

    public DbSet<TxDetail> TxDetails => Set<TxDetail>();

    public DbSet<TxPayment> TxPayments => Set<TxPayment>();

    public DbSet<Inventory> InventoryItems => Set<Inventory>();

    public DbSet<InvtLotRecord> LotRecords => Set<InvtLotRecord>();

    public DbSet<Branch> Branches => Set<Branch>();

    public DbSet<Customer> Customers => Set<Customer>();

    public DbSet<Preference> Preferences => Set<Preference>();

    public DbSet<PrefTxNumber> PrefTxNumbers => Set<PrefTxNumber>();

    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    public DbSet<ReadModelState> ReadModelStates => Set<ReadModelState>();

    public DbSet<ReportRun> ReportRuns => Set<ReportRun>();

    public DbSet<AnalyticsSavedView> AnalyticsSavedViews => Set<AnalyticsSavedView>();

    public DbSet<IdempotencyRecord> IdempotencyRecords => Set<IdempotencyRecord>();

    public DbSet<SchemaBaseline> SchemaBaselines => Set<SchemaBaseline>();

    public DbSet<EntityRetirement> EntityRetirements => Set<EntityRetirement>();

    public DbSet<MenuAccessPolicy> MenuAccessPolicies => Set<MenuAccessPolicy>();

    public DbSet<CashSession> CashSessions => Set<CashSession>();

    public DbSet<CashCount> CashCounts => Set<CashCount>();

    public DbSet<CashMovement> CashMovements => Set<CashMovement>();

    public DbSet<CashSessionTransaction> CashSessionTransactions => Set<CashSessionTransaction>();

    public DbSet<CashDailyClose> CashDailyCloses => Set<CashDailyClose>();

    public DbSet<SalesRefundLine> SalesRefundLines => Set<SalesRefundLine>();

    public DbSet<SalesRefundTender> SalesRefundTenders => Set<SalesRefundTender>();

    public DbSet<CustomerAccount> CustomerAccounts => Set<CustomerAccount>();

    public DbSet<CustomerMedical> CustomerMedicals => Set<CustomerMedical>();

    public DbSet<CustomerPresLens> CustomerPresLenses => Set<CustomerPresLens>();

    public DbSet<CustomerPresContact> CustomerPresContacts => Set<CustomerPresContact>();

    public DbSet<CustomerAlias> CustomerAliases => Set<CustomerAlias>();

    public DbSet<SpectaclePrescriptionVersion> SpectaclePrescriptionVersions =>
        Set<SpectaclePrescriptionVersion>();

    public DbSet<ContactLensPrescriptionVersion> ContactLensPrescriptionVersions =>
        Set<ContactLensPrescriptionVersion>();

    public DbSet<MedicalNote> MedicalNotes => Set<MedicalNote>();

    public DbSet<PatientAttachment> PatientAttachments => Set<PatientAttachment>();

    public DbSet<TxSOrderCont> TxSOrderConts => Set<TxSOrderCont>();

    public DbSet<TxSOrderFrame> TxSOrderFrames => Set<TxSOrderFrame>();

    public DbSet<TxSOrderLens> TxSOrderLenses => Set<TxSOrderLens>();

    public DbSet<OpticalOrderEvent> OpticalOrderEvents => Set<OpticalOrderEvent>();

    public DbSet<OpticalOrderPrescription> OpticalOrderPrescriptions => Set<OpticalOrderPrescription>();

    public DbSet<InsurancePlan> InsurancePlans => Set<InsurancePlan>();

    public DbSet<CoverageRule> CoverageRules => Set<CoverageRule>();

    public DbSet<InsuranceMember> InsuranceMembers => Set<InsuranceMember>();

    public DbSet<InsuranceClaim> Claims => Set<InsuranceClaim>();

    public DbSet<ClaimLine> ClaimLines => Set<ClaimLine>();

    public DbSet<ClaimEvent> ClaimEvents => Set<ClaimEvent>();

    public DbSet<ClaimPayment> ClaimPayments => Set<ClaimPayment>();

    public DbSet<City> Cities => Set<City>();

    public DbSet<Province> Provinces => Set<Province>();

    public DbSet<Country> Countries => Set<Country>();

    public DbSet<Department> Departments => Set<Department>();

    public DbSet<Class> Classes => Set<Class>();

    public DbSet<Category> Categories => Set<Category>();

    public DbSet<Brand> Brands => Set<Brand>();

    public DbSet<Material> Materials => Set<Material>();

    public DbSet<TaxMethod> TaxMethods => Set<TaxMethod>();

    public DbSet<PaymentMethod> PaymentMethods => Set<PaymentMethod>();

    public DbSet<AddCode> AddCodes => Set<AddCode>();

    public DbSet<JobTitle> JobTitles => Set<JobTitle>();

    public DbSet<JobNature> JobNatures => Set<JobNature>();

    public DbSet<Salutation> Salutations => Set<Salutation>();

    public DbSet<Supplier> Suppliers => Set<Supplier>();

    public DbSet<SupplierContact> SupplierContacts => Set<SupplierContact>();

    public DbSet<Doctor> Doctors => Set<Doctor>();

    public DbSet<BranchInventory> BranchInventory => Set<BranchInventory>();

    public DbSet<RetailPrice> RetailPrices => Set<RetailPrice>();

    public DbSet<WholesalePrice> WholesalePrices => Set<WholesalePrice>();

    public DbSet<WholesaleAccount> WholesaleAccounts => Set<WholesaleAccount>();

    public DbSet<WholesalePriceList> WholesalePriceLists => Set<WholesalePriceList>();

    public DbSet<WholesalePriceListItem> WholesalePriceListItems => Set<WholesalePriceListItem>();

    public DbSet<WholesaleDocumentLine> WholesaleDocumentLines => Set<WholesaleDocumentLine>();

    public DbSet<WholesaleDocument> WholesaleDocuments => Set<WholesaleDocument>();

    public DbSet<WholesaleTender> WholesaleTenders => Set<WholesaleTender>();

    public DbSet<WholesaleBackorder> WholesaleBackorders => Set<WholesaleBackorder>();

    public DbSet<WholesaleReturnLine> WholesaleReturnLines => Set<WholesaleReturnLine>();

    public DbSet<BarCodePool> BarCodePool => Set<BarCodePool>();

    public DbSet<ClaimReceiptReportRow> ClaimReceiptReportRows => Set<ClaimReceiptReportRow>();

    public DbSet<TxSalePerson> TxSalePersons => Set<TxSalePerson>();

    public DbSet<TxSOrderAdd> TxSOrderAdds => Set<TxSOrderAdd>();

    public DbSet<TxSOrderExtra> TxSOrderExtras => Set<TxSOrderExtra>();

    public DbSet<InvtSTHeader> StockTakeHeaders => Set<InvtSTHeader>();

    public DbSet<InvtSTDetail> StockTakeDetails => Set<InvtSTDetail>();

    public DbSet<InvtSTImport> StockTakeImports => Set<InvtSTImport>();

    public DbSet<SupplierSummary> SupplierSummaries => Set<SupplierSummary>();

    public DbSet<InvtSummaryRow> InvtSummaries => Set<InvtSummaryRow>();

    public DbSet<CategorySummaryRow> CategorySummaries => Set<CategorySummaryRow>();

    public DbSet<Identity.LegacyStaffRow> LegacyStaff => Set<Identity.LegacyStaffRow>();

    public DbSet<Identity.LegacyUserRow> LegacyUsers => Set<Identity.LegacyUserRow>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        IdentityTables(builder);
        LegacyMapping.Configure(builder);
        PlatformMapping.Configure(builder);
        ReferenceMapping.Configure(builder);
        PosMapping.Configure(builder);
    }

    /// <summary>App-owned Identity tables follow the snake_case contract (asp_net_*).</summary>
    private static void IdentityTables(ModelBuilder builder)
    {
        builder.Entity<XoptiUser>(entity =>
        {
            entity.ToTable("asp_net_users");
            entity.Property(user => user.DisplayName).HasMaxLength(100);
            entity.Property(user => user.DefaultBranchCode).HasMaxLength(3);
        });
        builder.Entity<XoptiRole>().ToTable("asp_net_roles");
        builder.Entity<IdentityUserRole<string>>().ToTable("asp_net_user_roles");
        builder.Entity<IdentityUserClaim<string>>().ToTable("asp_net_user_claims");
        builder.Entity<IdentityUserLogin<string>>().ToTable("asp_net_user_logins");
        builder.Entity<IdentityRoleClaim<string>>().ToTable("asp_net_role_claims");
        builder.Entity<IdentityUserToken<string>>().ToTable("asp_net_user_tokens");
    }
}
