using System.Text.Json;
using FluentValidation;
using xOpti.Application.Authorization;
using xOpti.Application.Common;
using xOpti.Application.Pipeline;
using xOpti.Application.Optical;
using xOpti.Application.Payments;
using xOpti.Application.Ports;
using xOpti.Application.Sales.Documents;
using xOpti.Domain.Rules;
using xOpti.Domain.Values;

namespace xOpti.Application.Sales.OrderEntry;

public sealed record OrderLineInput(
    string Sku, int Quantity, decimal? UnitAmount, string TaxCode, decimal DiscountAmount = 0m);

public sealed record OrderPosting(
    string TxNumber, string ControlNumber, int CustomerId, string StaffCode,
    IReadOnlyList<OrderComputedLine> Lines, decimal TotalSale, decimal TaxA, decimal TaxB,
    decimal GrossSale, decimal Paid, decimal Change, int TotalQty, DateTimeOffset DateOfEntry,
    DateTimeOffset DateOfCreation, DateTimeOffset? SecondDate, string Particulars,
    string? Reference, bool Mail, bool Msd, bool Redo, bool Warranty,
    IReadOnlyList<OrderTenderInput> Tenders, decimal LegacyDeposit);

public sealed record OrderComputedLine(
    string Sku, int Quantity, decimal UnitAmount, decimal DiscountAmount,
    decimal Amount, string TaxCode, decimal TaxA, decimal TaxB);

public sealed record CustomerLookupDto(int Id, string? FullName, string? VipCode);

public sealed record SalesItemLookupDto(
    string Sku, string? Name, decimal? RetailPrice, string? TaxCode, int QtyOnHand,
    string? SupplierCode, string? SupplierName, string? BrandCode, string? BrandDescription,
    string? Model = null, string? Size = null);

public sealed record PosLookupOptionDto(string Code, string Name);

public sealed record PosItemFilterOptionsDto(
    IReadOnlyList<PosLookupOptionDto> Suppliers,
    IReadOnlyList<PosLookupOptionDto> Brands);

public sealed record PosContextDto(double TaxARate, double TaxBRate);

public sealed record PosStaffOptionDto(string Code, string Name);

public sealed record NextSalesOrderNumberDto(string OrderNumber);

public sealed record ReserveNextSalesOrderNumberCommand
    : ICommand<NextSalesOrderNumberDto>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.SalesOrderCreate };
}

public sealed class ReserveNextSalesOrderNumberHandler(
    IUnitOfWork unitOfWork, IControlNumberAllocator allocator, IOrderStore store)
    : IRequestHandler<ReserveNextSalesOrderNumberCommand, NextSalesOrderNumberDto>
{
    public Task<NextSalesOrderNumberDto> Handle(
        ReserveNextSalesOrderNumberCommand request, CancellationToken ct) =>
        unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            while (true)
            {
                var number = await allocator.AllocateAsync(TransactionType.SalesOrder, token);
                if (number.Sequence > 99_999_999)
                    throw new ValidationFailedException(new[]
                    {
                        new ValidationFieldError("OrderNumber", "sequence-exhausted",
                            "No available 8-digit sales order number remains."),
                    });

                var suffix = number.Sequence.ToString("D8", System.Globalization.CultureInfo.InvariantCulture);
                if (!await store.OrderNumberExistsAsync(number.Value, token))
                    return new NextSalesOrderNumberDto(suffix);
            }
        }, ct);
}

public sealed record OrderTenderInput(
    string Method, decimal TenderAmount, decimal ExchangeRate, decimal LocalAmount, string? Reference);

public sealed record OrderEntryFields(
    DateOnly? OrderedOn, DateOnly? DeliverOn, string? Particulars, string? Reference,
    bool Mail, bool Msd, bool Redo, bool Warranty, IReadOnlyList<OrderTenderInput>? Tenders);

