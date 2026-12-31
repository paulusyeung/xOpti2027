using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using xOpti.Api.IntegrationTests.Support;
using xOpti.Domain.Values;
using xOpti.Infrastructure.Persistence.Entities;

namespace xOpti.Api.IntegrationTests;

[Collection("api")]
public sealed class CustomerTests(ApiPostgresFixture fixture)
{
    private async Task<TestClient> ManagerAsync()
    {
        var client = new TestClient(new XOptiApiFactory(fixture));
        await client.FetchCsrfTokenAsync();
        Assert.Equal(HttpStatusCode.OK, (await client.SignInAsync("manager", SeedData.Password)).Status);
        return client;
    }

    private static object Input(string fullName, string? phone = null, string? email = null,
        decimal creditLimit = 0m, string? insMaturityDate = null) => new
    {
        vipCode = (string?)null, salutation = "Ms", firstName = fullName.Split(' ')[0],
        initial = (string?)null, lastName = fullName.Split(' ')[^1], fullName,
        birthday = (string?)null, homeAddress = "1 Main St", homeCity = 1,
        homeProvince = "BC", homePostalCode = "V6B1A1", homeCountry = "CA",
        homePhone = phone, homeFax = (string?)null, cellular = phone, email,
        bizCompanyName = (string?)null, bizJobTitle = (string?)null, bizAddress = (string?)null,
        bizCity = 0, bizProvince = (string?)null, bizPostalCode = (string?)null,
        bizCountry = (string?)null, bizPhone = (string?)null, bizFax = (string?)null,
        creditLimit, paymentTerms = "30", vipMarkDownPct = 0, summaryFlag = (bool?)null,
        accountingFlag = (bool?)null, remarks = "private note", insMaturityDate,
    };

    private static object Write(string fullName, string? phone = null, string? email = null,
        bool confirm = false, decimal creditLimit = 0m) => new
    {
        input = Input(fullName, phone, email, creditLimit),
        confirmDuplicate = confirm,
        reason = "customer test",
    };

    private static async Task<JsonElement> BodyAsync(HttpResponseMessage response,
        XOptiApiFactory factory, params HttpStatusCode[] expected)
    {
        if (!expected.Contains(response.StatusCode))
        {
            var exceptions = string.Join("\n", factory.Logs.Snapshot()
                .Where(entry => entry.Exception is not null)
                .Select(entry => entry.Exception!.ToString()));
            Assert.Fail($"{response.StatusCode}: {await response.Content.ReadAsStringAsync()}\n{exceptions}");
        }
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.Clone();
    }

