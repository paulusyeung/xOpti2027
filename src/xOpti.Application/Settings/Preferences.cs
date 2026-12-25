using System.Text.Json;
using FluentValidation;
using xOpti.Application.Authorization;
using xOpti.Application.Common;
using xOpti.Application.Ports;
using xOpti.Application.Pipeline;

namespace xOpti.Application.Settings;

public sealed record PreferencesDto(
    string SerialNumber,
    string Platform,
    string ProductName,
    string UserName,
    string? UserAddress,
    string OwnerName,
    string? OwnerAddress,
    string? GstNumber,
    string? PstNumber,
    double TaxARate,
    double TaxBRate,
    int NextInvoiceNumber,
    int NextInvtControlNumber,
    string? UserPhone = null,
    string? UserFax = null,
    string? OwnerPhone = null,
    string? OwnerFax = null,
    int? UserCityCode = null,
    string? UserCityName = null,
    string? UserProvince = null,
    string? UserPostalCode = null,
    string? UserCountryCode = null,
    string? UserCountryName = null,
    int NumberOfUser = 0,
    string BranchNumber = "",
    DateTime? DateOfInstallation = null,
    string? UserContactPerson = null,
    int? OwnerCityCode = null,
    string? OwnerCityName = null,
    string? OwnerProvince = null,
    string? OwnerPostalCode = null,
    string? OwnerCountry = null,
    string? OwnerCountryName = null,
    string? OwnerContactPerson = null,
    string? CountryCode = null,
    DateTime? FiscalPeriod = null,
    DateTime? CurrentMonth = null,
    int NextInvtSku = 0,
    int NextSalesOrderNumber = 0);

public sealed record CounterDto(
    string Prefix, int NextNumber, string Description, string? Value, string? Remarks);

public sealed record PreferenceSettingsDto(
    PreferencesDto Preferences,
    IReadOnlyList<CounterDto> Counters,
    IReadOnlyList<string> RequiredFamilies,
    IReadOnlyList<string> MissingFamilies);

public static class RequiredTransactionFamilies
{
    public static readonly IReadOnlyList<string> All = new[]
    {
        "RC", "RS", "SR", "RJ", "SJ", "WC", "WR", "SA", "LA", "PR", "QT", "TN", "TU",
    };
}

public interface IPreferencesStore
{
    Task<PreferencesDto> GetAsync(CancellationToken ct);
    Task UpdateAsync(PreferencesDto preferences, CancellationToken ct);
    Task<IReadOnlyList<CounterDto>> GetCountersAsync(CancellationToken ct);
    Task<CounterDto?> UpdateCounterAsync(
        string prefix, int nextNumber, string description, string? value, string? remarks,
        CancellationToken ct);
}

public sealed record GetPreferencesQuery : IQuery<PreferenceSettingsDto>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.MasterDataMaintain };
}

public sealed class GetPreferencesHandler(IPreferencesStore store)
    : IRequestHandler<GetPreferencesQuery, PreferenceSettingsDto>
{
    public async Task<PreferenceSettingsDto> Handle(GetPreferencesQuery request, CancellationToken ct)
    {
        var preferences = await store.GetAsync(ct);
        var counters = await store.GetCountersAsync(ct);
        var present = counters.Select(counter => counter.Prefix).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var missing = RequiredTransactionFamilies.All
            .Where(family => !present.Contains(family))
            .ToList();

        return new PreferenceSettingsDto(preferences, counters, RequiredTransactionFamilies.All, missing);
    }
}

public sealed record UpdatePreferencesCommand(
    string ProductName,
    string UserName,
    string? UserAddress,
    string OwnerName,
    string? OwnerAddress,
    string? GstNumber,
    string? PstNumber,
    double TaxARate,
    double TaxBRate,
    string Reason,
    string? UserPhone = null,
    string? UserFax = null,
    string? OwnerPhone = null,
    string? OwnerFax = null,
    int? UserCityCode = null,
    string? UserProvince = null,
    string? UserPostalCode = null,
    string? UserCountryCode = null,
    string? UserContactPerson = null,
    int? OwnerCityCode = null,
    string? OwnerProvince = null,
    string? OwnerPostalCode = null,
    string? OwnerCountry = null,
    string? OwnerContactPerson = null)
    : ICommand<PreferencesDto>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.MasterDataMaintain };
}

