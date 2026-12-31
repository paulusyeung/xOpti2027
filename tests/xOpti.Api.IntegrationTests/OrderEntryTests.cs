using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using xOpti.Api.IntegrationTests.Support;

namespace xOpti.Api.IntegrationTests;

[Collection("api")]
public sealed class OrderEntryTests(ApiPostgresFixture fixture)
{
    private async Task<TestClient> ManagerAsync()
    {
        var client = new TestClient(new XOptiApiFactory(fixture));
        await client.FetchCsrfTokenAsync();
        Assert.Equal(HttpStatusCode.OK, (await client.SignInAsync("manager", SeedData.Password)).Status);
        return client;
    }

    private static async Task<JsonElement> BodyAsync(HttpResponseMessage response)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.Clone();
    }

    private static string NewOrderNumber() =>
        (10_000_000 + BitConverter.ToUInt32(Guid.NewGuid().ToByteArray(), 0) % 90_000_000)
        .ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static async Task<JsonElement> ExpectAsync(
        HttpResponseMessage response, HttpStatusCode expected, XOptiApiFactory factory)
    {
        if (response.StatusCode != expected)
        {
            var exceptions = string.Join("\n", factory.Logs.Snapshot()
                .Where(entry => entry.Exception is not null)
                .Select(entry => entry.Exception!.ToString()));
            Assert.Fail($"Expected {expected} but got {response.StatusCode}: " +
                $"{await response.Content.ReadAsStringAsync()}\n{exceptions}");
        }
        return await BodyAsync(response);
    }

    [Fact]
    public async Task NextSalesOrderNumber_ReturnsAnUnusedNumericSuffix()
    {
        var factory = new XOptiApiFactory(fixture);
        using var manager = new TestClient(factory);
        await manager.FetchCsrfTokenAsync();
        Assert.Equal(HttpStatusCode.OK, (await manager.SignInAsync("manager", SeedData.Password)).Status);

        var staff = await ExpectAsync(
            await manager.GetAsync("/api/v1/sales/order-entry/staff"),
            HttpStatusCode.OK, factory);
        Assert.Equal(JsonValueKind.Array, staff.ValueKind);

        int nextBefore;
        await using (var beforeContext = fixture.NewContext())
            nextBefore = (await beforeContext.PrefTxNumbers.SingleAsync(row => row.TxPrefix == "SA"))
                .TxNextNumber;

        var result = await ExpectAsync(
            await manager.PostAsync("/api/v1/sales/orders/next-number", new { }),
            HttpStatusCode.OK, factory);
        var number = result.GetProperty("orderNumber").GetString()!;

        Assert.Matches(@"^\d{1,8}$", number);
        var sequence = int.Parse(number, System.Globalization.CultureInfo.InvariantCulture);
        Assert.True(sequence >= nextBefore);
        await using var afterContext = fixture.NewContext();
        Assert.Equal(sequence + 1,
            (await afterContext.PrefTxNumbers.SingleAsync(row => row.TxPrefix == "SA")).TxNextNumber);
        Assert.False(await afterContext.TxHeaders.AnyAsync(row => row.TxNumber == $"SA{number}"));
    }

    [Fact]
    public async Task OrderLifecycle_LinesValidation_ConversionWithDeposit_AndIdempotentRetry()
    {
        var customerId = Random.Shared.Next(700000, 799999);
        await using (var seed = fixture.NewContext())
        {
            await seed.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO public.customer (id, full_name) VALUES ({customerId}, 'POS Customer');
                INSERT INTO public.supplier (supplier_code, supplier_name)
                VALUES ('0001', 'POS Supplier') ON CONFLICT (supplier_code) DO NOTHING;
                INSERT INTO public.category (department_code, class_code, category_code, category_name,
                    costing_method, inventory_method, tax_method) VALUES ('09','09','09','POS','1','1','B')
                ON CONFLICT (department_code, class_code, category_code) DO NOTHING;
                INSERT INTO public.brand (brand_code, brand_description)
                VALUES ('0001', 'POS Brand') ON CONFLICT (brand_code) DO NOTHING;
                INSERT INTO public.preference (serial_number, number_of_user, platform, product_name,
                    user_name, owner_name, branch_number, pst_number, gst_number, tax_a_rate, tax_b_rate,
                    next_invt_control_number, next_invt_sku, next_invoice_number, next_sales_order_number)
                VALUES ('0000000001', 1, 'xOpti', 'Synergy', 'Operator', 'Owner', '0001', '', '', 5, 7,
                    1000, 1, 1, 1)
                ON CONFLICT (serial_number) DO UPDATE SET tax_a_rate = 5, tax_b_rate = 7;
                INSERT INTO public.inventory (sku, department_code, class_code, category_code,
                    supplier_code, brand_code, name, qty_total_on_hand, average_cost,
                    inventory_lot_flag, retail_price_flag, whole_sale_price_flag)
                VALUES ('99000001', '09', '09', '09', '0001', '0001', 'POS Frame', 10, 30.0000, true, false, false)
                ON CONFLICT (sku) DO UPDATE SET qty_total_on_hand = 10;
                INSERT INTO public.branch_inventory (branch_code, sku, qty_on_hand)
                VALUES ('01', '99000001', 10)
                ON CONFLICT (branch_code, sku) DO UPDATE SET qty_on_hand = 10;
                """);
            if (!await seed.LotRecords.AnyAsync(row => row.Sku == "99000001" && row.LotNo == "POSLOT"))
            {
                seed.LotRecords.Add(new xOpti.Infrastructure.Persistence.Entities.InvtLotRecord
                {
                    Sku = "99000001", LotNo = "POSLOT",
                    DateReceived = DateTimeOffset.UtcNow, SupplierCode = "0001",
                    QtyPurchased = 10, QtyUsed = 0, QtyOnHand = 10,
                    UnitAmountPurchased = xOpti.Domain.Values.Money.From(30m),
                    TotalAmountPurchased = xOpti.Domain.Values.Money.From(300m),
                });
                await seed.SaveChangesAsync();
            }
        }

        var factory = new XOptiApiFactory(fixture);
        using var manager = new TestClient(factory);
        await manager.FetchCsrfTokenAsync();
        await manager.SignInAsync("manager", SeedData.Password);
        int saCounterBefore;
        await using (var counters = fixture.NewContext())
            saCounterBefore = (await counters.PrefTxNumbers.SingleAsync(row => row.TxPrefix == "SA"))
                .TxNextNumber;
        var requestedOrderNumber = NewOrderNumber();
        var create = await manager.PostAsync("/api/v1/sales/orders", new
        {
            customerId,
            staffCode = "0007",
            orderNumber = requestedOrderNumber,
            depositAmount = 0m,
            reason = "order test",
            lines = new[] { new { sku = "99000001", quantity = 2, unitAmount = 50.0m,
                taxCode = "B", discountAmount = 0m } },
            fields = new
            {
                orderedOn = "2026-12-01",
                deliverOn = "2026-12-31",
                particulars = "customer order note",
                reference = "REF-42",
                mail = true,
                msd = false,
                redo = true,
                warranty = false,
                tenders = new[] { new
                {
                    method = "C", tenderAmount = 20m, exchangeRate = 1m,
                    localAmount = 20m, reference = "AUTH1",
                } },
            },
        }, idempotencyKey: "ord-" + Guid.NewGuid().ToString("N"));
        var order = await ExpectAsync(create, HttpStatusCode.Created, factory);
        var recentOrders = await ExpectAsync(
            await manager.GetAsync("/api/v1/sales/orders/recent?limit=10"),
            HttpStatusCode.OK, factory);
        Assert.Contains(recentOrders.EnumerateArray(),
            row => row.GetProperty("txNumber").GetString() == order.GetProperty("txNumber").GetString());

        await using (var counters = fixture.NewContext())
            Assert.Equal(saCounterBefore,
                (await counters.PrefTxNumbers.SingleAsync(row => row.TxPrefix == "SA")).TxNextNumber);

        var context = await ExpectAsync(
            await manager.GetAsync("/api/v1/sales/order-entry/context"), HttpStatusCode.OK, factory);
        Assert.Equal(5, context.GetProperty("taxARate").GetDouble());
        Assert.Equal(7, context.GetProperty("taxBRate").GetDouble());

        var customers = await ExpectAsync(
            await manager.GetAsync($"/api/v1/sales/customers?search={customerId}"),
            HttpStatusCode.OK, factory);
        Assert.Contains(customers.EnumerateArray(),
            row => row.GetProperty("id").GetInt32() == customerId);

        var items = await ExpectAsync(
            await manager.GetAsync("/api/v1/sales/items?search=99000001"),
            HttpStatusCode.OK, factory);
        var item = items.EnumerateArray().Single(row => row.GetProperty("sku").GetString() == "99000001");
        Assert.Equal("B", item.GetProperty("taxCode").GetString());
        var itemSupplierCode = item.GetProperty("supplierCode").GetString()!;
        Assert.False(string.IsNullOrWhiteSpace(itemSupplierCode));
        Assert.False(string.IsNullOrWhiteSpace(item.GetProperty("brandCode").GetString()));
        var supplierFilteredItems = await ExpectAsync(
            await manager.GetAsync(
                $"/api/v1/sales/items?supplierCode={Uri.EscapeDataString(itemSupplierCode)}"),
            HttpStatusCode.OK, factory);
        Assert.Contains(supplierFilteredItems.EnumerateArray(),
            row => row.GetProperty("sku").GetString() == "99000001");
        var itemFilterOptions = await ExpectAsync(
            await manager.GetAsync("/api/v1/sales/items/filter-options"),
            HttpStatusCode.OK, factory);
        foreach (var listName in new[] { "suppliers", "brands" })
        {
            var names = itemFilterOptions.GetProperty(listName).EnumerateArray()
                .Select(option => option.GetProperty("name").GetString()!)
                .ToArray();
            Assert.NotEmpty(names);
            Assert.Equal(names.OrderBy(name => name, StringComparer.OrdinalIgnoreCase), names);
        }
        var orderNumber = order.GetProperty("txNumber").GetString()!;
        Assert.Equal($"SA{requestedOrderNumber}", orderNumber);
        Assert.Equal("Order", order.GetProperty("kind").GetString());
        Assert.Equal("Draft", order.GetProperty("statusLabel").GetString());
        Assert.Equal(20m, order.GetProperty("paid").GetDecimal());
        Assert.Equal(92m, order.GetProperty("balance").GetDecimal());
        Assert.Equal("2026-12-01", order.GetProperty("dateOfEntry").GetDateTimeOffset().ToString("yyyy-MM-dd"));
        Assert.Equal("2026-12-31", order.GetProperty("secondDate").GetDateTimeOffset().ToString("yyyy-MM-dd"));
        Assert.Equal("customer order note", order.GetProperty("particulars").GetString());
        Assert.True(order.GetProperty("mail").GetBoolean());
        Assert.True(order.GetProperty("redo").GetBoolean());
        Assert.Equal("C", order.GetProperty("payments")[0].GetProperty("type").GetString());
        Assert.Equal("AUTH1", order.GetProperty("payments")[0].GetProperty("reference").GetString());

        var duplicate = await manager.PostAsync("/api/v1/sales/orders", new
        {
            customerId, staffCode = "0007", orderNumber = requestedOrderNumber,
            depositAmount = 0m, reason = "duplicate order number",
            lines = new[] { new { sku = "99000001", quantity = 1, unitAmount = 50.0m,
                taxCode = "B", discountAmount = 0m } },
        }, idempotencyKey: "duplicate-" + Guid.NewGuid().ToString("N"));
        Assert.Equal(HttpStatusCode.BadRequest, duplicate.StatusCode);

        var invalidOrderNumber = await manager.PostAsync("/api/v1/sales/orders", new
        {
            customerId, staffCode = "0007", orderNumber = "12A4",
            depositAmount = 0m, reason = "invalid order number",
            lines = new[] { new { sku = "99000001", quantity = 1, unitAmount = 50.0m,
                taxCode = "B", discountAmount = 0m } },
        }, idempotencyKey: "invalid-number-" + Guid.NewGuid().ToString("N"));
        Assert.Equal(HttpStatusCode.BadRequest, invalidOrderNumber.StatusCode);

        var invalid = await manager.PostAsync("/api/v1/sales/orders", new
        {
            customerId, staffCode = "0007", orderNumber = NewOrderNumber(),
            depositAmount = 0m, reason = "invalid line",
            lines = new[] { new { sku = "99000001", quantity = 0, unitAmount = 50.0m, taxCode = "B",
                discountAmount = 0m } },
        }, idempotencyKey: "bad-" + Guid.NewGuid().ToString("N"));
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);

        var unknownCustomer = await manager.PostAsync("/api/v1/sales/orders", new
        {
            customerId = 99999999, staffCode = "0007", orderNumber = NewOrderNumber(),
            depositAmount = 0m, reason = "unknown customer",
            lines = new[] { new { sku = "99000001", quantity = 1, unitAmount = 50.0m, taxCode = "B",
                discountAmount = 0m } },
        }, idempotencyKey: "bad-customer-" + Guid.NewGuid().ToString("N"));
        Assert.Equal(HttpStatusCode.BadRequest, unknownCustomer.StatusCode);

        var unknownSku = await manager.PostAsync("/api/v1/sales/orders", new
        {
            customerId, staffCode = "0007", orderNumber = NewOrderNumber(),
            depositAmount = 0m, reason = "unknown sku",
            lines = new[] { new { sku = "NO-SUCH-SKU", quantity = 1, unitAmount = 50.0m, taxCode = "B",
                discountAmount = 0m } },
        }, idempotencyKey: "bad-sku-" + Guid.NewGuid().ToString("N"));
        Assert.Equal(HttpStatusCode.BadRequest, unknownSku.StatusCode);

        var overDiscount = await manager.PostAsync("/api/v1/sales/orders", new
        {
            customerId, staffCode = "0007", orderNumber = NewOrderNumber(),
            depositAmount = 0m, reason = "discount too large",
            lines = new[] { new { sku = "99000001", quantity = 1, unitAmount = 10.0m, taxCode = "B",
                discountAmount = 11m } },
        }, idempotencyKey: "bad-discount-" + Guid.NewGuid().ToString("N"));
        Assert.Equal(HttpStatusCode.BadRequest, overDiscount.StatusCode);

        var overDeposit = await manager.PostAsync("/api/v1/sales/orders", new
        {
            customerId, staffCode = "0007", orderNumber = NewOrderNumber(),
            depositAmount = 1000m, reason = "deposit too large",
            lines = new[] { new { sku = "99000001", quantity = 1, unitAmount = 10.0m, taxCode = "B",
                discountAmount = 0m } },
        }, idempotencyKey: "bad-deposit-" + Guid.NewGuid().ToString("N"));
        Assert.Equal(HttpStatusCode.BadRequest, overDeposit.StatusCode);

        await using (var markAsLegacyConfirmed = fixture.NewContext())
        {
            var legacyHeader = await markAsLegacyConfirmed.TxHeaders.SingleAsync(
                row => row.TxNumber == orderNumber);
            legacyHeader.Status = "1";
            await markAsLegacyConfirmed.SaveChangesAsync();
        }

        var update = await manager.PutAsync($"/api/v1/sales/orders/{orderNumber}", new
        {
            customerId, staffCode = "0007", depositAmount = 20m, reason = "update order",
            lines = new[] { new { sku = "99000001", quantity = 1, unitAmount = 50.0m, taxCode = "B",
                discountAmount = 5m } },
        });
        var updated = await ExpectAsync(update, HttpStatusCode.OK, factory);
        Assert.Equal(1, updated.GetProperty("totalQty").GetInt32());
        var updatedLine = updated.GetProperty("lines").EnumerateArray().Single();
        Assert.Equal(5m, updatedLine.GetProperty("discountAmount").GetDecimal());
        Assert.Equal(45m, updatedLine.GetProperty("amount").GetDecimal());
        Assert.Equal("Confirmed", updated.GetProperty("statusLabel").GetString());

        await using (var beforeInvoice = fixture.NewContext())
        {
            Assert.Equal(10, (await beforeInvoice.InventoryItems.SingleAsync(
                row => row.Sku == "99000001")).QtyTotalOnHand);
        }

        var shortTender = await manager.PostAsync($"/api/v1/sales/orders/{orderNumber}/convert", new
        {
            reason = "wrong tender", tenders = new[] { new { method = "C", amount = 1.0m,
                reference = (string?)null } },
        }, idempotencyKey: "conv-short-" + Guid.NewGuid().ToString("N"));
        Assert.Equal(HttpStatusCode.BadRequest, shortTender.StatusCode);

        var convertKey = "conv-" + Guid.NewGuid().ToString("N");
        var convert = await manager.PostAsync($"/api/v1/sales/orders/{orderNumber}/convert", new
        {
            reason = "invoice order",
            tenders = new[] { new { method = "C", amount = 40m, reference = (string?)null } },
        }, idempotencyKey: convertKey);
        var invoice = await ExpectAsync(convert, HttpStatusCode.OK, factory);
        var invoiceNumber = invoice.GetProperty("txNumber").GetString()!;
        Assert.StartsWith("RC", invoiceNumber);
        Assert.Equal("Invoice", invoice.GetProperty("kind").GetString());

        var retry = await manager.PostAsync($"/api/v1/sales/orders/{orderNumber}/convert", new
        {
            reason = "retry", tenders = new[] { new { method = "C", amount = 40m, reference = (string?)null } },
        }, idempotencyKey: convertKey);
        Assert.Equal(invoiceNumber, (await BodyAsync(retry)).GetProperty("txNumber").GetString());

        var refund = await manager.PostAsync("/api/v1/sales/refunds", new
        {
            originalTxNumber = invoiceNumber,
            staffCode = "0007",
            lines = new[] { new { originalRowNo = 1, quantity = 1, restock = true } },
            replacements = Array.Empty<object>(),
            refundTenders = new[]
            {
                new { method = "C", amount = 20m, reference = "AUTH1", originalPaymentLineNo = 1d },
                new { method = "C", amount = 30.4m, reference = (string?)null, originalPaymentLineNo = 2d },
            },
            saleTenders = Array.Empty<object>(),
            sessionId = (long?)null,
            reason = "void completed order",
        }, idempotencyKey: "refund-" + Guid.NewGuid().ToString("N"));
        var refundDocument = await ExpectAsync(refund, HttpStatusCode.Created, factory);
        Assert.StartsWith("RS", refundDocument.GetProperty("txNumber").GetString());
        var voidCompleted = await manager.PostAsync($"/api/v1/sales/orders/{orderNumber}/cancel", new
        {
            reason = "void completed order",
        });
        Assert.Equal(HttpStatusCode.OK, voidCompleted.StatusCode);

        var second = await manager.PostAsync("/api/v1/sales/orders", new
        {
            customerId, staffCode = "0007", orderNumber = NewOrderNumber(),
            depositAmount = 0m, reason = "cancel me",
            lines = new[] { new { sku = "99000001", quantity = 1, unitAmount = 10.0m, taxCode = "N",
                discountAmount = 0m } },
        }, idempotencyKey: "cancel-" + Guid.NewGuid().ToString("N"));
        var secondNumber = (await BodyAsync(second)).GetProperty("txNumber").GetString()!;
        var cancel = await manager.PostAsync($"/api/v1/sales/orders/{secondNumber}/cancel", new
        {
            reason = "customer changed mind",
        });
        Assert.Equal(HttpStatusCode.OK, cancel.StatusCode);

        var third = await manager.PostAsync("/api/v1/sales/orders", new
        {
            customerId, staffCode = "0007", orderNumber = NewOrderNumber(),
            depositAmount = 0m, reason = "confirmed order refund",
            lines = new[] { new { sku = "99000001", quantity = 1, unitAmount = 10.0m, taxCode = "N",
                discountAmount = 0m } },
            fields = new
            {
                tenders = new[] { new
                {
                    method = "C", tenderAmount = 2m, exchangeRate = 1m,
                    localAmount = 2m, reference = "AUTH2",
                } },
            },
        }, idempotencyKey: "confirmed-refund-" + Guid.NewGuid().ToString("N"));
        var thirdNumber = (await BodyAsync(third)).GetProperty("txNumber").GetString()!;
        await using (var markThirdAsConfirmed = fixture.NewContext())
        {
            var confirmedHeader = await markThirdAsConfirmed.TxHeaders.SingleAsync(
                row => row.TxNumber == thirdNumber);
            confirmedHeader.Status = "1";
            await markThirdAsConfirmed.SaveChangesAsync();
        }
        var orderRefund = await manager.PostAsync("/api/v1/sales/refunds", new
        {
            originalTxNumber = thirdNumber,
            staffCode = "0007",
            lines = new[] { new { originalRowNo = 1, quantity = 1, restock = false } },
            replacements = Array.Empty<object>(),
            refundTenders = new[]
            {
                new { method = "C", amount = 2m, reference = "AUTH2", originalPaymentLineNo = 1d },
            },
            saleTenders = Array.Empty<object>(),
            sessionId = (long?)null,
            reason = "void confirmed order",
        }, idempotencyKey: "confirmed-refund-post-" + Guid.NewGuid().ToString("N"));
        var orderRefundDocument = await ExpectAsync(orderRefund, HttpStatusCode.Created, factory);
        Assert.StartsWith("RS", orderRefundDocument.GetProperty("txNumber").GetString());
        var directConfirmedCancel = await manager.PostAsync(
            $"/api/v1/sales/orders/{thirdNumber}/cancel", new { reason = "skip refund" });
        Assert.Equal(HttpStatusCode.BadRequest, directConfirmedCancel.StatusCode);

        await using var verify = fixture.NewContext();
        var orderHeader = await verify.TxHeaders.SingleAsync(row => row.TxNumber == orderNumber);
        Assert.Equal("2", orderHeader.Status);
        Assert.Equal(invoiceNumber, orderHeader.RefNumber);
        Assert.Equal("2", (await verify.TxHeaders.SingleAsync(row => row.TxNumber == secondNumber)).Status);
        Assert.Equal("2", (await verify.TxHeaders.SingleAsync(row => row.TxNumber == thirdNumber)).Status);

        var invoiceHeader = await verify.TxHeaders.SingleAsync(row => row.TxNumber == invoiceNumber);
        Assert.Equal(orderNumber, invoiceHeader.RefNumber);
        Assert.Equal(50.4m, invoiceHeader.TotalAmount.Amount);
        var invoiceLine = await verify.TxDetails.SingleAsync(row => row.TxNumber == invoiceNumber);
        Assert.Equal(30m, invoiceLine.UnitCost.Amount);
        Assert.Equal(1, invoiceLine.Qty);
        var tenders = await verify.TxPayments.Where(row => row.TxNumber == invoiceNumber)
            .OrderBy(row => row.PaymentLineNo).ToListAsync();
        Assert.Equal(new[] { "C", "C" }, tenders.Select(row => row.Type));
        Assert.Equal(20m, tenders[0].AmountTender.Amount);
        Assert.Equal(40m, tenders[1].AmountTender.Amount);
        Assert.Equal(30.4m, tenders[1].TotalThisPay.Amount);
        Assert.Equal(9.6m, invoiceHeader.Change.Amount);

        Assert.True(await verify.AuditLogs.AnyAsync(row =>
            row.Action == "order.create" && row.EntityId == orderNumber));
        Assert.True(await verify.AuditLogs.AnyAsync(row =>
            row.Action == "order.update" && row.EntityId == orderNumber));
        Assert.True(await verify.AuditLogs.AnyAsync(row =>
            row.Action == "order.convert" && row.EntityId == invoiceNumber));
        Assert.True(await verify.AuditLogs.AnyAsync(row =>
            row.Action == "order.cancel" && row.EntityId == secondNumber));

        var inventory = await verify.InventoryItems.SingleAsync(row => row.Sku == "99000001");
        Assert.Equal(10, inventory.QtyTotalOnHand);
        Assert.Equal(10, await verify.LotRecords.Where(row => row.Sku == "99000001")
            .SumAsync(row => row.QtyOnHand));
    }

    [Fact]
    public async Task ConcurrentOrders_AllocateDistinctNumbers_AndResumeFromOrderSearch()
    {
        var customerId = Random.Shared.Next(600000, 699999);
        var sku = "9" + Random.Shared.Next(10000000, 99999999);
        await using (var seed = fixture.NewContext())
        {
            await seed.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO public.customer (id, full_name) VALUES ({customerId}, 'Concurrent Customer');
                INSERT INTO public.supplier (supplier_code, supplier_name)
                VALUES ('0001', 'POS Supplier') ON CONFLICT (supplier_code) DO NOTHING;
                INSERT INTO public.category (department_code, class_code, category_code, category_name,
                    costing_method, inventory_method, tax_method) VALUES ('09','09','09','POS','1','1','B')
                ON CONFLICT (department_code, class_code, category_code) DO NOTHING;
                INSERT INTO public.brand (brand_code, brand_description)
                VALUES ('0001', 'POS Brand') ON CONFLICT (brand_code) DO NOTHING;
                INSERT INTO public.preference (serial_number, number_of_user, platform, product_name,
                    user_name, owner_name, branch_number, pst_number, gst_number, tax_a_rate, tax_b_rate,
                    next_invt_control_number, next_invt_sku, next_invoice_number, next_sales_order_number)
                VALUES ('0000000001', 1, 'xOpti', 'Synergy', 'Operator', 'Owner', '0001', '', '', 5, 7,
                    1000, 1, 1, 1)
                ON CONFLICT (serial_number) DO UPDATE
                SET tax_a_rate = 5, tax_b_rate = 7, next_invt_control_number = 1000;
                INSERT INTO public.inventory (sku, department_code, class_code, category_code,
                    supplier_code, brand_code, name, qty_total_on_hand, average_cost,
                    inventory_lot_flag, retail_price_flag, whole_sale_price_flag)
                VALUES ({sku}, '01', '01', '01', '0001', '0001', 'Concurrent Frame', 10, 30.0000,
                    true, false, false)
                ON CONFLICT (sku) DO UPDATE SET qty_total_on_hand = 10;
                """);
        }

        var factory = new XOptiApiFactory(fixture);
        using var manager = new TestClient(factory);
        await manager.FetchCsrfTokenAsync();
        await manager.SignInAsync("manager", SeedData.Password);

        var attempts = Enumerable.Range(0, 5).Select(index =>
            manager.PostAsync("/api/v1/sales/orders", new
            {
                customerId,
                staffCode = "0007",
                orderNumber = NewOrderNumber(),
                depositAmount = 0m,
                reason = $"concurrent {index}",
                lines = new[] { new { sku, quantity = 1, unitAmount = 10.0m, taxCode = "G",
                    discountAmount = 0m } },
            }, idempotencyKey: $"concurrent-{index}-{Guid.NewGuid():N}")).ToList();
        var responses = await Task.WhenAll(attempts);

        var orders = new List<JsonElement>();
        foreach (var response in responses) orders.Add(await ExpectAsync(response, HttpStatusCode.Created, factory));

        var numbers = orders.Select(order => order.GetProperty("txNumber").GetString()!).ToList();
        var controls = orders.Select(order => order.GetProperty("controlNumber").GetString()!).ToList();
        Assert.Equal(5, numbers.Distinct().Count());
        Assert.Equal(5, controls.Distinct().Count());
        Assert.All(numbers, number => Assert.StartsWith("SA", number));

        var search = await manager.GetAsync($"/api/v1/sales/orders?customerId={customerId}&status=0&pageSize=10");
        var page = await ExpectAsync(search, HttpStatusCode.OK, factory);
        var found = page.GetProperty("items").EnumerateArray()
            .Select(item => item.GetProperty("txNumber").GetString()!).ToList();
        Assert.Equal(numbers.OrderBy(number => number), found.OrderBy(number => number));

        var resume = await manager.PutAsync($"/api/v1/sales/orders/{numbers[0]}", new
        {
            customerId,
            staffCode = "0007",
            depositAmount = 0m,
            reason = "resume order",
            lines = new[] { new { sku, quantity = 3, unitAmount = 10.0m, taxCode = "G",
                discountAmount = 0m } },
        });
        await ExpectAsync(resume, HttpStatusCode.OK, factory);

        var resumed = await manager.GetAsync($"/api/v1/sales/documents/{numbers[0]}");
        var document = await ExpectAsync(resumed, HttpStatusCode.OK, factory);
        Assert.Equal(3, document.GetProperty("totalQty").GetInt32());

        var sharedOrderNumber = NewOrderNumber();
        var sameNumberAttempts = Enumerable.Range(0, 2).Select(index =>
            manager.PostAsync("/api/v1/sales/orders", new
            {
                customerId, staffCode = "0007", orderNumber = sharedOrderNumber,
                depositAmount = 0m, reason = $"same number {index}",
                lines = new[] { new { sku, quantity = 1, unitAmount = 10.0m, taxCode = "G",
                    discountAmount = 0m } },
            }, idempotencyKey: $"same-number-{index}-{Guid.NewGuid():N}")).ToList();
        var sameNumberResponses = await Task.WhenAll(sameNumberAttempts);
        Assert.Single(sameNumberResponses, response => response.StatusCode == HttpStatusCode.Created);
        Assert.Single(sameNumberResponses, response => response.StatusCode == HttpStatusCode.BadRequest);
    }
}
