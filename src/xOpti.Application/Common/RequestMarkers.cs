namespace xOpti.Application.Common;

/// <summary>Requests that need an idempotency key (sales, invoices, payments).</summary>
public interface IRequiresIdempotencyKey
{
    string? IdempotencyKey { get; }
}

/// <summary>Legacy permission metadata retained for request-contract compatibility.</summary>
public interface IHasPermissions
{
    IReadOnlyList<string> RequiredPermissions { get; }
}
