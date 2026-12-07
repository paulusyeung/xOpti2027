using System.Text.Json;
using FluentValidation;
using xOpti.Application.Authorization;
using xOpti.Application.Common;
using xOpti.Application.Pipeline;
using xOpti.Application.Ports;

namespace xOpti.Application.Identity.Staff;

public sealed record StaffOption(string Code, string Name);

public sealed record StaffFormOptionsDto(
    IReadOnlyList<StaffOption> JobTitles,
    IReadOnlyList<StaffOption> JobNatures,
    IReadOnlyList<StaffOption> Sexes,
    IReadOnlyList<StaffOption> MaritalStatuses,
    IReadOnlyList<StaffOption> PayPers,
    IReadOnlyList<StaffOption> PayPeriods,
    IReadOnlyList<StaffOption> Cities,
    IReadOnlyList<StaffOption> Provinces,
    IReadOnlyList<StaffOption> Countries);

public sealed record LegacyStaffDetailsDto(
    string Code,
    string? FullName,
    string? FirstName,
    string? Initial,
    string? LastName,
    string? JobTitle,
    string? JobTitleName,
    string? JobNature,
    string? JobNatureName,
    int SecurityLevel,
    string? Password,
    string? DateHired,
    string? DateLeaved,
    decimal SalaryBasic,
    string? SalaryPer,
    string? SalaryPerName,
    string? SalaryPayPeriod,
    string? SalaryPayPeriodName,
    int CommissionRate,
    int CommissionBonus,
    int CommissionGeneral,
    string? Sin,
    string? Sex,
    string? SexName,
    string? MaritalStatus,
    string? MaritalStatusName,
    string? Birthday,
    string? HomeAddress,
    int HomeCity,
    string? HomeCityName,
    string? HomeProvince,
    string? HomeProvinceName,
    string? HomePostalCode,
    string? HomeCountry,
    string? HomeCountryName,
    string? HomeCountryPhoneCode,
    string? HomeCityPhoneCode,
    string? HomePhone,
    string? HomeFax);

public sealed record LegacyStaffUpdate(
    string Code,
    string? FullName,
    string? FirstName,
    string? Initial,
    string? LastName,
    string? JobTitle,
    string? JobNature,
    int SecurityLevel,
    string? Password,
    string? DateHired,
    string? DateLeaved,
    decimal SalaryBasic,
    string? SalaryPer,
    string? SalaryPayPeriod,
    int CommissionRate,
    int CommissionBonus,
    int CommissionGeneral,
    string? Sin,
    string? Sex,
    string? MaritalStatus,
    string? Birthday,
    string? HomeAddress,
    int HomeCity,
    string? HomeProvince,
    string? HomePostalCode,
    string? HomeCountry,
    string? HomePhone,
    string? HomeFax);

public sealed record GetLegacyStaffQuery(string Code)
    : IQuery<LegacyStaffDetailsDto?>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.MasterDataMaintain };
}

public sealed class GetLegacyStaffQueryValidator : AbstractValidator<GetLegacyStaffQuery>
{
    public GetLegacyStaffQueryValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(4);
    }
}

public sealed class GetLegacyStaffHandler(ILegacyStaffDirectory directory)
    : IRequestHandler<GetLegacyStaffQuery, LegacyStaffDetailsDto?>
{
    public Task<LegacyStaffDetailsDto?> Handle(
        GetLegacyStaffQuery request, CancellationToken cancellationToken) =>
        directory.GetDetailsAsync(request.Code, cancellationToken);
}

public sealed record GetStaffFormOptionsQuery
    : IQuery<StaffFormOptionsDto>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.MasterDataMaintain };
}

public sealed class GetStaffFormOptionsHandler(ILegacyStaffDirectory directory)
    : IRequestHandler<GetStaffFormOptionsQuery, StaffFormOptionsDto>
{
    public Task<StaffFormOptionsDto> Handle(
        GetStaffFormOptionsQuery request, CancellationToken cancellationToken) =>
        directory.GetOptionsAsync(cancellationToken);
}

