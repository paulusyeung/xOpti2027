using xOpti.Application.Authorization;
using xOpti.Application.Common;
using xOpti.Application.Ports;

namespace xOpti.Application.Purchasing.ReceiveStock;

/// <summary>
/// Read-only staff and supplier choices for the Stock Received header.
/// Exposed under the receiving permission so the screen does not need
/// master-data maintenance rights to populate its dropdowns.
/// </summary>
public sealed record ReceivingStaffDto(string Code, string FullName);

public sealed record ReceivingSupplierDto(string Code, string Name);

public sealed record ReceivingBranchDto(string Code, string Name);

public sealed record ReceivingBranchesDto(
    string? DefaultBranchCode, IReadOnlyList<ReceivingBranchDto> Branches);

public interface IReceivingDirectory
{
    Task<IReadOnlyList<ReceivingStaffDto>> ListStaffAsync(CancellationToken ct);
    Task<IReadOnlyList<ReceivingSupplierDto>> ListSuppliersAsync(CancellationToken ct);
    Task<IReadOnlyList<ReceivingBranchDto>> ListBranchesAsync(CancellationToken ct);
}

public sealed record ListReceivingStaffQuery
    : IQuery<IReadOnlyList<ReceivingStaffDto>>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.InventoryReceive };
}

public sealed class ListReceivingStaffHandler(IReceivingDirectory directory)
    : IRequestHandler<ListReceivingStaffQuery, IReadOnlyList<ReceivingStaffDto>>
{
    public Task<IReadOnlyList<ReceivingStaffDto>> Handle(
        ListReceivingStaffQuery request, CancellationToken ct) =>
        directory.ListStaffAsync(ct);
}

public sealed record ListReceivingSuppliersQuery
    : IQuery<IReadOnlyList<ReceivingSupplierDto>>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.InventoryReceive };
}

public sealed class ListReceivingSuppliersHandler(IReceivingDirectory directory)
    : IRequestHandler<ListReceivingSuppliersQuery, IReadOnlyList<ReceivingSupplierDto>>
{
    public Task<IReadOnlyList<ReceivingSupplierDto>> Handle(
        ListReceivingSuppliersQuery request, CancellationToken ct) =>
        directory.ListSuppliersAsync(ct);
}

public sealed record GetReceivingBranchesQuery
    : IQuery<ReceivingBranchesDto>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.InventoryReceive };
}

public sealed class GetReceivingBranchesHandler(
    IReceivingDirectory directory, ICurrentPrincipal principal)
    : IRequestHandler<GetReceivingBranchesQuery, ReceivingBranchesDto>
{
    public async Task<ReceivingBranchesDto> Handle(
        GetReceivingBranchesQuery request, CancellationToken ct)
    {
        var branches = await directory.ListBranchesAsync(ct);
        var defaultCode = branches.Any(row => row.Code == principal.BranchCode)
            ? principal.BranchCode
            : branches.FirstOrDefault()?.Code;
        return new ReceivingBranchesDto(defaultCode, branches);
    }
}
