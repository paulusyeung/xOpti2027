using FluentValidation;
using xOpti.Application.Authorization;
using xOpti.Application.Common;
using xOpti.Application.Customers;
using xOpti.Application.Pipeline;

namespace xOpti.Application.Sales.Documents;

public sealed record OrderPlannerItemDto(
    string OrderNumber,
    DateTimeOffset OrderedOn,
    DateTimeOffset? DeliverOn,
    string? Particular,
    decimal OrderAmount,
    string? Status,
    string StatusText,
    string? Staff,
    string? CustomerName,
    string? HomePhone);

public sealed record ListOrderPlannerQuery(
    DateOnly From, DateOnly To, IReadOnlyList<string> Statuses)
    : IQuery<IReadOnlyList<OrderPlannerItemDto>>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.SalesOrderCreate };
}

public sealed class ListOrderPlannerQueryValidator : AbstractValidator<ListOrderPlannerQuery>
{
    public ListOrderPlannerQueryValidator()
    {
        RuleFor(x => x.To).GreaterThanOrEqualTo(x => x.From);
        RuleFor(x => x.Statuses).NotEmpty();
        RuleForEach(x => x.Statuses).Must(status =>
            status is "0" or "1" or "2" or "3");
    }
}

public sealed class ListOrderPlannerHandler(ISalesDocumentStore store)
    : IRequestHandler<ListOrderPlannerQuery, IReadOnlyList<OrderPlannerItemDto>>
{
    public Task<IReadOnlyList<OrderPlannerItemDto>> Handle(
        ListOrderPlannerQuery request, CancellationToken ct) =>
        store.ListOrderPlannerAsync(request.From, request.To, request.Statuses, ct);
}
