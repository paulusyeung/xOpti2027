using xOpti.Application.Common;

namespace xOpti.Application.Pipeline;

/// <summary>
/// Legacy permission markers remain part of request contracts for compatibility,
/// but user-facing access is controlled by authentication and Security > RBAC.
/// </summary>
public sealed class PermissionBehavior<TRequest, TResponse>
    : IBehavior<TRequest, TResponse>
    where TRequest : IRequest<TResponse>
{
    public Task<TResponse> Handle(
        TRequest request,
        CancellationToken cancellationToken,
        RequestHandlerDelegate<TResponse> next)
    {
        return next();
    }
}