public interface IOrderStore
{
    Task<bool> CustomerExistsAsync(int customerId, CancellationToken ct);
    Task<IReadOnlyList<CustomerLookupDto>> SearchCustomersAsync(
        string? search, int limit, CancellationToken ct);
    Task<IReadOnlyList<PosStaffOptionDto>> StaffOptionsAsync(CancellationToken ct);
    Task<IReadOnlyList<SalesItemLookupDto>> SearchItemsAsync(
        string? search, int limit, string? supplierCode, string? brandCode, CancellationToken ct,
        string? model = null, string? size = null);
    Task<PosItemFilterOptionsDto> ItemFilterOptionsAsync(CancellationToken ct);
    Task<IReadOnlyList<string>> MissingSkusAsync(IEnumerable<string> skus, CancellationToken ct);
    Task<IReadOnlyDictionary<string, decimal?>> RetailPricesAsync(
        IEnumerable<string> skus, CancellationToken ct);
    Task<(double GstRate, double PstRate)> TaxRatesAsync(CancellationToken ct);
    Task<IReadOnlyList<PaymentMethodDto>> PaymentMethodsAsync(CancellationToken ct);
    Task AddDepositAsync(string txNumber, decimal amount, string method, string? reference,
        CancellationToken ct);
    Task<string> NextControlNumberAsync(CancellationToken ct);
    Task<bool> OrderNumberExistsAsync(string txNumber, CancellationToken ct);
    Task<bool> LockAndCheckOrderNumberAsync(string txNumber, CancellationToken ct);
    Task CreateAsync(OrderPosting posting, CancellationToken ct);
    Task UpdateAsync(OrderPosting posting, CancellationToken ct);
    Task CancelAsync(string txNumber, string reason, string? actor, CancellationToken ct);
    Task<SalesDocumentDto?> GetOrderAsync(string txNumber, CancellationToken ct);
    Task<IReadOnlyList<SalesDocumentDto>> PageOrdersAsync(
        int? customerId, string? status, string? afterTxNumber, int limit, CancellationToken ct);
    Task<IReadOnlyList<SalesDocumentDto>> RecentOrdersAsync(int limit, CancellationToken ct);
    Task<ConversionOutcome?> ConvertAsync(
        string txNumber, IReadOnlyList<TenderInput> tenders, long? sessionId, string? actor,
        DateOnly? deliverOn, CancellationToken ct);
    Task<SalesDocumentDto?> GetInvoiceAsync(string invoiceNumber, CancellationToken ct);
}

public sealed record TenderInput(
    string Method, decimal Amount, string? Reference, decimal? TenderAmount = null,
    decimal ExchangeRate = 1m);

public sealed record ConversionOutcome(string InvoiceNumber, int IssuedQuantity, decimal TotalCost);

public sealed record CreateOrderCommand(
    int CustomerId, string StaffCode, IReadOnlyList<OrderLineInput> Lines,
    decimal DepositAmount, string Reason, string? IdempotencyKey, string OrderNumber,
    OrderEntryFields? Fields = null)
    : ICommand<SalesDocumentDto>, IRequiresIdempotencyKey, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.SalesOrderCreate };
}

public sealed record UpdateOrderCommand(
    string TxNumber, int CustomerId, string StaffCode, IReadOnlyList<OrderLineInput> Lines,
    decimal DepositAmount, string Reason, OrderEntryFields? Fields = null)
    : ICommand<SalesDocumentDto>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.SalesOrderCreate };
}

public sealed record CancelOrderCommand(string TxNumber, string Reason)
    : ICommand<bool>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.SalesOrderCreate };
}

public sealed record ConvertOrderCommand(
    string TxNumber, IReadOnlyList<TenderInput> Tenders, long? SessionId, string Reason,
    string? IdempotencyKey, DateOnly? DeliverOn = null)
    : ICommand<SalesDocumentDto>, IRequiresIdempotencyKey, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.SalesInvoicePost };
}