public sealed class UpdatePreferencesCommandValidator : AbstractValidator<UpdatePreferencesCommand>
{
    public UpdatePreferencesCommandValidator()
    {
        RuleFor(x => x.ProductName).NotEmpty().MaximumLength(128);
        RuleFor(x => x.UserName).NotEmpty().MaximumLength(40);
        RuleFor(x => x.OwnerName).NotEmpty().MaximumLength(40);
        RuleFor(x => x.UserAddress).MaximumLength(128);
        RuleFor(x => x.OwnerAddress).MaximumLength(128);
        RuleFor(x => x.UserPhone).MaximumLength(15);
        RuleFor(x => x.UserFax).MaximumLength(15);
        RuleFor(x => x.OwnerPhone).MaximumLength(15);
        RuleFor(x => x.OwnerFax).MaximumLength(15);
        RuleFor(x => x.UserProvince).MaximumLength(2);
        RuleFor(x => x.UserPostalCode).MaximumLength(8);
        RuleFor(x => x.UserCountryCode).MaximumLength(20);
        RuleFor(x => x.UserContactPerson).MaximumLength(30);
        RuleFor(x => x.GstNumber).MaximumLength(10);
        RuleFor(x => x.PstNumber).MaximumLength(10);
        RuleFor(x => x.OwnerProvince).MaximumLength(2);
        RuleFor(x => x.OwnerPostalCode).MaximumLength(8);
        RuleFor(x => x.OwnerCountry).MaximumLength(20);
        RuleFor(x => x.OwnerContactPerson).MaximumLength(30);
        RuleFor(x => x.TaxARate).InclusiveBetween(0, 100);
        RuleFor(x => x.TaxBRate).InclusiveBetween(0, 100);
        RuleFor(x => x.Reason).NotEmpty().MinimumLength(3).MaximumLength(500);
    }
}

public sealed class UpdatePreferencesHandler(
    IUnitOfWork unitOfWork,
    IPreferencesStore store,
    IAuditRecorder audit)
    : IRequestHandler<UpdatePreferencesCommand, PreferencesDto>
{
    public Task<PreferencesDto> Handle(UpdatePreferencesCommand request, CancellationToken ct) =>
        unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            var before = await store.GetAsync(token);
            var after = before with
            {
                ProductName = request.ProductName,
                UserName = request.UserName,
                UserAddress = request.UserAddress,
                OwnerName = request.OwnerName,
                OwnerAddress = request.OwnerAddress,
                UserPhone = request.UserPhone,
                UserFax = request.UserFax,
                OwnerPhone = request.OwnerPhone,
                OwnerFax = request.OwnerFax,
                UserCityCode = request.UserCityCode,
                UserProvince = request.UserProvince,
                UserPostalCode = request.UserPostalCode,
                UserCountryCode = request.UserCountryCode,
                UserContactPerson = request.UserContactPerson,
                OwnerCityCode = request.OwnerCityCode,
                OwnerProvince = request.OwnerProvince,
                OwnerPostalCode = request.OwnerPostalCode,
                OwnerCountry = request.OwnerCountry,
                OwnerContactPerson = request.OwnerContactPerson,
                GstNumber = request.GstNumber,
                PstNumber = request.PstNumber,
                TaxARate = request.TaxARate,
                TaxBRate = request.TaxBRate,
            };

            await store.UpdateAsync(after, token);
            await audit.RecordAsync(new AuditRecord("preference.update", "Preference", after.SerialNumber,
                JsonSerializer.Serialize(new { reason = request.Reason, before, after })), token);
            return after;
        }, ct);
}

public sealed record UpdateTransactionNumberCommand(
    string Prefix,
    int NextNumber,
    string Description,
    string? Value,
    string? Remarks,
    string Reason) : ICommand<CounterDto>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.MasterDataMaintain };
}

public sealed class UpdateTransactionNumberCommandValidator
    : AbstractValidator<UpdateTransactionNumberCommand>
{
    public UpdateTransactionNumberCommandValidator()
    {
        RuleFor(x => x.Prefix).NotEmpty().MaximumLength(2);
        RuleFor(x => x.NextNumber).GreaterThan(0);
        RuleFor(x => x.Description).NotEmpty().MaximumLength(30);
        RuleFor(x => x.Value).MaximumLength(3);
        RuleFor(x => x.Remarks).MaximumLength(30);
        RuleFor(x => x.Reason).NotEmpty().MinimumLength(3).MaximumLength(500);
    }
}

public sealed class UpdateTransactionNumberHandler(
    IUnitOfWork unitOfWork,
    IPreferencesStore store,
    IAuditRecorder audit)
    : IRequestHandler<UpdateTransactionNumberCommand, CounterDto>
{
    public Task<CounterDto> Handle(UpdateTransactionNumberCommand request, CancellationToken ct) =>
        unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            var before = (await store.GetCountersAsync(token))
                .FirstOrDefault(counter => string.Equals(
                    counter.Prefix, request.Prefix, StringComparison.OrdinalIgnoreCase));
            if (before is null)
            {
                throw new ValidationFailedException(new[]
                {
                    new ValidationFieldError("prefix", "not_found",
                        "The transaction-number family does not exist."),
                });
            }

            if (request.NextNumber < before.NextNumber)
            {
                throw CannotMoveCounterBackwards();
            }

            var after = await store.UpdateCounterAsync(
                request.Prefix, request.NextNumber, request.Description, request.Value,
                request.Remarks, token);
            if (after is null)
            {
                // A transaction may have consumed another number after the
                // initial read. Requiring a fresh edit prevents duplicate IDs.
                throw CannotMoveCounterBackwards();
            }

            await audit.RecordAsync(new AuditRecord(
                "transaction-number.update",
                "PrefTxNumber",
                after.Prefix,
                JsonSerializer.Serialize(new { reason = request.Reason, before, after })), token);
            return after;
        }, ct);

    private static ValidationFailedException CannotMoveCounterBackwards() =>
        new(new[]
        {
            new ValidationFieldError("nextNumber", "must_not_decrease",
                "The next number cannot be lower than the current counter. Refresh and try again."),
        });
}