    [Fact]
    public async Task CustomerCreateSearchViewPiiAndDuplicateWarning()
    {
        var token = Guid.NewGuid().ToString("N")[..6];
        var name = "Ada Lens " + token;
        var phone = "604" + Random.Shared.Next(1000000, 9999999);
        var email = $"ada{token}@example.test";
        var factory = new XOptiApiFactory(fixture);
        using var manager = new TestClient(factory);
        await manager.FetchCsrfTokenAsync();
        await manager.SignInAsync("manager", SeedData.Password);

        var created = await BodyAsync(await manager.PostAsync("/api/v1/customers",
            Write(name, phone, email, creditLimit: 100m)),
            factory, HttpStatusCode.Created);
        var id = created.GetProperty("customer").GetProperty("id").GetInt32();
        Assert.True(id > 0);
        Assert.Equal(name, created.GetProperty("customer").GetProperty("fullName").GetString());
        Assert.Equal(phone, created.GetProperty("customer").GetProperty("homePhone").GetString());

        var duplicate = await manager.PostAsync("/api/v1/customers", Write(name, phone, email));
        Assert.Equal(HttpStatusCode.BadRequest, duplicate.StatusCode);
        Assert.Contains("duplicate-candidate", await duplicate.Content.ReadAsStringAsync());
        var confirmed = await BodyAsync(await manager.PostAsync("/api/v1/customers",
            Write(name, phone, email, confirm: true)), factory, HttpStatusCode.Created);
        var secondId = confirmed.GetProperty("customer").GetProperty("id").GetInt32();
        Assert.NotEqual(id, secondId);

        var pageOne = await BodyAsync(await manager.GetAsync(
            $"/api/v1/customers?search={Uri.EscapeDataString(name)}&pageSize=1"),
            factory, HttpStatusCode.OK);
        var firstPageId = Assert.Single(pageOne.GetProperty("items").EnumerateArray())
            .GetProperty("id").GetInt32();
        var cursor = pageOne.GetProperty("nextCursor").GetString();
        Assert.NotNull(cursor);
        var pageTwo = await BodyAsync(await manager.GetAsync(
            $"/api/v1/customers?search={Uri.EscapeDataString(name)}&pageSize=1&cursor={Uri.EscapeDataString(cursor)}"),
            factory, HttpStatusCode.OK);
        var secondPageId = Assert.Single(pageTwo.GetProperty("items").EnumerateArray())
            .GetProperty("id").GetInt32();
        Assert.NotEqual(firstPageId, secondPageId);

        var search = await BodyAsync(await manager.GetAsync($"/api/v1/customers?search={phone}"),
            factory, HttpStatusCode.OK);
        var hit = search.GetProperty("items").EnumerateArray()
            .Single(row => row.GetProperty("id").GetInt32() == id);
        Assert.Equal(name, hit.GetProperty("displayName").GetString());
        Assert.Equal(phone, hit.GetProperty("homePhone").GetString());
        Assert.Equal("private note", hit.GetProperty("remarks").GetString());

        var view = await BodyAsync(await manager.GetAsync($"/api/v1/customers/{id}"),
            factory, HttpStatusCode.OK);
        Assert.Equal(name, view.GetProperty("customer").GetProperty("fullName").GetString());
        Assert.Equal(100m, view.GetProperty("customer").GetProperty("creditLimit").GetDecimal());

        await using var verify = fixture.NewContext();
        Assert.True(await verify.AuditLogs.AnyAsync(row =>
            row.Action == "customer.pii.access" && row.EntityId == id.ToString()));
        Assert.True(await verify.AuditLogs.AnyAsync(row =>
            row.Action == "customer.create" && row.EntityId == id.ToString()));
    }

    [Fact]
    public async Task CustomerSearch_SupportsPageSortAndTotal()
    {
        using var manager = await ManagerAsync();
        var suffix = Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
        var first = await manager.PostAsync("/api/v1/customers",
            Write($"P{suffix} Aaa", "6045550101", confirm: true));
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        var second = await manager.PostAsync("/api/v1/customers",
            Write($"P{suffix} Zzz", "6045550102", confirm: true));
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);

        var response = await manager.GetAsync(
            $"/api/v1/customers?search=P{suffix}&page=1&pageSize=1&sortBy=lastName&sortDirection=desc");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = body.RootElement;
        Assert.Equal(2, root.GetProperty("totalCount").GetInt32());