public sealed class OrderLineValidator : AbstractValidator<OrderLineInput>
{
    public OrderLineValidator()
    {
        RuleFor(x => x.Sku).NotEmpty().MaximumLength(13);
        RuleFor(x => x.Quantity).GreaterThan(0);
        RuleFor(x => x.UnitAmount).GreaterThanOrEqualTo(0).When(x => x.UnitAmount is not null);
        RuleFor(x => x.DiscountAmount).GreaterThanOrEqualTo(0);
        RuleFor(x => x.TaxCode).MaximumLength(1);
    }
}

public sealed class CreateOrderCommandValidator : AbstractValidator<CreateOrderCommand>
{
    public CreateOrderCommandValidator()
    {
        RuleFor(x => x.CustomerId).GreaterThan(0);
        RuleFor(x => x.OrderNumber)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .Matches(@"^\d{1,8}$")
            .WithMessage("Enter an order number using 1 to 8 digits.");
        RuleFor(x => x.StaffCode).NotEmpty().MaximumLength(4);
        RuleFor(x => x.Lines).NotEmpty();
        RuleForEach(x => x.Lines).SetValidator(new OrderLineValidator());
        RuleFor(x => x.DepositAmount).GreaterThanOrEqualTo(0);
        RuleFor(x => x.Reason).NotEmpty().MinimumLength(3).MaximumLength(500);
        RuleForEach(x => x.Fields!.Tenders!).ChildRules(tender =>
        {
            tender.RuleFor(row => row.Method).NotEmpty().MaximumLength(2);
            tender.RuleFor(row => row.TenderAmount).GreaterThanOrEqualTo(0);
            tender.RuleFor(row => row.ExchangeRate).GreaterThan(0);
            tender.RuleFor(row => row.LocalAmount).GreaterThanOrEqualTo(0);
            tender.RuleFor(row => row.Reference).MaximumLength(10);
        }).When(x => x.Fields?.Tenders is not null);
    }
}

public sealed class UpdateOrderCommandValidator : AbstractValidator<UpdateOrderCommand>
{
    public UpdateOrderCommandValidator()
    {
        RuleFor(x => x.TxNumber).NotEmpty();
        RuleFor(x => x.CustomerId).GreaterThan(0);
        RuleFor(x => x.StaffCode).NotEmpty().MaximumLength(4);
        RuleFor(x => x.Lines).NotEmpty();
        RuleForEach(x => x.Lines).SetValidator(new OrderLineValidator());
        RuleFor(x => x.Reason).NotEmpty().MinimumLength(3).MaximumLength(500);
        RuleForEach(x => x.Fields!.Tenders!).ChildRules(tender =>
        {
            tender.RuleFor(row => row.Method).NotEmpty().MaximumLength(2);
            tender.RuleFor(row => row.TenderAmount).GreaterThanOrEqualTo(0);
            tender.RuleFor(row => row.ExchangeRate).GreaterThan(0);
            tender.RuleFor(row => row.LocalAmount).GreaterThanOrEqualTo(0);
            tender.RuleFor(row => row.Reference).MaximumLength(10);
        }).When(x => x.Fields?.Tenders is not null);
    }
}

public sealed class CancelOrderCommandValidator : AbstractValidator<CancelOrderCommand>
{
    public CancelOrderCommandValidator()
    {
        RuleFor(x => x.TxNumber).NotEmpty();
        RuleFor(x => x.Reason).NotEmpty().MinimumLength(3).MaximumLength(500);
    }
}

public sealed class ConvertOrderCommandValidator : AbstractValidator<ConvertOrderCommand>
{
    public ConvertOrderCommandValidator()
    {
        RuleFor(x => x.TxNumber).NotEmpty();
        RuleFor(x => x.Reason).NotEmpty().MinimumLength(3).MaximumLength(500);
        RuleForEach(x => x.Tenders).ChildRules(tender =>
        {
            tender.RuleFor(x => x.Method).NotEmpty().MaximumLength(2);
            tender.RuleFor(x => x.Amount).GreaterThan(0);
            tender.RuleFor(x => x.Reference).MaximumLength(10);
            tender.RuleFor(x => x.TenderAmount).GreaterThan(0).When(x => x.TenderAmount is not null);
            tender.RuleFor(x => x.ExchangeRate).GreaterThan(0);
        });
    }
}

