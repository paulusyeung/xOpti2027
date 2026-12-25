using System.Text.Json;
using FluentValidation;
using xOpti.Application.Authorization;
using xOpti.Application.Common;
using xOpti.Application.Pipeline;
using xOpti.Application.Ports;

namespace xOpti.Application.Identity;

public static class MenuAccessSubjectTypes
{
    public const string Staff = "staff";
    public const string JobTitle = "job-title";

    public static bool IsValid(string? value) =>
        value is not null
        && (value.Equals(Staff, StringComparison.OrdinalIgnoreCase)
            || value.Equals(JobTitle, StringComparison.OrdinalIgnoreCase));
}

public sealed record MenuAccessPolicyDto(
    string SubjectType,
    string SubjectKey,
    bool Configured,
    IReadOnlyDictionary<string, bool> Values,
    DateTimeOffset? UpdatedAt,
    string? UpdatedBy);

public sealed record EffectiveMenuAccessDto(
    IReadOnlyDictionary<string, bool>? Values,
    string Source,
    string? JobTitleCode);

public interface IMenuAccessStore
{
    Task<MenuAccessPolicyDto?> FindPolicyAsync(
        string subjectType, string subjectKey, CancellationToken cancellationToken);

    Task<bool> SubjectExistsAsync(
        string subjectType, string subjectKey, CancellationToken cancellationToken);

    Task<MenuAccessPolicyDto> SavePolicyAsync(
        string subjectType,
        string subjectKey,
        IReadOnlyDictionary<string, bool> values,
        string? updatedBy,
        CancellationToken cancellationToken);

    Task<bool> DeletePolicyAsync(
        string subjectType, string subjectKey, CancellationToken cancellationToken);

    Task<EffectiveMenuAccessDto> GetEffectiveAsync(
        string staffCode, CancellationToken cancellationToken);
}

public sealed record GetMenuAccessPolicyQuery(string SubjectType, string SubjectKey)
    : IQuery<MenuAccessPolicyDto>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.MasterDataMaintain };
}

public sealed class GetMenuAccessPolicyQueryValidator
    : AbstractValidator<GetMenuAccessPolicyQuery>
{
    public GetMenuAccessPolicyQueryValidator()
    {
        RuleFor(request => request.SubjectType)
            .Must(MenuAccessSubjectTypes.IsValid)
            .WithMessage("SubjectType must be 'staff' or 'job-title'.");
        RuleFor(request => request.SubjectKey).NotEmpty().MaximumLength(4);
    }
}

public sealed class GetMenuAccessPolicyHandler(IMenuAccessStore store)
    : IRequestHandler<GetMenuAccessPolicyQuery, MenuAccessPolicyDto>
{
    public async Task<MenuAccessPolicyDto> Handle(
        GetMenuAccessPolicyQuery request, CancellationToken cancellationToken)
    {
        return await store.FindPolicyAsync(
                   request.SubjectType, request.SubjectKey, cancellationToken)
               ?? new MenuAccessPolicyDto(
                   request.SubjectType, request.SubjectKey, false,
                   new Dictionary<string, bool>(), null, null);
    }
}

public sealed record SaveMenuAccessPolicyCommand(
    string SubjectType,
    string SubjectKey,
    IReadOnlyDictionary<string, bool> Values)
    : ICommand<MenuAccessPolicyDto>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.MasterDataMaintain };
}

public sealed class SaveMenuAccessPolicyCommandValidator
    : AbstractValidator<SaveMenuAccessPolicyCommand>
{
    public SaveMenuAccessPolicyCommandValidator()
    {
        RuleFor(command => command.SubjectType)
            .Must(MenuAccessSubjectTypes.IsValid)
            .WithMessage("SubjectType must be 'staff' or 'job-title'.");
        RuleFor(command => command.SubjectKey).NotEmpty().MaximumLength(4);
        RuleFor(command => command.Values)
            .NotNull()
            .Must(values => values is { Count: <= 500 })
            .WithMessage("No more than 500 menu items can be configured.")
            .Must(values => values is null
                || values.Keys.All(key =>
                    !string.IsNullOrWhiteSpace(key) && key.Length <= 256))
            .WithMessage("Menu item keys must be non-empty and no longer than 256 characters.");
    }
}

public sealed class SaveMenuAccessPolicyHandler(
    IMenuAccessStore store,
    IAuditRecorder audit,
    ICurrentPrincipal principal)
    : IRequestHandler<SaveMenuAccessPolicyCommand, MenuAccessPolicyDto>
{
    public async Task<MenuAccessPolicyDto> Handle(
        SaveMenuAccessPolicyCommand request, CancellationToken cancellationToken)
    {
        if (!await store.SubjectExistsAsync(
                request.SubjectType, request.SubjectKey, cancellationToken))
        {
            throw new DomainRuleException(
                $"The {request.SubjectType} '{request.SubjectKey}' was not found.");
        }

        var saved = await store.SavePolicyAsync(
            request.SubjectType, request.SubjectKey, request.Values,
            principal.UserId, cancellationToken);
        await audit.RecordAsync(new AuditRecord(
            "security.menu-access.save",
            "MenuAccessPolicy",
            $"{saved.SubjectType}:{saved.SubjectKey}",
            JsonSerializer.Serialize(new
            {
                saved.SubjectType,
                saved.SubjectKey,
                menuItemCount = saved.Values.Count,
            })), cancellationToken);

        return saved;
    }
}

public sealed record DeleteMenuAccessPolicyCommand(string SubjectType, string SubjectKey)
    : ICommand<bool>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.MasterDataMaintain };
}

public sealed class DeleteMenuAccessPolicyCommandValidator
    : AbstractValidator<DeleteMenuAccessPolicyCommand>
{
    public DeleteMenuAccessPolicyCommandValidator()
    {
        RuleFor(command => command.SubjectType)
            .Must(MenuAccessSubjectTypes.IsValid)
            .WithMessage("SubjectType must be 'staff' or 'job-title'.");
        RuleFor(command => command.SubjectKey).NotEmpty().MaximumLength(4);
    }
}

public sealed class DeleteMenuAccessPolicyHandler(
    IMenuAccessStore store,
    IAuditRecorder audit)
    : IRequestHandler<DeleteMenuAccessPolicyCommand, bool>
{
    public async Task<bool> Handle(
        DeleteMenuAccessPolicyCommand request, CancellationToken cancellationToken)
    {
        var deleted = await store.DeletePolicyAsync(
            request.SubjectType, request.SubjectKey, cancellationToken);
        if (deleted)
        {
            await audit.RecordAsync(new AuditRecord(
                "security.menu-access.delete",
                "MenuAccessPolicy",
                $"{request.SubjectType}:{request.SubjectKey}",
                JsonSerializer.Serialize(new { request.SubjectType, request.SubjectKey })), cancellationToken);
        }

        return deleted;
    }
}

public sealed record GetEffectiveMenuAccessQuery(string StaffCode)
    : IQuery<EffectiveMenuAccessDto>;

public sealed class GetEffectiveMenuAccessHandler(IMenuAccessStore store)
    : IRequestHandler<GetEffectiveMenuAccessQuery, EffectiveMenuAccessDto>
{
    public Task<EffectiveMenuAccessDto> Handle(
        GetEffectiveMenuAccessQuery request, CancellationToken cancellationToken) =>
        store.GetEffectiveAsync(request.StaffCode, cancellationToken);
}