        var rows = root.GetProperty("items").EnumerateArray().ToList();
        Assert.Single(rows);
        Assert.Equal("Zzz", rows[0].GetProperty("lastName").GetString());
        Assert.Equal($"P{suffix}", rows[0].GetProperty("firstName").GetString());
        Assert.Equal("1 Main St", rows[0].GetProperty("homeAddress").GetString());
        Assert.True(rows[0].TryGetProperty("cellular", out _));
        Assert.True(rows[0].TryGetProperty("bizPhone", out _));
    }

    [Fact]
    public async Task CustomerDetail_ExposesResolvedLocationsAndJointDate()
    {
        var token = Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
        var cityCode = 900000 + Random.Shared.Next(100000);
        var customerId = cityCode;
        await using (var seed = fixture.NewContext())
        {
            await seed.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO public.province (province_code, province_name)
                VALUES ('ZQ', {"Paging Province " + token})
                ON CONFLICT (province_code) DO UPDATE SET province_name = EXCLUDED.province_name;
                INSERT INTO public.country (country_code, country_name, country_phone_code)
                VALUES ('ZPX', {"Paging Land " + token}, '1')
                ON CONFLICT (country_code) DO UPDATE SET
                    country_name = EXCLUDED.country_name, country_phone_code = EXCLUDED.country_phone_code;
                INSERT INTO public.city (code, city_name, province_code, country_code, city_phone_code)
                VALUES ({cityCode}, {"Paging City " + token}, 'ZQ', 'ZPX', '777')
                ON CONFLICT (city_name, province_code, country_code) DO UPDATE SET
                    city_phone_code = EXCLUDED.city_phone_code;
                INSERT INTO public.customer (id, full_name, home_city, home_province, home_country,
                    biz_city, biz_province, biz_country)
                VALUES ({customerId}, {"Paging Customer " + token}, {cityCode}, 'ZQ', 'ZPX',
                    {cityCode}, 'ZQ', 'ZPX')
                ON CONFLICT (id) DO UPDATE SET full_name = EXCLUDED.full_name,
                    home_city = EXCLUDED.home_city, home_province = EXCLUDED.home_province,
                    home_country = EXCLUDED.home_country, biz_city = EXCLUDED.biz_city,
                    biz_province = EXCLUDED.biz_province, biz_country = EXCLUDED.biz_country;
                INSERT INTO public.customer_accounts (customer_id, joint_date, ttl_amt_purchased,
                    ttl_amt_refund, ttl_amt_mrkdwn_applied, ttl_amt_cpn_used, ytd_amt_purchased,
                    ytd_amt_refund, ytd_amt_mrkdwn_applied, ytd_amt_cpn_used)
                VALUES ({customerId}, '1996-10-30', 0, 0, 0, 0, 0, 0, 0, 0)
                ON CONFLICT (customer_id) DO UPDATE SET joint_date = EXCLUDED.joint_date;
                """);
        }

        using var manager = await ManagerAsync();
        var body = await BodyAsync(
            await manager.GetAsync($"/api/v1/customers/{customerId}"),
            new XOptiApiFactory(fixture), HttpStatusCode.OK);
        var customer = body.GetProperty("customer");
        Assert.Equal($"Paging City {token}", customer.GetProperty("homeCityName").GetString());
        Assert.Equal($"Paging Province {token}", customer.GetProperty("homeProvinceName").GetString());
        Assert.Equal($"Paging Land {token}", customer.GetProperty("homeCountryName").GetString());
        Assert.Equal("1", customer.GetProperty("homeCountryPhoneCode").GetString());
        Assert.Equal("777", customer.GetProperty("homeCityPhoneCode").GetString());
        Assert.Equal($"Paging City {token}", customer.GetProperty("bizCityName").GetString());
        Assert.Equal("777", customer.GetProperty("bizCityPhoneCode").GetString());
        Assert.Equal("1996-10-30T00:00:00+00:00", customer.GetProperty("jointDate").GetString());
    }

    [Fact]
    public async Task CustomerRetire_HidesCustomerAndAuditsWithoutDeleting()
    {
        var token = Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
        var name = "Retire Me " + token;
        using var manager = await ManagerAsync();
        var created = await BodyAsync(
            await manager.PostAsync("/api/v1/customers", Write(name)),
            new XOptiApiFactory(fixture), HttpStatusCode.Created);
        var id = created.GetProperty("customer").GetProperty("id").GetInt32();

        var retire = await manager.PostAsync($"/api/v1/customers/{id}/retire", new { reason = "testing retirement" });
        Assert.Equal(HttpStatusCode.NoContent, retire.StatusCode);

        var search = await manager.GetAsync($"/api/v1/customers?search={Uri.EscapeDataString(name)}");
        Assert.Equal(HttpStatusCode.OK, search.StatusCode);
        using var searchBody = JsonDocument.Parse(await search.Content.ReadAsStringAsync());
        Assert.Empty(searchBody.RootElement.GetProperty("items").EnumerateArray());

        await using var verify = fixture.NewContext();
        Assert.True(await verify.EntityRetirements.AnyAsync(row =>
            row.EntityType == "Customer" && row.EntityKey == id.ToString() && row.Reason == "testing retirement"));
        Assert.True(await verify.Customers.AnyAsync(row => row.Id == id));
        Assert.True(await verify.AuditLogs.AnyAsync(row =>
            row.Action == "customer.retire" && row.EntityId == id.ToString()));
    }

    [Fact]
    public async Task CustomerPaginationAndMergeResolveAliasesWithoutDeletingRows()
    {
        var token = Guid.NewGuid().ToString("N")[..6];
        var factory = new XOptiApiFactory(fixture);
        using var manager = new TestClient(factory);
        await manager.FetchCsrfTokenAsync();
        await manager.SignInAsync("manager", SeedData.Password);

        var first = await BodyAsync(await manager.PostAsync("/api/v1/customers",
            Write("Merge One " + token, "6041110001", $"m1{token}@example.test")),
            factory, HttpStatusCode.Created);
        var second = await BodyAsync(await manager.PostAsync("/api/v1/customers",
            Write("Merge Two " + token, "6041110002", $"m2{token}@example.test")),
            factory, HttpStatusCode.Created);
        var sourceId = first.GetProperty("customer").GetProperty("id").GetInt32();
        var targetId = second.GetProperty("customer").GetProperty("id").GetInt32();

        var merge = await BodyAsync(await manager.PostAsync("/api/v1/customers/merge", new
        {
            sourceId, targetId, phone = "6041110002", email = $"m2{token}@example.test",
            fullName = "Merge Two " + token, reason = "same person",
        }), factory, HttpStatusCode.OK);
        Assert.Equal(targetId, merge.GetProperty("customer").GetProperty("id").GetInt32());
        Assert.Equal(sourceId, merge.GetProperty("resolvedFrom").GetInt32());

        var redirected = await BodyAsync(await manager.GetAsync($"/api/v1/customers/{sourceId}"),
            factory, HttpStatusCode.OK);
        Assert.Equal(targetId, redirected.GetProperty("customer").GetProperty("id").GetInt32());
        Assert.Equal(sourceId, redirected.GetProperty("resolvedFrom").GetInt32());

        var search = await BodyAsync(await manager.GetAsync(
            $"/api/v1/customers?search=Merge%20One%20{token}"), factory, HttpStatusCode.OK);
        Assert.DoesNotContain(search.GetProperty("items").EnumerateArray(),
            row => row.GetProperty("id").GetInt32() == sourceId);

        await using var verify = fixture.NewContext();
        Assert.True(await verify.Customers.AnyAsync(row => row.Id == sourceId));
        Assert.True(await verify.CustomerAliases.AnyAsync(row =>
            row.AliasId == sourceId && row.CanonicalId == targetId));
        Assert.True(await verify.AuditLogs.AnyAsync(row =>
            row.Action == "customer.merge" && row.EntityId == targetId.ToString()));
    }

    private static object PrescriptionCoding(double rightPower = -7.5, string? history = "hist") => new
    {
        contact = new
        {
            issuedOn = "2005-05-03T00:00:00Z", issuedByDr = 9,
            rightPower, rightCylinder = -0.5, rightAxis = 180,
            rightKReadingV = 42.25, rightKReadingH = 43, rightPalp = 0, rightCorn = 0, rightPupil = 0,
            leftPower = -7.5, leftCylinder = -0.75, leftAxis = 180,
            leftKReadingV = 42.25, leftKReadingH = 43.25, leftPalp = 0, leftCorn = 0, leftPupil = 0,
            history, medical = "med", allergy = "none", reason = "routine",
            evaluation = "ok", test = "t",
        },
        lens = new
        {
            issuedOn = "2021-09-11T00:00:00Z", issuedByDr = 9,
            rightSphere = -8.25, rightCylinder = -0.5, rightAxis = 180,
            rightPdDist = 35.5, rightPdNear = 0, rightPrism = 0, rightAdd = 0, rightPupil = 0,
            leftSphere = -8.5, leftCylinder = -0.75, leftAxis = 180,
            leftPdDist = 34.5, leftPdNear = 0, leftPrism = 0, leftAdd = 0, leftPupil = 0,
        },
    };

    [Fact]
    public async Task CustomerCodingSavesAndReadsLegacyPrescriptions()
    {
        var token = Guid.NewGuid().ToString("N")[..6];
        var name = "Coding Rx " + token;
        var phone = "604" + Random.Shared.Next(1000000, 9999999);
        var factory = new XOptiApiFactory(fixture);
        using var manager = await ManagerAsync();

        var options = await BodyAsync(await manager.GetAsync("/api/v1/customers/coding-options"),
            factory, HttpStatusCode.OK);
        Assert.True(options.GetProperty("cities").GetArrayLength() > 0);
        Assert.True(options.GetProperty("provinces").GetArrayLength() > 0);
        Assert.True(options.GetProperty("countries").GetArrayLength() > 0);

        var create = await BodyAsync(await manager.PostAsync("/api/v1/customers", new
        {
            input = Input(name, phone, insMaturityDate: "2027-03-15T00:00:00Z"),
            confirmDuplicate = false,
            reason = "customer test",
            prescriptionCoding = PrescriptionCoding(),
        }), factory, HttpStatusCode.Created);
        var id = create.GetProperty("customer").GetProperty("id").GetInt32();

        var medical = await BodyAsync(await manager.GetAsync($"/api/v1/customers/{id}/prescriptions"),
            factory, HttpStatusCode.OK);
        Assert.Equal("2027-03-15",
            medical.GetProperty("medical").GetProperty("insMaturityDate").GetDateTimeOffset().ToString("yyyy-MM-dd"));

        var coding = await BodyAsync(await manager.GetAsync($"/api/v1/customers/{id}/prescription-coding"),
            factory, HttpStatusCode.OK);
        Assert.Equal(-7.5, coding.GetProperty("contact").GetProperty("rightPower").GetDouble());
        Assert.Equal("hist", coding.GetProperty("contact").GetProperty("history").GetString());
        Assert.Equal(-8.25, coding.GetProperty("lens").GetProperty("rightSphere").GetDouble());

        await BodyAsync(await manager.PutAsync($"/api/v1/customers/{id}", new
        {
            input = Input(name, phone),
            confirmDuplicate = false,
            reason = "customer test",
            prescriptionCoding = PrescriptionCoding(-7.25, "updated history"),
        }), factory, HttpStatusCode.OK);

        coding = await BodyAsync(await manager.GetAsync($"/api/v1/customers/{id}/prescription-coding"),
            factory, HttpStatusCode.OK);
        Assert.Equal(-7.25, coding.GetProperty("contact").GetProperty("rightPower").GetDouble());
        Assert.Equal("updated history", coding.GetProperty("contact").GetProperty("history").GetString());

        var storedLens = await manager.PutAsync(
            $"/api/v1/customers/{id}/prescription-coding?reason=order-entry%20store", new
            {
                issuedOn = "2026-04-15T00:00:00Z", issuedByDr = 9,
                rightSphere = -6.25, rightCylinder = -0.75, rightAxis = 90,
                rightPdDist = 31.5, rightPdNear = 0, rightPrism = 0, rightAdd = 1.25,
                rightPupil = 0,
                leftSphere = -6.5, leftCylinder = -1, leftAxis = 85,
                leftPdDist = 31, leftPdNear = 0, leftPrism = 0, leftAdd = 1.25,
                leftPupil = 0,
            });
        Assert.Equal(HttpStatusCode.NoContent, storedLens.StatusCode);
        coding = await BodyAsync(await manager.GetAsync($"/api/v1/customers/{id}/prescription-coding"),
            factory, HttpStatusCode.OK);
        Assert.Equal(-6.25, coding.GetProperty("lens").GetProperty("rightSphere").GetDouble());
        Assert.Equal("2026-04-15",
            coding.GetProperty("lens").GetProperty("issuedOn").GetDateTimeOffset().ToString("yyyy-MM-dd"));
        Assert.Equal(9, coding.GetProperty("lens").GetProperty("issuedByDr").GetInt32());

        var invalid = await manager.PutAsync($"/api/v1/customers/{id}", new
        {
            input = Input(name, phone),
            confirmDuplicate = false,
            reason = "customer test",
            prescriptionCoding = PrescriptionCoding(-25),
        });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
    }

    [Fact]
    public async Task OrderEntryCanStoreCustomerLensPrescriptionWithoutReplacingContactPrescription()
    {
        var token = Guid.NewGuid().ToString("N")[..6];
        var name = "Order Entry Lens Rx " + token;
        var phone = "604" + Random.Shared.Next(1000000, 9999999);
        var factory = new XOptiApiFactory(fixture);
        using var manager = new TestClient(factory);
        await manager.FetchCsrfTokenAsync();
        await manager.SignInAsync("manager", SeedData.Password);

        var created = await BodyAsync(await manager.PostAsync("/api/v1/customers",
            Write(name, phone)), factory, HttpStatusCode.Created);
        var id = created.GetProperty("customer").GetProperty("id").GetInt32();
        var stored = await manager.PutAsync(
            $"/api/v1/customers/{id}/prescription-coding?reason=order-entry%20store", new
            {
                issuedOn = "2026-04-15T00:00:00Z", issuedByDr = 9,
                rightSphere = -6.25, rightCylinder = -0.75, rightAxis = 90,
                rightPdDist = 31.5, rightPdNear = 0, rightPrism = 0, rightAdd = 1.25,
                rightPupil = 0,
                leftSphere = -6.5, leftCylinder = -1, leftAxis = 85,
                leftPdDist = 31, leftPdNear = 0, leftPrism = 0, leftAdd = 1.25,
                leftPupil = 0,
            });
        Assert.Equal(HttpStatusCode.NoContent, stored.StatusCode);

        var coding = await BodyAsync(await manager.GetAsync(
            $"/api/v1/customers/{id}/prescription-coding"), factory, HttpStatusCode.OK);
        Assert.Equal(JsonValueKind.Null, coding.GetProperty("contact").ValueKind);
        Assert.Equal(-6.25, coding.GetProperty("lens").GetProperty("rightSphere").GetDouble());
        Assert.Equal("2026-04-15",
            coding.GetProperty("lens").GetProperty("issuedOn").GetDateTimeOffset().ToString("yyyy-MM-dd"));
        Assert.Equal(9, coding.GetProperty("lens").GetProperty("issuedByDr").GetInt32());
    }

    [Fact]
    public async Task OrderEntryCanStoreCustomerContactPrescriptionWithoutReplacingLensPrescription()
    {
        var token = Guid.NewGuid().ToString("N")[..6];
        var name = "Order Entry Contact Rx " + token;
        var phone = "604" + Random.Shared.Next(1000000, 9999999);
        var factory = new XOptiApiFactory(fixture);
        using var manager = new TestClient(factory);
        await manager.FetchCsrfTokenAsync();
        await manager.SignInAsync("manager", SeedData.Password);

        var created = await BodyAsync(await manager.PostAsync("/api/v1/customers",
            Write(name, phone)), factory, HttpStatusCode.Created);
        var id = created.GetProperty("customer").GetProperty("id").GetInt32();
        var stored = await manager.PutAsync(
            $"/api/v1/customers/{id}/prescription-coding/contact?reason=order-entry%20store", new
            {
                issuedOn = "2024-03-21T00:00:00Z", issuedByDr = 9,
                rightPower = -2.25, rightCylinder = -0.5, rightAxis = 90,
                rightKReadingV = 42, rightKReadingH = 43, rightPalp = 1, rightCorn = 2,
                rightPupil = 3,
                leftPower = -2.5, leftCylinder = -0.75, leftAxis = 85,
                leftKReadingV = 42.5, leftKReadingH = 43.5, leftPalp = 1.5, leftCorn = 2.5,
                leftPupil = 3.5,
                history = "WEARER", medical = "DRY EYE", allergy = "NONE",
                reason = "CHECK", evaluation = "PASS", test = "FIT",
            });
        Assert.Equal(HttpStatusCode.NoContent, stored.StatusCode);

        var coding = await BodyAsync(await manager.GetAsync(
            $"/api/v1/customers/{id}/prescription-coding"), factory, HttpStatusCode.OK);
        Assert.Equal(JsonValueKind.Null, coding.GetProperty("lens").ValueKind);
        Assert.Equal(-2.25, coding.GetProperty("contact").GetProperty("rightPower").GetDouble());
        Assert.Equal(42.0, coding.GetProperty("contact").GetProperty("rightKReadingV").GetDouble());
        Assert.Equal("2024-03-21",
            coding.GetProperty("contact").GetProperty("issuedOn").GetDateTimeOffset().ToString("yyyy-MM-dd"));
        Assert.Equal("FIT", coding.GetProperty("contact").GetProperty("test").GetString());
    }

    [Fact]
    public async Task AccountHistoryAndStatementReconcilePostedDocuments()
    {
        var token = Guid.NewGuid().ToString("N")[..6];
        var customerId = Random.Shared.Next(910000, 919999);
        var invoice = "RC" + Random.Shared.Next(10000000, 99999999);
        var refund = "RS" + Random.Shared.Next(10000000, 99999999);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        await using (var seed = fixture.NewContext())
        {
            seed.Customers.Add(new Customer { Id = customerId, FullName = "Statement " + token });
            seed.TxHeaders.Add(new TxHeader
            {
                TxNumber = invoice, ControlNumber = "90000001", TxType = xOpti.Domain.Values.TransactionType.RetailInvoice,
                DateOfEntry = DateTimeOffset.UtcNow, CustomerId = customerId,
                TotalSale = Money.From(100m), TaxA = Money.From(5m), TaxB = Money.From(7m),
                GrossSale = Money.From(112m), TotalAmount = Money.From(112m), TotalQty = 1, Status = "0",
            });
            seed.TxPayments.Add(new TxPayment
            {
                TxNumber = invoice, PaymentLineNo = 1, Type = "C",
                AmountTender = Money.From(112m), EqAmount = Money.From(112m), TotalThisPay = Money.From(112m),
            });
            seed.TxHeaders.Add(new TxHeader
            {
                TxNumber = refund, ControlNumber = "90000002", TxType = xOpti.Domain.Values.TransactionType.RetailRefund,
                DateOfEntry = DateTimeOffset.UtcNow, CustomerId = customerId,
                TotalSale = Money.From(-50m), TaxA = Money.From(-2.5m), TaxB = Money.From(-3.5m),
                GrossSale = Money.From(-56m), TotalAmount = Money.From(-56m), TotalQty = -1, Status = "0",
            });
            seed.TxPayments.Add(new TxPayment
            {
                TxNumber = refund, PaymentLineNo = 1, Type = "C",
                AmountTender = Money.From(-56m), EqAmount = Money.From(-56m), TotalThisPay = Money.From(-56m),
            });
            await seed.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO public.staff (staff_code, staff_full_name, security_level, date_hired, sin)
                VALUES ('SP1', 'Virginia Cheung', 5, CURRENT_TIMESTAMP, '000000000')
                ON CONFLICT (staff_code) DO UPDATE SET staff_full_name = EXCLUDED.staff_full_name;
                """);
            seed.TxSalePersons.Add(new TxSalePerson
            {
                TxNumber = invoice, SalesRowNo = 1, StaffCode = "SP1",
            });
            await seed.SaveChangesAsync();
        }

        var factory = new XOptiApiFactory(fixture);
        using var manager = new TestClient(factory);
        await manager.FetchCsrfTokenAsync();
        await manager.SignInAsync("manager", SeedData.Password);

        var account = await BodyAsync(await manager.GetAsync($"/api/v1/customers/{customerId}/account"),
            factory, HttpStatusCode.OK);
        Assert.Equal(112m, account.GetProperty("charges").GetDecimal());
        Assert.Equal(56m, account.GetProperty("payments").GetDecimal());
        Assert.Equal(-56m, account.GetProperty("refunds").GetDecimal());
        Assert.Equal(0m, account.GetProperty("balance").GetDecimal());

        var history = await BodyAsync(await manager.GetAsync($"/api/v1/customers/{customerId}/history"),
            factory, HttpStatusCode.OK);
        Assert.Equal(2, history.GetProperty("items").GetArrayLength());
        Assert.Contains(history.GetProperty("items").EnumerateArray(),
            item => item.GetProperty("statusText").GetString() == "Normal");
        Assert.Contains(history.GetProperty("items").EnumerateArray(),
            item => item.GetProperty("salesPerson").GetString() == "Virginia Cheung");

        var statement = await BodyAsync(await manager.GetAsync(
            $"/api/v1/customers/{customerId}/statement?from={today:yyyy-MM-dd}&to={today:yyyy-MM-dd}"),
            factory, HttpStatusCode.OK);
        Assert.Equal(0m, statement.GetProperty("openingBalance").GetDecimal());
        Assert.Equal(112m, statement.GetProperty("charges").GetDecimal());
        Assert.Equal(56m, statement.GetProperty("payments").GetDecimal());
        Assert.Equal(-56m, statement.GetProperty("refunds").GetDecimal());
        Assert.Equal(0m, statement.GetProperty("closingBalance").GetDecimal());
    }
}

