using Microsoft.EntityFrameworkCore;
using xOpti.Application.Purchasing.ReceiveStock;
using xOpti.Infrastructure.Persistence;

namespace xOpti.Infrastructure.Repositories;

public sealed class EfReceivingDirectory(XOptiDbContext context) : IReceivingDirectory
{
    public async Task<IReadOnlyList<ReceivingStaffDto>> ListStaffAsync(CancellationToken ct) =>
        await context.LegacyStaff.AsNoTracking()
            .Where(row => row.StaffFullName != null && row.StaffFullName != "")
            .OrderBy(row => row.StaffFullName)
            .Select(row => new ReceivingStaffDto(row.StaffCode, row.StaffFullName!))
            .ToListAsync(ct);

    public async Task<IReadOnlyList<ReceivingSupplierDto>> ListSuppliersAsync(CancellationToken ct) =>
        await context.Suppliers.AsNoTracking()
            .OrderBy(row => row.SupplierName)
            .Select(row => new ReceivingSupplierDto(
                row.SupplierCode, row.SupplierName ?? row.SupplierCode))
            .ToListAsync(ct);

    public async Task<IReadOnlyList<ReceivingBranchDto>> ListBranchesAsync(CancellationToken ct)
    {
        var retired = context.EntityRetirements
            .Where(row => row.EntityType == "Branch").Select(row => row.EntityKey);
        return await context.Branches.AsNoTracking()
            .Where(row => !retired.Contains(row.BranchCode))
            .OrderBy(row => row.BranchCode)
            .Select(row => new ReceivingBranchDto(row.BranchCode, row.BranchName))
            .ToListAsync(ct);
    }
}