internal static class OrderPricing
{
    public static (OrderPosting Posting, List<OrderComputedLine> Lines) Compute(
        string txNumber, string controlNumber, int customerId, string staffCode,
        IReadOnlyList<OrderLineInput> lines, decimal deposit, OrderEntryFields? fields,
        (double GstRate, double PstRate) rates, DateTimeOffset now, decimal? paidOverride = null)
    {
        var priced = SalesPricing.Price(
            lines.Select(line => new PricingLineInput(line.Sku, line.Quantity,
                line.UnitAmount ?? 0m, line.DiscountAmount, line.TaxCode)).ToList(),
            rates);
        var computed = priced.Lines
            .Select(line => new OrderComputedLine(line.Sku, line.Quantity, line.UnitAmount,
                line.DiscountAmount, line.Amount, line.TaxCode, line.TaxA, line.TaxB))
            .ToList();

        var tenders = fields?.Tenders ?? Array.Empty<OrderTenderInput>();
        var requestedPaid = deposit + tenders.Sum(row => row.LocalAmount);
        if (deposit > priced.GrossSale)
            throw new ValidationFailedException(new[]
            {
                new ValidationFieldError("DepositAmount", "over-total",
                    "The deposit cannot exceed the order total."),
            });
        var paid = paidOverride ?? Math.Min(requestedPaid, priced.GrossSale);
        var orderedOn = fields?.OrderedOn ?? DateOnly.FromDateTime(now.UtcDateTime);
        var deliverOn = fields?.DeliverOn;
        var posting = new OrderPosting(txNumber, controlNumber, customerId, staffCode, computed,
            priced.TotalSale, priced.TaxA, priced.TaxB, priced.GrossSale, paid,
            paidOverride is null ? Math.Max(0m, requestedPaid - priced.GrossSale) : 0m,
            priced.TotalQty, new DateTimeOffset(orderedOn.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero),
            now, deliverOn is null ? null
                : new DateTimeOffset(deliverOn.Value.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero),
            fields?.Particulars?.Trim() ?? "Sale order", fields?.Reference?.Trim(),
            fields?.Mail ?? false, fields?.Msd ?? false, fields?.Redo ?? false,
            fields?.Warranty ?? false, tenders, deposit);
        return (posting, computed);
    }
}

public sealed class CreateOrderHandler(
    IUnitOfWork unitOfWork, IOrderStore store,
    IAuditRecorder audit, IClock clock, ICurrentPrincipal principal, IPosPolicy policy)
    : IRequestHandler<CreateOrderCommand, SalesDocumentDto>
{
    public Task<SalesDocumentDto> Handle(CreateOrderCommand request, CancellationToken ct) =>
        unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            var txNumber = $"SA{request.OrderNumber}";
            if (await store.LockAndCheckOrderNumberAsync(txNumber, token))
                throw new ValidationFailedException(new[]
                {
                    new ValidationFieldError("OrderNumber", "in-use", "Order Number is used."),
                });

            var (lines, overrides) = await ValidateAndResolveAsync(
                store, request.CustomerId, request.Lines, principal, policy, token);
            var control = await store.NextControlNumberAsync(token);
            var (posting, _) = OrderPricing.Compute(txNumber, control, request.CustomerId,
                request.StaffCode, lines, request.DepositAmount, request.Fields,
                await store.TaxRatesAsync(token), clock.UtcNow);
            await store.CreateAsync(posting, token);
            await audit.RecordAsync(new AuditRecord("order.create", "TxHeader", txNumber,
                JsonSerializer.Serialize(new { reason = request.Reason, total = posting.GrossSale })), token);
            await PriceOverrideRules.RecordAuditAsync(audit, txNumber, overrides, request.Reason, token);
            return await store.GetOrderAsync(txNumber, token) ?? throw new InvalidOperationException();
        }, ct);

    internal static async Task<(List<OrderLineInput> Lines, IReadOnlyList<PriceOverrideNote> Overrides)>
        ValidateAndResolveAsync(
            IOrderStore store, int customerId, IReadOnlyList<OrderLineInput> lines,
            ICurrentPrincipal principal, IPosPolicy policy, CancellationToken ct)
    {
        if (!await store.CustomerExistsAsync(customerId, ct))
            throw new ValidationFailedException(new[]
            {
                new ValidationFieldError("CustomerId", "not-found", "Customer was not found."),
            });
        var missing = await store.MissingSkusAsync(lines.Select(line => line.Sku), ct);
        if (missing.Count > 0)
            throw new ValidationFailedException(new[]
            {
                new ValidationFieldError("Sku", "not-found", $"Unknown SKU(s): {string.Join(", ", missing)}."),
            });

        var retailPrices = await store.RetailPricesAsync(lines.Select(line => line.Sku), ct);
        var resolved = lines.Select(line => line with
        {
            UnitAmount = line.UnitAmount ?? retailPrices.GetValueOrDefault(line.Sku) ?? 0m,
        }).ToList();
        var overrides = PriceOverrideRules.Validate(
            resolved.Select(line => new PricingLineInput(line.Sku, line.Quantity,
                line.UnitAmount ?? 0m, line.DiscountAmount, line.TaxCode)).ToList(),
            retailPrices, PriceOverrideRules.CanOverride(principal), policy.DiscountThresholdPercent);
        return (resolved, overrides);
    }

}