public sealed record UpdateLegacyStaffCommand(LegacyStaffUpdate Update, string? Reason)
    : ICommand<LegacyStaffDetailsDto>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.MasterDataMaintain };
}

public sealed class UpdateLegacyStaffCommandValidator : AbstractValidator<UpdateLegacyStaffCommand>
{
    public UpdateLegacyStaffCommandValidator()
    {
        RuleFor(x => x.Update.Code).NotEmpty().MaximumLength(4);
        RuleFor(x => x.Update.FullName).MaximumLength(40);
        RuleFor(x => x.Update.FirstName).MaximumLength(20);
        RuleFor(x => x.Update.Initial).MaximumLength(2);
        RuleFor(x => x.Update.LastName).MaximumLength(20);
        RuleFor(x => x.Update.JobTitle).MaximumLength(4);
        RuleFor(x => x.Update.JobNature).MaximumLength(1);
        RuleFor(x => x.Update.SecurityLevel).InclusiveBetween(0, 99);
        RuleFor(x => x.Update.Password).MaximumLength(10);
        RuleFor(x => x.Update.SalaryPer).MaximumLength(1);
        RuleFor(x => x.Update.SalaryPayPeriod).MaximumLength(1);
        RuleFor(x => x.Update.CommissionRate).InclusiveBetween(0, 9999);
        RuleFor(x => x.Update.CommissionBonus).InclusiveBetween(0, 9999);
        RuleFor(x => x.Update.CommissionGeneral).InclusiveBetween(0, 9999);
        RuleFor(x => x.Update.Sin).MaximumLength(9);
        RuleFor(x => x.Update.Sex).MaximumLength(1);
        RuleFor(x => x.Update.MaritalStatus).MaximumLength(1);
        RuleFor(x => x.Update.HomeAddress).MaximumLength(128);
        RuleFor(x => x.Update.HomeProvince).MaximumLength(2);
        RuleFor(x => x.Update.HomePostalCode).MaximumLength(8);
        RuleFor(x => x.Update.HomeCountry).MaximumLength(3);
        RuleFor(x => x.Update.HomePhone).MaximumLength(10);
        RuleFor(x => x.Update.HomeFax).MaximumLength(10);
        RuleFor(x => x.Update.DateHired).Must(IsDate).WithMessage("DateHired must use yyyy-MM-dd.");
        RuleFor(x => x.Update.DateLeaved).Must(IsDate).WithMessage("DateLeaved must use yyyy-MM-dd.");
        RuleFor(x => x.Update.Birthday).Must(IsDate).WithMessage("Birthday must use yyyy-MM-dd.");
        RuleFor(x => x.Reason).MaximumLength(500);
    }

    private static bool IsDate(string? value) =>
        string.IsNullOrWhiteSpace(value)
        || DateTime.TryParseExact(value, "yyyy-MM-dd",
            System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.None, out _);
}

public sealed class UpdateLegacyStaffHandler(
    IUnitOfWork unitOfWork,
    ILegacyStaffDirectory directory,
    IAuditRecorder audit)
    : IRequestHandler<UpdateLegacyStaffCommand, LegacyStaffDetailsDto>
{
    public Task<LegacyStaffDetailsDto> Handle(
        UpdateLegacyStaffCommand request, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var before = await directory.GetDetailsAsync(request.Update.Code, ct)
                ?? throw new DomainRuleException(
                    $"Staff member '{request.Update.Code}' was not found.");

            var after = await directory.UpdateAsync(request.Update, ct)
                ?? throw new DomainRuleException(
                    $"Staff member '{request.Update.Code}' was not found.");

            await audit.RecordAsync(new AuditRecord(
                "staff.update-legacy",
                "Staff",
                request.Update.Code,
                JsonSerializer.Serialize(new
                {
                    request.Reason,
                    Before = before,
                    After = after,
                })), ct);

            return after;
        }, cancellationToken);
}
