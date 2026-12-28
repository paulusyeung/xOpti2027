using Microsoft.EntityFrameworkCore;
using xOpti.Infrastructure.Persistence.Entities;

namespace xOpti.Infrastructure.Persistence;

/// <summary>
/// Mapping for the migrated reference tables. Every table is excluded from EF
/// migrations; the canonical DDL remains tools/legacy-migration/schema.
/// </summary>
public static class ReferenceMapping
{
    public static void Configure(ModelBuilder mb)
    {
        mb.Entity<City>(e =>
        {
            e.ToTable("city", t => t.ExcludeFromMigrations());
            e.HasKey(x => x.Code);
            e.Property(x => x.Code).HasColumnName("code");
            e.Property(x => x.CityName).HasColumnName("city_name");
            e.Property(x => x.ProvinceCode).HasColumnName("province_code");
            e.Property(x => x.CountryCode).HasColumnName("country_code");
            e.Property(x => x.CityPhoneCode).HasColumnName("city_phone_code");
        });

        mb.Entity<Province>(e =>
        {
            e.ToTable("province", t => t.ExcludeFromMigrations());
            e.HasKey(x => x.ProvinceCode);
            e.Property(x => x.ProvinceCode).HasColumnName("province_code");
            e.Property(x => x.ProvinceName).HasColumnName("province_name");
        });

        mb.Entity<Country>(e =>
        {
            e.ToTable("country", t => t.ExcludeFromMigrations());
            e.HasKey(x => x.CountryCode);
            e.Property(x => x.CountryCode).HasColumnName("country_code");
            e.Property(x => x.CountryName).HasColumnName("country_name");
            e.Property(x => x.CountryPhoneCode).HasColumnName("country_phone_code");
        });

        mb.Entity<Department>(e =>
        {
            e.ToTable("department", t => t.ExcludeFromMigrations());
            e.HasKey(x => x.DepartmentCode);
            e.Property(x => x.DepartmentCode).HasColumnName("department_code");
            e.Property(x => x.DepartmentName).HasColumnName("department_name");
            e.Property(x => x.SummaryFlag).HasColumnName("summary_flag");
        });

        mb.Entity<Class>(e =>
        {
            e.ToTable("class", t => t.ExcludeFromMigrations());
            e.HasKey(x => new { x.Department, x.ClassCode });
            e.Property(x => x.Department).HasColumnName("department");
            e.Property(x => x.ClassCode).HasColumnName("class_code");
            e.Property(x => x.ClassName).HasColumnName("class_name");
            e.Property(x => x.SummaryFlag).HasColumnName("summary_flag");
        });

        mb.Entity<Category>(e =>
        {
            e.ToTable("category", t => t.ExcludeFromMigrations());
            e.HasKey(x => new { x.DepartmentCode, x.ClassCode, x.CategoryCode });
            e.Property(x => x.DepartmentCode).HasColumnName("department_code");
            e.Property(x => x.ClassCode).HasColumnName("class_code");
            e.Property(x => x.CategoryCode).HasColumnName("category_code");
            e.Property(x => x.CategoryName).HasColumnName("category_name");
            e.Property(x => x.CostingMethod).HasColumnName("costing_method");
            e.Property(x => x.InventoryMethod).HasColumnName("inventory_method");
            e.Property(x => x.TaxMethod).HasColumnName("tax_method");
            e.Property(x => x.SummaryFlag).HasColumnName("summary_flag");
        });

        mb.Entity<Brand>(e =>
        {
            e.ToTable("brand", t => t.ExcludeFromMigrations());
            e.HasKey(x => x.BrandCode);
            e.Property(x => x.BrandCode).HasColumnName("brand_code");
            e.Property(x => x.BrandDescription).HasColumnName("brand_description");
        });

        mb.Entity<Material>(e =>
        {
            e.ToTable("material", t => t.ExcludeFromMigrations());
            e.HasKey(x => x.MaterialCode);
            e.Property(x => x.MaterialCode).HasColumnName("material_code");
            e.Property(x => x.MaterialDescription).HasColumnName("material_description");
        });

        mb.Entity<CostingMethod>(e =>
        {
            e.ToTable("costing_method", t => t.ExcludeFromMigrations());
            e.HasKey(x => x.CostingCode);
            e.Property(x => x.CostingCode).HasColumnName("costing_code");
            e.Property(x => x.CostingName).HasColumnName("costing_name");
        });

        mb.Entity<InventoryMethod>(e =>
        {
            e.ToTable("invt_method", t => t.ExcludeFromMigrations());
            e.HasKey(x => x.InventoryMethodCode);
            e.Property(x => x.InventoryMethodCode).HasColumnName("invt_method_code");
            e.Property(x => x.InventoryMethodName).HasColumnName("invt_method_name");
        });

        mb.Entity<TaxMethod>(e =>
        {
            e.ToTable("tax_method", t => t.ExcludeFromMigrations());
            e.HasKey(x => x.TaxCode);
            e.Property(x => x.TaxCode).HasColumnName("tax_code");
            e.Property(x => x.TaxName).HasColumnName("tax_name");
        });

        mb.Entity<AddCode>(e =>
        {
            e.ToTable("add", t => t.ExcludeFromMigrations());
            e.HasKey(x => x.AddCodeValue);
            e.Property(x => x.AddCodeValue).HasColumnName("add_code");
            e.Property(x => x.AddDescription).HasColumnName("add_description");
        });

        mb.Entity<JobTitle>(e =>
        {
            e.ToTable("job_title", t => t.ExcludeFromMigrations());
            e.HasKey(x => x.JobTitleCode);
            e.Property(x => x.JobTitleCode).HasColumnName("job_title_code");
            e.Property(x => x.JobTitleName).HasColumnName("job_title");
        });

        mb.Entity<JobNature>(e =>
        {
            e.ToTable("job_nature", t => t.ExcludeFromMigrations());
            e.HasKey(x => x.Code);
            e.Property(x => x.Code).HasColumnName("code");
            e.Property(x => x.Name).HasColumnName("name");
        });

        mb.Entity<Salutation>(e =>
        {
            e.ToTable("salutation", t => t.ExcludeFromMigrations());
            e.HasKey(x => x.Value);
            e.Property(x => x.Value).HasColumnName("salutation");
        });

        mb.Entity<Supplier>(e =>
        {
            e.ToTable("supplier", t => t.ExcludeFromMigrations());
            e.HasKey(x => x.SupplierCode);
            e.Property(x => x.SupplierCode).HasColumnName("supplier_code");
            e.Property(x => x.SupplierName).HasColumnName("supplier_name");
            e.Property(x => x.CityCode).HasColumnName("city");
            e.Property(x => x.Province).HasColumnName("province");
            e.Property(x => x.Country).HasColumnName("country");
            e.Property(x => x.Phone).HasColumnName("phone_gen_voice");
            e.Property(x => x.ContactPerson).HasColumnName("contact_person");
            e.Property(x => x.CreditLimit).HasColumnName("credit_limit");
            e.Property(x => x.PaymentTerms).HasColumnName("payment_terms");
            e.Property(x => x.Address).HasColumnName("address");
            e.Property(x => x.PostCode).HasColumnName("post_code");
            e.Property(x => x.PhoneGenFax).HasColumnName("phone_gen_fax");
            e.Property(x => x.PhoneAcDeptExt).HasColumnName("phone_ac_dept_ext");
            e.Property(x => x.PhoneAcDeptFax).HasColumnName("phone_ac_dept_fax");
            e.Property(x => x.PhoneSaleExt).HasColumnName("phone_sale_ext");
            e.Property(x => x.PhoneSaleFax).HasColumnName("phone_sale_fax");
            e.Property(x => x.PhoneServiceExt).HasColumnName("phone_service_ext");
            e.Property(x => x.PhoneServiceFax).HasColumnName("phone_service_fax");
            e.Property(x => x.AccountNo).HasColumnName("account_no");
            e.Property(x => x.DateStarted).HasColumnName("date_started").HasConversion(Converters.UtcTimestampNullable);
            e.Property(x => x.Remarks).HasColumnName("remarks");
            e.Property(x => x.GstNumber).HasColumnName("gst_number");
            e.Property(x => x.PstNumber).HasColumnName("pst_number");
            e.Property(x => x.TollFreePhone1).HasColumnName("toll_free_phone1");
            e.Property(x => x.TollFreePhone2).HasColumnName("toll_free_phone2");
            e.Property(x => x.TollFreeFax1).HasColumnName("toll_free_fax1");
            e.Property(x => x.TollFreeFax2).HasColumnName("toll_free_fax2");
        });

        mb.Entity<SupplierContact>(e =>
        {
            e.ToTable("supplier_contact_person", t => t.ExcludeFromMigrations());
            e.HasKey(x => new { x.SupCode, x.FirstName, x.Initial, x.LastName });
            e.Property(x => x.SupCode).HasColumnName("sup_code");
            e.Property(x => x.FirstName).HasColumnName("first_name");
            e.Property(x => x.Initial).HasColumnName("initial");
            e.Property(x => x.LastName).HasColumnName("last_name");
            e.Property(x => x.FullName).HasColumnName("full_name");
            e.Property(x => x.JobTitle).HasColumnName("job_title");
            e.Property(x => x.PhoneGeneralVoice).HasColumnName("phone_general_voice");
            e.Property(x => x.PhoneMobile).HasColumnName("phone_mobile");
        });

        mb.Entity<Doctor>(e =>
        {
            e.ToTable("doctor", t => t.ExcludeFromMigrations());
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.DoctorName).HasColumnName("doctor_name");
            e.Property(x => x.Address).HasColumnName("address");
            e.Property(x => x.CityCode).HasColumnName("city");
            e.Property(x => x.Province).HasColumnName("province");
            e.Property(x => x.Country).HasColumnName("country");
            e.Property(x => x.Phone).HasColumnName("phone");
            e.Property(x => x.PostalCode).HasColumnName("postal_code");
            e.Property(x => x.Fax).HasColumnName("fax");
            e.Property(x => x.Emergency).HasColumnName("emergency");
        });