public class CustomerPiiAuditTests
{
    private sealed class PiiPrincipal : xOpti.Application.Ports.ICurrentPrincipal
    {
        public string? UserId => "auditor";
        public string? BranchCode => "01";
        public bool HasPermission(string permission) => permission == "customer:pii";
    }

    private sealed class AuditRecorder : xOpti.Application.Ports.IAuditRecorder
    {
        public List<xOpti.Application.Ports.AuditRecord> Records { get; } = new();
        public Task RecordAsync(xOpti.Application.Ports.AuditRecord record, CancellationToken ct)
        {
            Records.Add(record);
            return Task.CompletedTask;
        }
    }

    private sealed class Store : xOpti.Application.Customers.ICustomerStore
    {
        public Task<int?> ResolveCanonicalIdAsync(int customerId, CancellationToken ct) =>
            Task.FromResult<int?>(customerId);
        public Task<xOpti.Application.Customers.CustomerDetailDto?> GetAsync(
            int customerId, CancellationToken ct) =>
            Task.FromResult<xOpti.Application.Customers.CustomerDetailDto?>(new(
                customerId, "V1", "Ms", "Ada", null, "Lens", "Ada Lens", null,
                "1 Main", 1, "BC", "V6B", "CA", "6045550100", null, "6045550199",
                "ada@example.test", null, null, null, 0, null, null, null, null, null,
                100m, "30", 0, null, null, "note"));
        public Task<xOpti.Application.Customers.CustomerBalanceDto?> GetBalanceAsync(
            int customerId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<int>> ResolveGroupIdsAsync(int customerId, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<int>>(new[] { customerId });
        public Task<IReadOnlyList<xOpti.Application.Customers.CustomerPurchaseDto>> GetHistoryAsync(
            IReadOnlyList<int> ids, DateOnly? from, DateOnly? to, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<(IReadOnlyList<xOpti.Application.Customers.CustomerSummaryDto> Items, bool HasMore, int TotalCount)>
            SearchAsync(string? search, int? afterId, int limit, int? page, string? sortBy,
                string? sortDirection, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<IReadOnlyList<xOpti.Application.Customers.CustomerDuplicateDto>> FindDuplicatesAsync(
            xOpti.Application.Customers.CustomerInput input, int? excludeCustomerId, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<int> CreateAsync(xOpti.Application.Customers.CustomerInput input, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task UpdateAsync(int customerId, xOpti.Application.Customers.CustomerInput input,
            CancellationToken ct) => throw new NotSupportedException();
        public Task<xOpti.Application.Customers.LegacyPrescriptionCodingDto> GetPrescriptionCodingAsync(
            int customerId, CancellationToken ct) => throw new NotSupportedException();
        public Task SavePrescriptionCodingAsync(int customerId,
            xOpti.Application.Customers.LegacyPrescriptionCodingInput input, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task SaveLensPrescriptionCodingAsync(int customerId,
            xOpti.Application.Customers.LegacyLensPrescriptionInput input, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task SaveContactPrescriptionCodingAsync(int customerId,
            xOpti.Application.Customers.LegacyContactPrescriptionInput input, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task MergeAsync(int sourceId, int targetId, string? phone, string? email,
            string? fullName, string reason, string? actor, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task RetireAsync(int customerId, string reason, string? actor, CancellationToken ct) =>
            throw new NotSupportedException();
    }

    [Fact]
    public async Task PermittedPiiView_RecordsAccessAuditAndReturnsProtectedFields()
    {
        var audit = new AuditRecorder();
        var handler = new xOpti.Application.Customers.GetCustomerHandler(
            new Store(), audit, new PiiPrincipal());

        var view = await handler.Handle(new xOpti.Application.Customers.GetCustomerQuery(1), default);

        Assert.Equal("Ada Lens", view.Customer.FullName);
        Assert.Equal("6045550100", view.Customer.HomePhone);
        var record = Assert.Single(audit.Records);
        Assert.Equal("customer.pii.access", record.Action);
        Assert.Equal("Customer", record.EntityType);
        Assert.Contains("email", record.Details);
    }
}