public sealed class UpdateOrderHandler(
    IUnitOfWork unitOfWork, IOrderStore store, IAuditRecorder audit,
    ICurrentPrincipal principal, IPosPolicy policy)
    : IRequestHandler<UpdateOrderCommand, SalesDocumentDto>
{
    public Task<SalesDocumentDto> Handle(UpdateOrderCommand request, CancellationToken ct) =>
        unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            var existing = await store.GetOrderAsync(request.TxNumber, token);
            if (existing is null || existing.Kind != "Order")
                throw new ValidationFailedException(new[]
                {
                    new ValidationFieldError("TxNumber", "not-found", "Sale order was not found."),
                });
            if (existing.Status is not ("0" or "1"))
                throw new ValidationFailedException(new[]
                {
                    new ValidationFieldError("TxNumber", "not-editable",
                        "Only open or confirmed orders can be updated."),
                });

            var (lines, overrides) = await CreateOrderHandler.ValidateAndResolveAsync(
                store, request.CustomerId, request.Lines, principal, policy, token);
            var fields = request.Fields ?? new OrderEntryFields(
                null, null, existing.Particulars, existing.RefNumber,
                existing.Mail, existing.Msd, existing.Redo, existing.Warranty, null);
            fields = fields with
            {
                OrderedOn = fields.OrderedOn
                    ?? DateOnly.FromDateTime(existing.DateOfEntry.UtcDateTime),
                DeliverOn = fields.DeliverOn
                    ?? (existing.SecondDate is null
                        ? null
                        : DateOnly.FromDateTime(existing.SecondDate.Value.UtcDateTime)),
            };
            // Detail rows share the header's composite key, so an edit keeps the
            // original entry timestamp instead of restamping the lines.
            var (posting, _) = OrderPricing.Compute(existing.TxNumber, existing.ControlNumber,
                request.CustomerId, request.StaffCode, lines, 0m, fields,
                await store.TaxRatesAsync(token), DateTimeOffset.UtcNow, existing.Paid);
            if (posting.Paid > posting.GrossSale)
                throw new ValidationFailedException(new[]
                {
                    new ValidationFieldError("Lines", "below-deposits",
                        $"The revised order total {posting.GrossSale:0.00} is below its recorded deposits "
                        + $"{existing.Paid:0.00}. Refund the deposit before reducing the order total."),
                });
            await store.UpdateAsync(posting, token);
            await audit.RecordAsync(new AuditRecord("order.update", "TxHeader", existing.TxNumber,
                JsonSerializer.Serialize(new { reason = request.Reason, total = posting.GrossSale })), token);
            await PriceOverrideRules.RecordAuditAsync(
                audit, existing.TxNumber, overrides, request.Reason, token);
            return await store.GetOrderAsync(existing.TxNumber, token) ?? existing;
        }, ct);
}