        mb.Entity<InvtSTHeader>(e =>
        {
            e.ToTable("invt_st_header", t => t.ExcludeFromMigrations());
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
            e.Property(x => x.Name).HasColumnName("name");
            e.Property(x => x.DateOfCreation).HasColumnName("date_of_creation")
                .HasColumnType("timestamp without time zone");
            e.Property(x => x.DateOfUpdate).HasColumnName("date_of_update")
                .HasColumnType("timestamp without time zone");
            e.Property(x => x.DateOfPurge).HasColumnName("date_of_purge")
                .HasColumnType("timestamp without time zone");
            e.Property(x => x.Status).HasColumnName("status");
        });

        mb.Entity<InvtSTDetail>(e =>
        {
            e.ToTable("invt_st_details", t => t.ExcludeFromMigrations());
            e.HasKey(x => new { x.HeaderId, x.Sku });
            e.Property(x => x.HeaderId).HasColumnName("header_id");
            e.Property(x => x.Sku).HasColumnName("sku");
            e.Property(x => x.ComputerQty).HasColumnName("computer_qty");
            e.Property(x => x.PhysicalQty).HasColumnName("physical_qty");
            e.Property(x => x.DiffQty).HasColumnName("diff_qty");
            e.Property(x => x.AverageCost).HasColumnName("average_cost");
        });

