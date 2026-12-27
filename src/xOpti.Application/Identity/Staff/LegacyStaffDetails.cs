using System.Text.Json;
using FluentValidation;
using xOpti.Application.Authorization;
using xOpti.Application.Common;
using xOpti.Application.Pipeline;
using xOpti.Application.Ports;

namespace xOpti.Application.Identity.Staff;

public sealed record StaffOption(
    string Code, string Name, string? Parent = null, string? PhoneCode = null);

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

public sealed record CreateLegacyStaffCommand(LegacyStaffUpdate Update, string? Reason)
    : ICommand<LegacyStaffDetailsDto>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.MasterDataMaintain };
}

public sealed record UpdateLegacyStaffCommand(LegacyStaffUpdate Update, string? Reason)
    : ICommand<LegacyStaffDetailsDto>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.MasterDataMaintain };
}

public sealed class LegacyStaffUpdateValidator : AbstractValidator<LegacyStaffUpdate>
{
    public LegacyStaffUpdateValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(4);
        RuleFor(x => x.FullName).MaximumLength(40);
        RuleFor(x => x.FirstName).MaximumLength(20);
        RuleFor(x => x.Initial).MaximumLength(2);
        RuleFor(x => x.LastName).MaximumLength(20);
        RuleFor(x => x.JobTitle).MaximumLength(4);
        RuleFor(x => x.JobNature).MaximumLength(1);
        RuleFor(x => x.SecurityLevel).InclusiveBetween(0, 99);
        RuleFor(x => x.Password).MaximumLength(10);
        RuleFor(x => x.SalaryPer).MaximumLength(1);
        RuleFor(x => x.SalaryPayPeriod).MaximumLength(1);
        RuleFor(x => x.CommissionRate).InclusiveBetween(0, 9999);
        RuleFor(x => x.CommissionBonus).InclusiveBetween(0, 9999);
        RuleFor(x => x.CommissionGeneral).InclusiveBetween(0, 9999);
        RuleFor(x => x.Sin).MaximumLength(9);
        RuleFor(x => x.Sex).MaximumLength(1);
        RuleFor(x => x.MaritalStatus).MaximumLength(1);
        RuleFor(x => x.HomeAddress).MaximumLength(128);
        RuleFor(x => x.HomeProvince).MaximumLength(2);
        RuleFor(x => x.HomePostalCode).MaximumLength(8);
        RuleFor(x => x.HomeCountry).MaximumLength(3);
        RuleFor(x => x.HomePhone).MaximumLength(10);
        RuleFor(x => x.HomeFax).MaximumLength(10);
        RuleFor(x => x.DateHired).Must(IsDate).WithMessage("DateHired must use yyyy-MM-dd.");
        RuleFor(x => x.DateLeaved).Must(IsDate).WithMessage("DateLeaved must use yyyy-MM-dd.");
        RuleFor(x => x.Birthday).Must(IsDate).WithMessage("Birthday must use yyyy-MM-dd.");
    }

    private static bool IsDate(string? value) =>
        string.IsNullOrWhiteSpace(value)
        || DateTime.TryParseExact(value, "yyyy-MM-dd",
            System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.None, out _);
}

public sealed class CreateLegacyStaffCommandValidator : AbstractValidator<CreateLegacyStaffCommand>
{
    public CreateLegacyStaffCommandValidator()
    {
        RuleFor(x => x.Update).SetValidator(new LegacyStaffUpdateValidator());
        RuleFor(x => x.Reason).MaximumLength(500);
    }
}

public sealed class UpdateLegacyStaffCommandValidator : AbstractValidator<UpdateLegacyStaffCommand>
{
    public UpdateLegacyStaffCommandValidator()
    {
        RuleFor(x => x.Update).SetValidator(new LegacyStaffUpdateValidator());
        RuleFor(x => x.Reason).MaximumLength(500);
    }
}

public sealed class CreateLegacyStaffHandler(
    IUnitOfWork unitOfWork,
    ILegacyStaffDirectory directory,
    IAuditRecorder audit)
    : IRequestHandler<CreateLegacyStaffCommand, LegacyStaffDetailsDto>
{
    public Task<LegacyStaffDetailsDto> Handle(
        CreateLegacyStaffCommand request, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            if (!await directory.CreateAsync(request.Update, ct))
                throw new ValidationFailedException(new[]
                {
                    new ValidationFieldError("Update.Code", "duplicate",
                        $"Staff code '{request.Update.Code}' already exists."),
                });

            await audit.RecordAsync(new AuditRecord(
                "staff.create-legacy",
                "Staff",
                request.Update.Code,
                JsonSerializer.Serialize(new { request.Reason })), ct);

            return await directory.GetDetailsAsync(request.Update.Code, ct)
                ?? throw new InvalidOperationException("Staff member was not found after creation.");
        }, cancellationToken);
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