public sealed class CancelOrderHandler(
    IUnitOfWork unitOfWork, IOrderStore store, IAuditRecorder audit, ICurrentPrincipal principal)
    : IRequestHandler<CancelOrderCommand, bool>
{
    public Task<bool> Handle(CancelOrderCommand request, CancellationToken ct) =>
        unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            var existing = await store.GetOrderAsync(request.TxNumber, token);
            if (existing is null || existing.Kind != "Order")
                throw new ValidationFailedException(new[]
                {
                    new ValidationFieldError("TxNumber", "not-found", "Sale order was not found."),
                });
            if (existing.Status is not ("0" or "3"))
                throw new ValidationFailedException(new[]
                {
                    new ValidationFieldError("TxNumber", "not-cancellable",
                        "Only open orders or refunded completed orders can be cancelled."),
                });

            await store.CancelAsync(existing.TxNumber, request.Reason, principal.UserId, token);
            await audit.RecordAsync(new AuditRecord("order.cancel", "TxHeader", existing.TxNumber,
                JsonSerializer.Serialize(new { reason = request.Reason })), token);
            return true;
        }, ct);
}

public sealed class ConvertOrderHandler(
    IUnitOfWork unitOfWork, IOrderStore store, IAuditRecorder audit,
    IOpticalOrderStore opticalStore, IPrescriptionPolicy prescriptionPolicy)
    : IRequestHandler<ConvertOrderCommand, SalesDocumentDto>
{
    public Task<SalesDocumentDto> Handle(ConvertOrderCommand request, CancellationToken ct) =>
        unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            var order = await store.GetOrderAsync(request.TxNumber, token);
            if (order is null || order.Kind != "Order")
                throw new ValidationFailedException(new[]
                {
                    new ValidationFieldError("TxNumber", "not-found", "Sale order was not found."),
                });

            if (order.Status == "3" && !string.IsNullOrWhiteSpace(order.RefNumber))
            {
                return await store.GetInvoiceAsync(order.RefNumber, token)
                    ?? throw new InvalidOperationException("Converted invoice was not found.");
            }

            if (order.Status is not ("0" or "1"))
                throw new ValidationFailedException(new[]
                {
                    new ValidationFieldError("TxNumber", "not-convertible",
                        "Only open or confirmed orders can be invoiced."),
                });

            var opticalIssues = await opticalStore.ConversionIssuesAsync(
                request.TxNumber, prescriptionPolicy.RequireVerificationBeforeOrder, token);
            if (opticalIssues.Count > 0)
                throw new ValidationFailedException(new[]
                {
                    new ValidationFieldError("Optical", "not-ready",
                        string.Join(" ", opticalIssues)),
                });

            // Only the outstanding balance is tendered; the deposit is already on
            // the order and is applied once during conversion.
            var remaining = decimal.Round(order.Balance, 4);
            foreach (var tender in request.Tenders)
            {
                var method = tender.Method.Trim();
                if (method.Length > 0) method = method[..1].ToUpperInvariant();
                if (tender.Amount > remaining && method != "C")
                    throw new ValidationFailedException(new[]
                    {
                        new ValidationFieldError("Tenders", "over-tender",
                            $"A non-cash tender cannot exceed the outstanding balance {order.Balance:0.00}."),
                    });
                remaining = decimal.Round(Math.Max(0m, remaining - tender.Amount), 4);
            }
            if (remaining > 0m)
                throw new ValidationFailedException(new[]
                {
                    new ValidationFieldError("Tenders", "balance-mismatch",
                        $"Tenders are short by {remaining:0.00}."),
                });

            var outcome = await store.ConvertAsync(
                request.TxNumber, request.Tenders, request.SessionId, null, request.DeliverOn, token)
                ?? throw new ValidationFailedException(new[]
                {
                    new ValidationFieldError("TxNumber", "conversion-failed", "Order could not be converted."),
                });

            await audit.RecordAsync(new AuditRecord("order.convert", "TxHeader", outcome.InvoiceNumber,
                JsonSerializer.Serialize(new
                {
                    reason = request.Reason, order = request.TxNumber,
                    issued = outcome.IssuedQuantity, cost = outcome.TotalCost,
                })), token);

            return await store.GetInvoiceAsync(outcome.InvoiceNumber, token)
                ?? throw new InvalidOperationException("Invoice was not found after conversion.");
        }, ct);
}