        mb.Entity<InvtSTImport>(e =>
        {
            e.ToTable("invt_st_import", t => t.ExcludeFromMigrations());
            e.HasKey(x => new { x.HeaderId, x.Sku });
            e.Property(x => x.HeaderId).HasColumnName("header_id");
            e.Property(x => x.Sku).HasColumnName("sku");
            e.Property(x => x.Qty).HasColumnName("qty");
            e.Property(x => x.Status).HasColumnName("status");
        });

        mb.Entity<SupplierSummary>(e =>
        {
            e.ToTable("supplier_summary", t => t.ExcludeFromMigrations());
            e.HasKey(x => new { x.SupplierCode, x.Year, x.Month, x.FirstDateOfMonth });
            e.Property(x => x.SupplierCode).HasColumnName("supplier_code");
            e.Property(x => x.Year).HasColumnName("year");
            e.Property(x => x.Month).HasColumnName("month");
            e.Property(x => x.FirstDateOfMonth).HasColumnName("first_date_of_month")
                .HasColumnType("timestamp without time zone");
            e.Property(x => x.QtyPurchased).HasColumnName("qty_purchased");
            e.Property(x => x.AmountPurchased).HasColumnName("amt_purchased");
            e.Property(x => x.QtyRejected).HasColumnName("qty_rejected");
            e.Property(x => x.AmountRejected).HasColumnName("amt_rejected");
        });

