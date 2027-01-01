using Microsoft.EntityFrameworkCore;
using xOpti.Application.Ports;
using xOpti.Application.Sales.Documents;
using xOpti.Application.Sales.OrderEntry;
using xOpti.Domain.Values;
using xOpti.Infrastructure.Persistence;
using xOpti.Infrastructure.Persistence.Entities;

namespace xOpti.Infrastructure.Repositories;

public sealed class EfOrderStore(
    XOptiDbContext context,
    ISalesDocumentStore documents,
    IControlNumberAllocator allocator) : IOrderStore
{
    public Task<bool> CustomerExistsAsync(int customerId, CancellationToken ct) =>
        context.Customers.AnyAsync(row => row.Id == customerId, ct);

    public async Task<IReadOnlyList<CustomerLookupDto>> SearchCustomersAsync(
        string? search, int limit, CancellationToken ct)
    {
        var query = context.Customers.AsNoTracking();
        var term = search?.Trim() ?? string.Empty;
        if (term.Length > 0)
        {
            var pattern = $"%{term}%";
            if (int.TryParse(term, out var id))
            {
                query = query.Where(row => row.Id == id
                    || EF.Functions.ILike(row.FullName ?? string.Empty, pattern)
                    || EF.Functions.ILike(row.VipCode ?? string.Empty, pattern));
            }
            else
            {
                query = query.Where(row =>
                    EF.Functions.ILike(row.FullName ?? string.Empty, pattern)
                    || EF.Functions.ILike(row.VipCode ?? string.Empty, pattern));
            }
        }

        return await query.OrderBy(row => row.FullName).ThenBy(row => row.Id).Take(limit)
            .Select(row => new CustomerLookupDto(row.Id, row.FullName, row.VipCode))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<PosStaffOptionDto>> StaffOptionsAsync(CancellationToken ct) =>
        await context.LegacyStaff.AsNoTracking()
            .Where(row => row.StaffFullName != null && row.StaffFullName != "")
            .OrderBy(row => row.StaffFullName)
            .Select(row => new PosStaffOptionDto(row.StaffCode, row.StaffFullName!))
            .ToListAsync(ct);

    public async Task<IReadOnlyList<SalesItemLookupDto>> SearchItemsAsync(
        string? search, int limit, string? supplierCode, string? brandCode, CancellationToken ct,
        string? model = null, string? size = null)
    {
        var query = context.InventoryItems.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(supplierCode))
            query = query.Where(row => row.SupplierCode == supplierCode);
        if (!string.IsNullOrWhiteSpace(brandCode))
            query = query.Where(row => row.BrandCode == brandCode);
        if (!string.IsNullOrWhiteSpace(model))
        {
            var modelTerm = $"%{model.Trim()}%";
            query = query.Where(row => EF.Functions.ILike(row.Model ?? string.Empty, modelTerm));
        }
        if (!string.IsNullOrWhiteSpace(size))
            query = query.Where(row => row.Size == size.Trim());
        var term = search?.Trim() ?? string.Empty;
        if (term.Length > 0)
        {
            var pattern = $"%{term}%";
            query = query.Where(row => EF.Functions.ILike(row.Sku, pattern)
                || EF.Functions.ILike(row.Name ?? string.Empty, pattern));
        }

        return await query.OrderBy(row => row.Sku).Take(limit)
            .Select(row => new SalesItemLookupDto(
                row.Sku, row.Name,
                context.RetailPrices.Where(price => price.Sku == row.Sku)
                    .Select(price => price.RetailPriceValue).FirstOrDefault(),
                context.Categories.Where(category =>
                        category.DepartmentCode == row.DepartmentCode
                        && category.ClassCode == row.ClassCode
                        && category.CategoryCode == row.CategoryCode)
                    .Select(category => category.TaxMethod).FirstOrDefault(),
                row.QtyTotalOnHand,
                row.SupplierCode,
                context.Suppliers.Where(supplier => supplier.SupplierCode == row.SupplierCode)
                    .Select(supplier => supplier.SupplierName).FirstOrDefault(),
                row.BrandCode,
                context.Brands.Where(brand => brand.BrandCode == row.BrandCode)
                    .Select(brand => brand.BrandDescription).FirstOrDefault(),
                row.Model,
                row.Size))
            .ToListAsync(ct);
    }

    public async Task<PosItemFilterOptionsDto> ItemFilterOptionsAsync(CancellationToken ct)
    {
        var supplierRows = await context.Suppliers.AsNoTracking()
            .Select(row => new { row.SupplierCode, row.SupplierName })
            .ToListAsync(ct);
        var brandRows = await context.Brands.AsNoTracking()
            .Select(row => new { row.BrandCode, row.BrandDescription })
            .ToListAsync(ct);

        var suppliers = supplierRows
            .Where(row => !string.IsNullOrWhiteSpace(row.SupplierCode))
            .Select(row => new PosLookupOptionDto(
                row.SupplierCode,
                string.IsNullOrWhiteSpace(row.SupplierName) ? row.SupplierCode : row.SupplierName))
            .OrderBy(row => row.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(row => row.Code, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var brands = brandRows
            .Where(row => !string.IsNullOrWhiteSpace(row.BrandCode))
            .Select(row => new PosLookupOptionDto(
                row.BrandCode,
                string.IsNullOrWhiteSpace(row.BrandDescription) ? row.BrandCode : row.BrandDescription))
            .OrderBy(row => row.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(row => row.Code, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        return new PosItemFilterOptionsDto(suppliers, brands);
    }

    public async Task<IReadOnlyList<string>> MissingSkusAsync(IEnumerable<string> skus, CancellationToken ct)
    {
        var requested = skus.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var found = await context.InventoryItems.Where(row => requested.Contains(row.Sku))
            .Select(row => row.Sku).ToListAsync(ct);
        var known = found.ToHashSet(StringComparer.OrdinalIgnoreCase);
        return requested.Where(sku => !known.Contains(sku)).ToList();
    }

    public async Task<IReadOnlyDictionary<string, decimal?>> RetailPricesAsync(
        IEnumerable<string> skus, CancellationToken ct)
    {
        var requested = skus.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var rows = await context.RetailPrices.AsNoTracking()
            .Where(price => requested.Contains(price.Sku))
            .Select(price => new { price.Sku, price.RetailPriceValue })
            .ToListAsync(ct);
        var prices = requested.ToDictionary(
            sku => sku, _ => (decimal?)null, StringComparer.OrdinalIgnoreCase);
        foreach (var row in rows) prices[row.Sku] = row.RetailPriceValue;
        return prices;
    }

    public async Task<(double GstRate, double PstRate)> TaxRatesAsync(CancellationToken ct)
    {
        var preference = await context.Preferences.AsNoTracking()
            .OrderBy(row => row.SerialNumber).FirstOrDefaultAsync(ct);
        return (preference?.TaxARate ?? 0, preference?.TaxBRate ?? 0);
    }

    public async Task<IReadOnlyList<xOpti.Application.Payments.PaymentMethodDto>> PaymentMethodsAsync(
        CancellationToken ct) =>
        await context.PaymentMethods.AsNoTracking()
            .OrderBy(row => row.PaymentCode)
            .Select(row => new xOpti.Application.Payments.PaymentMethodDto(
                row.PaymentCode, row.PaymentNameShort, row.PaymentNameLong))
            .ToListAsync(ct);

    public async Task AddDepositAsync(string txNumber, decimal amount, string method,
        string? reference, CancellationToken ct)
    {
        var header = await context.TxHeaders.SingleAsync(row => row.TxNumber == txNumber, ct);
        var paidAmounts = await context.TxPayments.Where(row => row.TxNumber == txNumber)
            .Select(row => row.TotalThisPay.Amount).ToListAsync(ct);
        var paid = paidAmounts.Sum();
        if (paid + amount > header.TotalAmount.Amount)
            throw new xOpti.Application.Pipeline.ValidationFailedException(new[]
            {
                new xOpti.Application.Pipeline.ValidationFieldError("Amount", "over-balance",
                    $"The deposit cannot exceed the balance {header.TotalAmount.Amount - paid:0.00}."),
            });

        var nextLine = await context.TxPayments.Where(row => row.TxNumber == txNumber)
            .Select(row => (double?)row.PaymentLineNo).MaxAsync(ct) ?? 0d;
        context.TxPayments.Add(new TxPayment
        {
            TxNumber = txNumber, PaymentLineNo = nextLine + 1, Type = PaymentType(method),
            AmountTender = Money.From(amount), EqAmount = Money.From(amount),
            TotalThisPay = Money.From(amount), AuthorizationCode = reference, ExchangeRate = 1d,
        });
        header.ThisPaid = Money.From(decimal.Round(paid + amount, 4));
        await context.SaveChangesAsync(ct);
    }

    public Task<string> NextControlNumberAsync(CancellationToken ct) =>
        ControlNumberSequencer.NextAsync(context, ct);

    public Task<bool> OrderNumberExistsAsync(string txNumber, CancellationToken ct) =>
        context.TxHeaders.AnyAsync(row => row.TxNumber == txNumber, ct);

    public async Task<bool> LockAndCheckOrderNumberAsync(string txNumber, CancellationToken ct)
    {
        // Serialize attempts to claim the same manually-entered number. The
        // header primary key remains the final safeguard for all transaction types.
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({txNumber}, 0))", ct);
        return await context.TxHeaders.AnyAsync(row => row.TxNumber == txNumber, ct);
    }

    public async Task CreateAsync(OrderPosting posting, CancellationToken ct)
    {
        context.TxHeaders.Add(Header(posting, TransactionType.SalesOrder, "0"));
        AddLinesAndDeposit(posting, TransactionType.SalesOrder);
        AddSalePerson(posting);
        SaveOrderExtra(posting);
        await context.SaveChangesAsync(ct);
    }

    public async Task UpdateAsync(OrderPosting posting, CancellationToken ct)
    {
        var header = await context.TxHeaders.SingleAsync(row => row.TxNumber == posting.TxNumber, ct);
        header.CustomerId = posting.CustomerId;
        header.DateOfEntry = posting.DateOfEntry;
        header.SecondDate = posting.SecondDate;
        header.RefNumber = posting.Reference;
        header.Particulars = posting.Particulars;
        header.TotalSale = Money.From(posting.TotalSale);
        header.TaxA = Money.From(posting.TaxA);
        header.TaxB = Money.From(posting.TaxB);
        header.GrossSale = Money.From(posting.GrossSale);
        header.TotalAmount = Money.From(posting.GrossSale);
        header.TotalQty = posting.TotalQty;
        header.ThisPaid = Money.From(posting.Paid);

        var oldDetails = await context.TxDetails.Where(row => row.TxNumber == posting.TxNumber).ToListAsync(ct);
        context.TxDetails.RemoveRange(oldDetails);
        AddLines(posting, TransactionType.SalesOrder);
        var salesperson = await context.TxSalePersons.SingleOrDefaultAsync(
            row => row.TxNumber == posting.TxNumber && row.SalesRowNo == 1, ct);
        if (salesperson is not null) salesperson.StaffCode = posting.StaffCode;
        SaveOrderExtra(posting);
        await context.SaveChangesAsync(ct);
    }

    public async Task CancelAsync(string txNumber, string reason, string? actor, CancellationToken ct)
    {
        var header = await context.TxHeaders.SingleAsync(row => row.TxNumber == txNumber, ct);
        if (header.Status == "3")
        {
            var invoice = await context.TxHeaders.SingleOrDefaultAsync(
                row => row.TxNumber == header.RefNumber
                    && row.TxType == TransactionType.RetailInvoice, ct);
            if (invoice?.Status != "1")
                throw new xOpti.Application.Pipeline.ValidationFailedException(new[]
                {
                    new xOpti.Application.Pipeline.ValidationFieldError("TxNumber", "refund-required",
                        "Refund the linked invoice before voiding this completed order."),
                });
        }
        header.Status = "2";
        await context.SaveChangesAsync(ct);
    }

    public Task<SalesDocumentDto?> GetOrderAsync(string txNumber, CancellationToken ct) =>
        documents.GetAsync(txNumber, ct);

    public async Task<IReadOnlyList<SalesDocumentDto>> PageOrdersAsync(
        int? customerId, string? status, string? afterTxNumber, int limit, CancellationToken ct)
    {
        var query = context.TxHeaders.AsNoTracking().Where(row => row.TxType == TransactionType.SalesOrder);
        if (customerId is not null) query = query.Where(row => row.CustomerId == customerId);
        if (!string.IsNullOrWhiteSpace(status)) query = query.Where(row => row.Status == status.Trim());
        if (!string.IsNullOrEmpty(afterTxNumber))
            query = query.Where(row => row.TxNumber.CompareTo(afterTxNumber) > 0);

        var numbers = await query.OrderBy(row => row.TxNumber).Take(limit)
            .Select(row => row.TxNumber).ToListAsync(ct);
        var results = new List<SalesDocumentDto>();
        foreach (var number in numbers)
        {
            var document = await documents.GetAsync(number, ct);
            if (document is not null) results.Add(document);
        }
        return results;
    }

    public async Task<IReadOnlyList<SalesDocumentDto>> RecentOrdersAsync(int limit, CancellationToken ct)
    {
        var numbers = await context.TxHeaders.AsNoTracking()
            .Where(row => row.TxType == TransactionType.SalesOrder)
            .OrderByDescending(row => row.DateOfEntry)
            .ThenByDescending(row => row.TxNumber)
            .Take(limit)
            .Select(row => row.TxNumber)
            .ToListAsync(ct);

        var results = new List<SalesDocumentDto>(numbers.Count);
        foreach (var number in numbers)
        {
            var document = await documents.GetAsync(number, ct);
            if (document is not null) results.Add(document);
        }

        return results;
    }

    public async Task<SalesDocumentDto?> GetInvoiceAsync(string invoiceNumber, CancellationToken ct) =>
        await documents.GetAsync(invoiceNumber, ct);

    public async Task<ConversionOutcome?> ConvertAsync(
        string txNumber, IReadOnlyList<TenderInput> tenders, long? sessionId, string? actor,
        DateOnly? deliverOn, CancellationToken ct)
    {
        var order = await context.TxHeaders.AsNoTracking().SingleOrDefaultAsync(row => row.TxNumber == txNumber, ct);
        if (order is null || order.TxType != TransactionType.SalesOrder
            || order.Status is not ("0" or "1")) return null;

        var lines = await context.TxDetails.AsNoTracking().Where(row => row.TxNumber == txNumber)
            .OrderBy(row => row.RowNo).ToListAsync(ct);
        var orderPayments = await context.TxPayments.AsNoTracking()
            .Where(row => row.TxNumber == txNumber)
            .OrderBy(row => row.PaymentLineNo).ToListAsync(ct);
        var deposit = orderPayments.Sum(row => row.TotalThisPay.Amount);
        var tenderTotal = tenders.Sum(row => row.Amount);
        if (decimal.Round(deposit + tenderTotal, 4) < decimal.Round(order.TotalAmount.Amount, 4))
            return null;

        var branchCode = "01";
        if (sessionId is not null)
        {
            var session = await context.CashSessions.AsNoTracking().SingleOrDefaultAsync(row =>
                row.Id == sessionId && row.Status == "open", ct);
            if (session is null)
                throw new xOpti.Application.Pipeline.ValidationFailedException(new[]
                {
                    new xOpti.Application.Pipeline.ValidationFieldError("SessionId", "not-open",
                        "The drawer session is not open; resume or open a session before posting."),
                });
            branchCode = session.BranchCode;
        }

        var invoiceNumber = await allocator.AllocateAsync(TransactionType.RetailInvoice, ct);
        var control = await NextControlNumberAsync(ct);
        var now = DateTimeOffset.UtcNow;
        var invoiceDate = deliverOn is null ? now
            : new DateTimeOffset(deliverOn.Value.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);

        context.TxHeaders.Add(new TxHeader
        {
            TxNumber = invoiceNumber.Value, ControlNumber = control, TxType = TransactionType.RetailInvoice,
            DateOfEntry = invoiceDate, DateOfCreation = now, SecondDate = order.DateOfEntry,
            CustomerId = order.CustomerId,
            RefNumber = txNumber, Particulars = "Order conversion",
            TotalSale = order.TotalSale, TotalCost = order.TotalCost, TaxA = order.TaxA, TaxB = order.TaxB,
            GrossSale = order.GrossSale, TotalAmount = order.TotalAmount, TotalQty = order.TotalQty,
            ThisPaid = Money.Zero, Status = "0",
        });

        var rowNo = 1;
        var totalCost = 0m;
        foreach (var line in lines)
        {
            var lineCost = await InventoryPosting.ConsumeAsync(
                context, line.Sku, line.Qty, invoiceNumber.Value, invoiceDate, branchCode, ct);
            totalCost += lineCost;
            context.TxDetails.Add(new TxDetail
            {
                ControlNumber = control, TxType = TransactionType.RetailInvoice, TxNumber = invoiceNumber.Value,
                DateOfEntry = invoiceDate, RowNo = rowNo++, Sku = line.Sku, Qty = line.Qty,
                UnitAmount = line.UnitAmount,
                UnitCost = Money.From(line.Qty == 0 ? 0m : decimal.Round(lineCost / line.Qty, 4)),
                MarkDownAmount = line.MarkDownAmount, Amount = line.Amount,
                TaxCode = line.TaxCode, Remarks = line.Remarks,
            });
        }

        if (sessionId is not null)
        {
            context.CashSessionTransactions.Add(new CashSessionTransaction
            {
                SessionId = sessionId.Value, TxNumber = invoiceNumber.Value,
                TxType = "RC", OccurredAt = now,
            });
        }

        var paymentLine = 1;
        foreach (var orderPayment in orderPayments)
        {
            context.TxPayments.Add(new TxPayment
            {
                TxNumber = invoiceNumber.Value, PaymentLineNo = paymentLine++, Type = orderPayment.Type,
                CardNumber = orderPayment.CardNumber,
                AuthorizationCode = orderPayment.AuthorizationCode,
                AmountTender = orderPayment.AmountTender,
                ExchangeRate = orderPayment.ExchangeRate,
                EqAmount = orderPayment.EqAmount,
                TotalThisPay = orderPayment.TotalThisPay,
            });
        }
        var remainingBalance = decimal.Round(order.TotalAmount.Amount - deposit, 4);
        var appliedTenders = 0m;
        var change = 0m;
        foreach (var tender in tenders)
        {
            var applied = Math.Min(remainingBalance, tender.Amount);
            remainingBalance = decimal.Round(remainingBalance - applied, 4);
            appliedTenders += applied;
            change += tender.Amount - applied;
            context.TxPayments.Add(new TxPayment
            {
                TxNumber = invoiceNumber.Value, PaymentLineNo = paymentLine++, Type = tender.Method[..1],
                AmountTender = Money.From(tender.TenderAmount ?? tender.Amount),
                ExchangeRate = (double)tender.ExchangeRate,
                EqAmount = Money.From(tender.Amount),
                TotalThisPay = Money.From(applied),
                AuthorizationCode = tender.Reference,
            });
        }
        var invoiceHeader = context.TxHeaders.Local.Single(row => row.TxNumber == invoiceNumber.Value);
        invoiceHeader.ThisPaid = Money.From(deposit + appliedTenders);
        invoiceHeader.Change = Money.From(change);

        var orderHeader = await context.TxHeaders.SingleAsync(row => row.TxNumber == txNumber, ct);
        orderHeader.Status = "3";
        orderHeader.RefNumber = invoiceNumber.Value;
        orderHeader.SecondDate = invoiceDate;
        await context.SaveChangesAsync(ct);

        return new ConversionOutcome(invoiceNumber.Value, lines.Sum(row => row.Qty), totalCost);
    }

    private TxHeader Header(OrderPosting posting, TransactionType type, string status) => new()
    {
        TxNumber = posting.TxNumber, ControlNumber = posting.ControlNumber, TxType = type,
        DateOfEntry = posting.DateOfEntry, DateOfCreation = posting.DateOfCreation,
        SecondDate = posting.SecondDate, RefNumber = posting.Reference,
        CustomerId = posting.CustomerId, Particulars = posting.Particulars,
        TotalSale = Money.From(posting.TotalSale), TaxA = Money.From(posting.TaxA),
        TaxB = Money.From(posting.TaxB), GrossSale = Money.From(posting.GrossSale),
        TotalAmount = Money.From(posting.GrossSale), TotalQty = posting.TotalQty,
        ThisPaid = Money.From(posting.Paid), Change = Money.From(posting.Change), Status = status,
    };

    private void AddLinesAndDeposit(OrderPosting posting, TransactionType type)
    {
        AddLines(posting, type);
        var paymentLine = 1;
        var remaining = posting.GrossSale;
        if (posting.LegacyDeposit > 0)
        {
            context.TxPayments.Add(new TxPayment
            {
                TxNumber = posting.TxNumber, PaymentLineNo = paymentLine++, Type = "D",
                AmountTender = Money.From(posting.LegacyDeposit),
                EqAmount = Money.From(posting.LegacyDeposit),
                TotalThisPay = Money.From(posting.LegacyDeposit),
            });
            remaining = decimal.Round(remaining - posting.LegacyDeposit, 4);
        }

        foreach (var tender in posting.Tenders)
        {
            var applied = Math.Min(remaining, tender.LocalAmount);
            context.TxPayments.Add(new TxPayment
            {
                TxNumber = posting.TxNumber,
                PaymentLineNo = paymentLine++,
                Type = PaymentType(tender.Method),
                AmountTender = Money.From(tender.TenderAmount),
                ExchangeRate = (double)tender.ExchangeRate,
                EqAmount = Money.From(tender.LocalAmount),
                TotalThisPay = Money.From(applied),
                AuthorizationCode = tender.Reference,
            });
            remaining = decimal.Round(remaining - applied, 4);
        }
    }

    private void AddLines(OrderPosting posting, TransactionType type)
    {
        var rowNo = 1;
        foreach (var line in posting.Lines)
        {
            context.TxDetails.Add(new TxDetail
            {
                ControlNumber = posting.ControlNumber, TxType = type, TxNumber = posting.TxNumber,
                DateOfEntry = posting.DateOfEntry, RowNo = rowNo++, Sku = line.Sku, Qty = line.Quantity,
                UnitAmount = Money.From(line.UnitAmount), MarkDownAmount = Money.From(line.DiscountAmount),
                Amount = Money.From(line.Amount), TaxCode = line.TaxCode,
            });
        }
    }

    private void SaveOrderExtra(OrderPosting posting)
    {
        var extra = context.TxSOrderExtras.Local.SingleOrDefault(row => row.TxNumber == posting.TxNumber);
        extra ??= context.TxSOrderExtras.Find(posting.TxNumber);
        if (extra is null)
        {
            extra = new TxSOrderExtra { TxNumber = posting.TxNumber };
            context.TxSOrderExtras.Add(extra);
        }
        extra.Mail = posting.Mail;
        extra.Msd = posting.Msd;
        extra.Redo = posting.Redo;
        extra.Warranty = posting.Warranty;
    }

    private static string PaymentType(string method)
    {
        var value = method.Trim();
        return value.Length > 0 ? value[..1].ToUpperInvariant() : "D";
    }

    private void AddSalePerson(OrderPosting posting) =>
        context.TxSalePersons.Add(new TxSalePerson
        {
            TxNumber = posting.TxNumber, SalesRowNo = 1, StaffCode = posting.StaffCode,
        });
}