public sealed record ListOrdersQuery(int? CustomerId, string? Status, string? Cursor, int PageSize)
    : IQuery<PagedResult<SalesDocumentDto>>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.SalesOrderCreate };

    public string? AfterTxNumber => Cursor is null ? null : KeysetCursor.Decode(Cursor);
}

public sealed class ListOrdersHandler(IOrderStore store)
    : IRequestHandler<ListOrdersQuery, PagedResult<SalesDocumentDto>>
{
    public async Task<PagedResult<SalesDocumentDto>> Handle(ListOrdersQuery request, CancellationToken ct)
    {
        var rows = await store.PageOrdersAsync(request.CustomerId, request.Status,
            request.AfterTxNumber, request.PageSize + 1, ct);
        var hasMore = rows.Count > request.PageSize;
        var page = hasMore ? rows.Take(request.PageSize).ToList() : rows.ToList();
        return new PagedResult<SalesDocumentDto>(page,
            hasMore ? KeysetCursor.Encode(page[^1].TxNumber) : null);
    }
}

public sealed record ListRecentOrdersQuery(int Limit)
    : IQuery<IReadOnlyList<SalesDocumentDto>>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.SalesOrderCreate };
}

public sealed class ListRecentOrdersHandler(IOrderStore store)
    : IRequestHandler<ListRecentOrdersQuery, IReadOnlyList<SalesDocumentDto>>
{
    public Task<IReadOnlyList<SalesDocumentDto>> Handle(ListRecentOrdersQuery request, CancellationToken ct) =>
        store.RecentOrdersAsync(Math.Clamp(request.Limit, 1, 100), ct);
}

public sealed record SearchPosCustomersQuery(string? Search, int Limit)
    : IQuery<IReadOnlyList<CustomerLookupDto>>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.SalesOrderCreate };
}

public sealed class SearchPosCustomersHandler(IOrderStore store)
    : IRequestHandler<SearchPosCustomersQuery, IReadOnlyList<CustomerLookupDto>>
{
    public Task<IReadOnlyList<CustomerLookupDto>> Handle(
        SearchPosCustomersQuery request, CancellationToken ct) =>
        store.SearchCustomersAsync(request.Search, Math.Clamp(request.Limit, 1, 50), ct);
}

public sealed record SearchPosItemsQuery(
    string? Search, int Limit, string? SupplierCode, string? BrandCode,
    string? Model = null, string? Size = null)
    : IQuery<IReadOnlyList<SalesItemLookupDto>>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.SalesOrderCreate };
}

public sealed class SearchPosItemsHandler(IOrderStore store)
    : IRequestHandler<SearchPosItemsQuery, IReadOnlyList<SalesItemLookupDto>>
{
    public Task<IReadOnlyList<SalesItemLookupDto>> Handle(
        SearchPosItemsQuery request, CancellationToken ct) =>
        store.SearchItemsAsync(request.Search, Math.Clamp(request.Limit, 1, 50),
            request.SupplierCode, request.BrandCode, ct, request.Model, request.Size);
}

public sealed record GetPosItemFilterOptionsQuery : IQuery<PosItemFilterOptionsDto>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.SalesOrderCreate };
}

public sealed class GetPosItemFilterOptionsHandler(IOrderStore store)
    : IRequestHandler<GetPosItemFilterOptionsQuery, PosItemFilterOptionsDto>
{
    public Task<PosItemFilterOptionsDto> Handle(
        GetPosItemFilterOptionsQuery request, CancellationToken ct) =>
        store.ItemFilterOptionsAsync(ct);
}