        mb.Entity<InvtSummaryRow>(e =>
        {
            e.ToTable("invt_summary", t => t.ExcludeFromMigrations());
            e.HasKey(x => new { x.Sku, x.Year, x.Month, x.FirstDateOfMonth });
            e.Property(x => x.Sku).HasColumnName("sku");
            e.Property(x => x.Year).HasColumnName("year");
            e.Property(x => x.Month).HasColumnName("month");
            e.Property(x => x.FirstDateOfMonth).HasColumnName("first_date_of_month")
                .HasColumnType("timestamp without time zone");
            e.Property(x => x.QtyCd).HasColumnName("qty_cd");
            e.Property(x => x.AmountCd).HasColumnName("amt_cd");
            e.Property(x => x.QtyRejected).HasColumnName("qty_rejected");
            e.Property(x => x.AmountRejected).HasColumnName("amt_rejected");
            e.Property(x => x.QtyAdjustedIncr).HasColumnName("qty_adj_incr");
            e.Property(x => x.AmountAdjustedIncr).HasColumnName("amt_adj_incr");
            e.Property(x => x.QtyAdjustedDecr).HasColumnName("qty_adj_decr");
            e.Property(x => x.AmountAdjustedDecr).HasColumnName("amt_adj_decr");
        });

        mb.Entity<CategorySummaryRow>(e =>
        {
            e.ToTable("category_summary", t => t.ExcludeFromMigrations());
            e.HasKey(x => new { x.DepartmentCode, x.ClassCode, x.CategoryCode,
                x.Year, x.Month, x.FirstDateOfMonth });
            e.Property(x => x.DepartmentCode).HasColumnName("department_code");
            e.Property(x => x.ClassCode).HasColumnName("class_code");
            e.Property(x => x.CategoryCode).HasColumnName("category_code");
            e.Property(x => x.Year).HasColumnName("year");
            e.Property(x => x.Month).HasColumnName("month");
            e.Property(x => x.FirstDateOfMonth).HasColumnName("first_date_of_month")
                .HasColumnType("timestamp without time zone");
            e.Property(x => x.QtyCd).HasColumnName("qty_cd");
            e.Property(x => x.AmountCd).HasColumnName("amt_cd");
            e.Property(x => x.QtyRejected).HasColumnName("qty_rejected");
            e.Property(x => x.AmountRejected).HasColumnName("amt_rejected");
            e.Property(x => x.QtyAdjustedIncr).HasColumnName("qty_adjusted_incr");
            e.Property(x => x.AmountAdjustedIncr).HasColumnName("amt_adjusted_incr");
            e.Property(x => x.QtyAdjustedDecr).HasColumnName("qty_adjusted_decr");
            e.Property(x => x.AmountAdjustedDecr).HasColumnName("amt_adjusted_decr");
        });

        mb.Entity<RetailPrice>(e =>
        {
            e.ToTable("retail_price", t => t.ExcludeFromMigrations());
            e.HasKey(x => x.Sku);
            e.Property(x => x.Sku).HasColumnName("sku");
            e.Property(x => x.LeastSellingPrice).HasColumnName("least_selling_price");
            e.Property(x => x.RetailPriceValue).HasColumnName("retail_price");
            e.Property(x => x.RetailMarkdownAmount).HasColumnName("retail_markdown_amt");
            e.Property(x => x.RetailMarkdownPercent).HasColumnName("retail_markdown_pct");
        });

        mb.Entity<WholesalePrice>(e =>
        {
            e.ToTable("wholesale_price", t => t.ExcludeFromMigrations());
            e.HasKey(x => x.Sku);
            e.Property(x => x.Sku).HasColumnName("sku");
            e.Property(x => x.SuggestedRetailPrice).HasColumnName("suggested_retail_price");
            e.Property(x => x.GradeA).HasColumnName("selling_price_grade_a");
            e.Property(x => x.GradeB).HasColumnName("selling_price_grade_b");
            e.Property(x => x.GradeC).HasColumnName("selling_price_grade_c");
        });

        mb.Entity<BarCodePool>(e =>
        {
            e.ToTable("bar_code_pool", t => t.ExcludeFromMigrations());
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
            e.Property(x => x.TxNumber).HasColumnName("tx_number");
            e.Property(x => x.DateOfEntry).HasColumnName("date_of_entry");
            e.Property(x => x.Sku).HasColumnName("sku");
            e.Property(x => x.Qty).HasColumnName("qty");
        });

        mb.Entity<ClaimReceiptReportRow>(e =>
        {
            e.ToTable("rpt_claim_receipt", t => t.ExcludeFromMigrations());
            e.HasNoKey();
            e.Property(x => x.TxNumber).HasColumnName("tx_number");
            e.Property(x => x.DateOfEntry).HasColumnName("date_of_entry");
            e.Property(x => x.ClassName).HasColumnName("class_name");
            e.Property(x => x.RowNo).HasColumnName("row_no");
            e.Property(x => x.Price).HasColumnName("price");
            e.Property(x => x.Discount).HasColumnName("discount");
            e.Property(x => x.NetPaid).HasColumnName("net_paid");
            e.Property(x => x.CategoryName).HasColumnName("category_name");
            e.Property(x => x.LastName).HasColumnName("last_name");
            e.Property(x => x.FirstName).HasColumnName("first_name");
            e.Property(x => x.PaymentNameLong).HasColumnName("payment_name_long");
            e.Property(x => x.PaymentLineNo).HasColumnName("payment_line_no");
            e.Property(x => x.TotalThisPay).HasColumnName("total_this_pay");
            e.Property(x => x.StaffCode).HasColumnName("staff_code");
        });

        mb.Entity<BranchInventory>(e =>
        {
            e.ToTable("branch_inventory", t => t.ExcludeFromMigrations());
            e.HasKey(x => new { x.BranchCode, x.Sku });
            e.Property(x => x.BranchCode).HasColumnName("branch_code");
            e.Property(x => x.Sku).HasColumnName("sku");
            e.Property(x => x.QtyOnHand).HasColumnName("qty_on_hand");
        });

        mb.Entity<PaymentMethod>(e =>
        {
            e.ToTable("payment_methods", t => t.ExcludeFromMigrations());
            e.HasKey(x => x.PaymentCode);
            e.Property(x => x.PaymentCode).HasColumnName("payment_code");
            e.Property(x => x.PaymentNameShort).HasColumnName("payment_name_short");
            e.Property(x => x.PaymentNameLong).HasColumnName("payment_name_long");
            e.Property(x => x.ExchangeRate).HasColumnName("exchange_rate");
            e.Property(x => x.AlertLevel).HasColumnName("alert_level");
        });
    }
}