public sealed record GetPosContextQuery : IQuery<PosContextDto>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.SalesOrderCreate };
}

public sealed class GetPosContextHandler(IOrderStore store)
    : IRequestHandler<GetPosContextQuery, PosContextDto>
{
    public async Task<PosContextDto> Handle(GetPosContextQuery request, CancellationToken ct)
    {
        var rates = await store.TaxRatesAsync(ct);
        return new PosContextDto(rates.GstRate, rates.PstRate);
    }
}

public sealed record GetPosStaffOptionsQuery
    : IQuery<IReadOnlyList<PosStaffOptionDto>>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.SalesOrderCreate };
}

public sealed class GetPosStaffOptionsHandler(IOrderStore store)
    : IRequestHandler<GetPosStaffOptionsQuery, IReadOnlyList<PosStaffOptionDto>>
{
    public Task<IReadOnlyList<PosStaffOptionDto>> Handle(
        GetPosStaffOptionsQuery request, CancellationToken ct) =>
        store.StaffOptionsAsync(ct);
}

public sealed record AddOrderDepositCommand(
    string TxNumber, decimal Amount, string Method, string? Reference, string Reason,
    string? IdempotencyKey)
    : ICommand<SalesDocumentDto>, IRequiresIdempotencyKey, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.SalesOrderCreate };
}

public sealed class AddOrderDepositCommandValidator : AbstractValidator<AddOrderDepositCommand>
{
    public AddOrderDepositCommandValidator()
    {
        RuleFor(x => x.TxNumber).NotEmpty();
        RuleFor(x => x.Amount).GreaterThan(0);
        RuleFor(x => x.Method).NotEmpty().MaximumLength(2);
        RuleFor(x => x.Reference).MaximumLength(10)
            .Must(reference => reference is null
                || !System.Text.RegularExpressions.Regex.IsMatch(reference, "\\d{12,}"))
            .WithMessage("The reference must be an opaque terminal reference, not card data.");
        RuleFor(x => x.Reason).NotEmpty().MinimumLength(3).MaximumLength(500);
    }
}

public sealed class AddOrderDepositHandler(
    IUnitOfWork unitOfWork, IOrderStore store, IAuditRecorder audit,
    IPaymentTerminal terminal)
    : IRequestHandler<AddOrderDepositCommand, SalesDocumentDto>
{
    public Task<SalesDocumentDto> Handle(AddOrderDepositCommand request, CancellationToken ct) =>
        unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            var order = await store.GetOrderAsync(request.TxNumber, token);
            if (order is null || order.Kind != "Order")
                throw new ValidationFailedException(new[]
                {
                    new ValidationFieldError("TxNumber", "not-found", "Sale order was not found."),
                });
            if (order.Status != "0")
                throw new ValidationFailedException(new[]
                {
                    new ValidationFieldError("TxNumber", "not-open", "Only open orders can take a deposit."),
                });
            if (request.Amount > order.Balance)
                throw new ValidationFailedException(new[]
                {
                    new ValidationFieldError("Amount", "over-balance",
                        $"The deposit cannot exceed the balance {order.Balance:0.00}."),
                });

            var methods = await store.PaymentMethodsAsync(token);
            await TenderAuthorization.AuthorizeAsync(
                methods.Select(method => method.Code).ToHashSet(StringComparer.OrdinalIgnoreCase),
                new[] { (request.Method, request.Amount, request.Reference) },
                terminal, request.IdempotencyKey, token);

            await store.AddDepositAsync(order.TxNumber, request.Amount, request.Method,
                request.Reference, token);
            await audit.RecordAsync(new AuditRecord("order.deposit", "TxHeader", order.TxNumber,
                JsonSerializer.Serialize(new
                {
                    reason = request.Reason, amount = request.Amount,
                    method = request.Method, reference = request.Reference,
                })), token);
            return await store.GetOrderAsync(order.TxNumber, token)
                ?? throw new InvalidOperationException("Order was not found after the deposit.");
        }, ct);
}
