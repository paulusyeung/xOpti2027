using System.Text.Json;
using FluentValidation;
using xOpti.Application.Authorization;
using xOpti.Application.Common;
using xOpti.Application.Pipeline;
using xOpti.Application.Ports;

namespace xOpti.Application.Reference;

public sealed record SupplierDto(
    string SupplierCode, string? Name, int? CityCode, string? Province, string? Country,
    string? Phone, string? ContactPerson, decimal? CreditLimit, string? PaymentTerms,
    string? Address = null, string? PostCode = null,
    string? PhoneGenFax = null, string? PhoneAcDeptExt = null, string? PhoneAcDeptFax = null,
    string? PhoneSaleExt = null, string? PhoneSaleFax = null,
    string? PhoneServiceExt = null, string? PhoneServiceFax = null,
    string? AccountNo = null, DateTimeOffset? DateStarted = null, string? Remarks = null,
    string? GstNumber = null, string? PstNumber = null,
    string? TollFreePhone1 = null, string? TollFreePhone2 = null,
    string? TollFreeFax1 = null, string? TollFreeFax2 = null,
    string? CityName = null, string? ProvinceName = null, string? CountryName = null,
    string? CountryPhoneCode = null, string? CityPhoneCode = null)
{
    public string MainPhoneFax => Join(Phone, PhoneGenFax);

    public string TollFreeNumbers => Join(TollFreePhone1, TollFreePhone2, TollFreeFax1, TollFreeFax2);

    public string ToolFreePhone => Join(TollFreePhone1, TollFreePhone2);

    private static string Join(params string?[] values) =>
        string.Join(" / ", values.Where(value => !string.IsNullOrWhiteSpace(value)));
}

public sealed record DoctorDto(
    int Id, string? Name, string? Address, int? CityCode, string? Province, string? Country,
    string? Phone, string? PostalCode, string? Fax = null, string? Emergency = null,
    bool Retired = false);

public sealed record SupplierContactDto(
    string SupplierCode, string FirstName, string Initial, string LastName,
    string? FullName, string? JobTitle, string? Phone, string? Mobile);

public sealed record SupplierCodingOptionDto(
    string Key, string Name, string? Parent = null, string? PhoneCode = null);

public sealed record SupplierCodingOptionsDto(
    IReadOnlyList<SupplierCodingOptionDto> Cities,
    IReadOnlyList<SupplierCodingOptionDto> Provinces,
    IReadOnlyList<SupplierCodingOptionDto> Countries);

public sealed record GetSupplierCodingOptionsQuery
    : IQuery<SupplierCodingOptionsDto>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.MasterDataMaintain };
}

public sealed class GetSupplierCodingOptionsHandler(IReferenceDirectory directory)
    : IRequestHandler<GetSupplierCodingOptionsQuery, SupplierCodingOptionsDto>
{
    public async Task<SupplierCodingOptionsDto> Handle(
        GetSupplierCodingOptionsQuery request, CancellationToken ct)
    {
        var cities = await ReadAllAsync(ReferenceKind.City, ct);
        var provinces = await ReadAllAsync(ReferenceKind.Province, ct);
        var countries = await ReadAllAsync(ReferenceKind.Country, ct);
        return new SupplierCodingOptionsDto(
            cities.Select(Map).ToList(),
            provinces.Select(Map).ToList(),
            countries.Select(Map).ToList());
    }

    private async Task<IReadOnlyList<ReferenceItemDto>> ReadAllAsync(
        ReferenceKind kind, CancellationToken ct)
    {
        var (rows, _) = await directory.PageAsync(
            kind, null, null, int.MaxValue, null, true, 1, null, null, ct);
        return rows;
    }

    private static SupplierCodingOptionDto Map(ReferenceItemDto item) =>
        new(item.Key, item.Name, item.Parent, item.PhoneCode);
}

public interface IPartyDirectory
{
    Task<(IReadOnlyList<SupplierDto> Items, bool HasMore, int TotalCount)> PageSuppliersAsync(
        string? search, string? afterKey, int limit, int? page, string? sortBy,
        string? sortDirection, CancellationToken ct);
    Task<SupplierDto?> GetSupplierAsync(string code, CancellationToken ct);
    Task<IReadOnlyList<DoctorDto>> PageDoctorsAsync(
        string? search, string? afterKey, int limit, bool includeRetired, CancellationToken ct);
    Task<DoctorDto?> GetDoctorAsync(int id, CancellationToken ct);
    Task<IReadOnlyList<SupplierContactDto>> ContactsAsync(string supplierCode, CancellationToken ct);
    Task<bool> SupplierExistsAsync(string code, CancellationToken ct);
    Task<bool> ContactExistsAsync(string code, string first, string initial, string last, CancellationToken ct);
    Task CreateSupplierAsync(SupplierDto supplier, CancellationToken ct);
    Task UpdateSupplierAsync(SupplierDto supplier, CancellationToken ct);
    Task CreateDoctorAsync(DoctorDto doctor, CancellationToken ct);
    Task UpdateDoctorAsync(DoctorDto doctor, CancellationToken ct);
    Task CreateContactAsync(SupplierContactDto contact, CancellationToken ct);
    Task<int> NextDoctorIdAsync(CancellationToken ct);
    Task<bool> BranchExistsAsync(string code, CancellationToken ct);
    Task<int> BranchCountAsync(CancellationToken ct);
    Task<int> StaffScopedToBranchAsync(string code, CancellationToken ct);
    Task<int> BranchInventoryRowsAsync(string code, CancellationToken ct);
    Task RetireBranchAsync(string code, string reason, string? actor, CancellationToken ct);
    Task RetireSupplierAsync(string code, string reason, string? actor, CancellationToken ct);
}

public sealed record ListSuppliersQuery(
    string? Search, string? Cursor, int PageSize,
    int? Page = null, string? SortBy = null, string? SortDirection = null)
    : IQuery<PagedResult<SupplierDto>>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.MasterDataMaintain };
    public string? AfterKey => Cursor is null ? null : KeysetCursor.Decode(Cursor);
}

public sealed record ListDoctorsQuery(
    string? Search, string? Cursor, int PageSize, bool IncludeRetired = false)
    : IQuery<PagedResult<DoctorDto>>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.MasterDataMaintain };
    public string? AfterKey => Cursor is null ? null : KeysetCursor.Decode(Cursor);
}

public sealed record ListSupplierContactsQuery(string SupplierCode)
    : IQuery<IReadOnlyList<SupplierContactDto>>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.MasterDataMaintain };
}

public sealed class ListSuppliersHandler(IPartyDirectory directory)
    : IRequestHandler<ListSuppliersQuery, PagedResult<SupplierDto>>
{
    public async Task<PagedResult<SupplierDto>> Handle(ListSuppliersQuery request, CancellationToken ct)
    {
        var (rows, hasMore, total) = await directory.PageSuppliersAsync(
            request.Search, request.AfterKey, request.PageSize, request.Page,
            request.SortBy, request.SortDirection, ct);
        var page = hasMore ? rows.Take(request.PageSize).ToList() : rows.ToList();
        return new PagedResult<SupplierDto>(page,
            hasMore ? KeysetCursor.Encode(page[^1].SupplierCode) : null, total);
    }
}

public sealed class ListDoctorsHandler(IPartyDirectory directory)
    : IRequestHandler<ListDoctorsQuery, PagedResult<DoctorDto>>
{
    public async Task<PagedResult<DoctorDto>> Handle(ListDoctorsQuery request, CancellationToken ct)
    {
        var rows = await directory.PageDoctorsAsync(
            request.Search, request.AfterKey, request.PageSize + 1, request.IncludeRetired, ct);
        var hasMore = rows.Count > request.PageSize;
        var page = hasMore ? rows.Take(request.PageSize).ToList() : rows.ToList();
        return new PagedResult<DoctorDto>(page,
            hasMore ? KeysetCursor.Encode(page[^1].Id.ToString()) : null);
    }
}

public sealed class ListSupplierContactsHandler(IPartyDirectory directory)
    : IRequestHandler<ListSupplierContactsQuery, IReadOnlyList<SupplierContactDto>>
{
    public Task<IReadOnlyList<SupplierContactDto>> Handle(ListSupplierContactsQuery request, CancellationToken ct) =>
        directory.ContactsAsync(request.SupplierCode, ct);
}

public sealed record CreateSupplierCommand(
    string SupplierCode, string Name, int? CityCode, string? Province, string? Country,
    string? Phone, string? ContactPerson, decimal? CreditLimit, string? PaymentTerms, string Reason,
    string? Address = null, string? PostCode = null,
    string? PhoneGenFax = null, string? PhoneAcDeptExt = null, string? PhoneAcDeptFax = null,
    string? PhoneSaleExt = null, string? PhoneSaleFax = null,
    string? PhoneServiceExt = null, string? PhoneServiceFax = null,
    string? AccountNo = null, DateTimeOffset? DateStarted = null, string? Remarks = null,
    string? GstNumber = null, string? PstNumber = null,
    string? TollFreePhone1 = null, string? TollFreePhone2 = null,
    string? TollFreeFax1 = null, string? TollFreeFax2 = null)
    : ICommand<SupplierDto>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.MasterDataMaintain };
}

public sealed record GetSupplierQuery(string SupplierCode)
    : IQuery<SupplierDto>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.MasterDataMaintain };
}

public sealed record UpdateSupplierCommand(SupplierDto Input, string Reason)
    : ICommand<SupplierDto>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.MasterDataMaintain };
}

public sealed record RetireSupplierCommand(string SupplierCode, string Reason)
    : ICommand<bool>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.MasterDataMaintain };
}

public sealed record CreateDoctorCommand(
    string Name, string? Address, int? CityCode, string? Province, string? Country,
    string? Phone, string? PostalCode, string Reason,
    string? Fax = null, string? Emergency = null)
    : ICommand<DoctorDto>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.MasterDataMaintain };
}

public sealed record GetDoctorQuery(int Id)
    : IQuery<DoctorDto?>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.MasterDataMaintain };
}

public sealed record UpdateDoctorCommand(DoctorDto Input, string? Reason)
    : ICommand<DoctorDto>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.MasterDataMaintain };
}

public sealed record CreateSupplierContactCommand(
    string SupplierCode, string FirstName, string? Initial, string LastName,
    string? JobTitle, string? Phone, string Reason)
    : ICommand<SupplierContactDto>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.MasterDataMaintain };
}

public sealed record DeactivateBranchCommand(string BranchCode, string Reason, string? TargetBranchCode)
    : ICommand<bool>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.MasterDataMaintain };
}

public sealed class CreateSupplierCommandValidator : AbstractValidator<CreateSupplierCommand>
{
    public CreateSupplierCommandValidator()
    {
        RuleFor(x => x.SupplierCode).NotEmpty().MaximumLength(4);
        RuleFor(x => x.Name).NotEmpty().MaximumLength(50);
        RuleFor(x => x.PaymentTerms).MaximumLength(10);
        RuleFor(x => x.Reason).NotEmpty().MinimumLength(3).MaximumLength(500);
    }
}

public sealed class UpdateSupplierCommandValidator : AbstractValidator<UpdateSupplierCommand>
{
    public UpdateSupplierCommandValidator()
    {
        RuleFor(x => x.Input).NotNull();
        RuleFor(x => x.Input.SupplierCode).NotEmpty().MaximumLength(4);
        RuleFor(x => x.Input.Name).NotEmpty().MaximumLength(50);
        RuleFor(x => x.Input.PaymentTerms).MaximumLength(10);
        RuleFor(x => x.Reason).NotEmpty().MinimumLength(3).MaximumLength(500);
    }
}

public sealed class RetireSupplierCommandValidator : AbstractValidator<RetireSupplierCommand>
{
    public RetireSupplierCommandValidator()
    {
        RuleFor(x => x.SupplierCode).NotEmpty();
        RuleFor(x => x.Reason).NotEmpty().MinimumLength(3).MaximumLength(500);
    }
}

public sealed class CreateDoctorCommandValidator : AbstractValidator<CreateDoctorCommand>
{
    public CreateDoctorCommandValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(40);
        RuleFor(x => x.Address).MaximumLength(128);
        RuleFor(x => x.Phone).MaximumLength(10);
        RuleFor(x => x.PostalCode).MaximumLength(7);
        RuleFor(x => x.Fax).MaximumLength(10);
        RuleFor(x => x.Emergency).MaximumLength(15);
        RuleFor(x => x.Reason).NotEmpty().MinimumLength(3).MaximumLength(500);
    }
}

public sealed class CreateSupplierContactCommandValidator : AbstractValidator<CreateSupplierContactCommand>
{
    public CreateSupplierContactCommandValidator()
    {
        RuleFor(x => x.SupplierCode).NotEmpty();
        RuleFor(x => x.FirstName).NotEmpty().MaximumLength(20);
        RuleFor(x => x.Initial).MaximumLength(2);
        RuleFor(x => x.LastName).NotEmpty().MaximumLength(20);
        RuleFor(x => x.Reason).NotEmpty().MinimumLength(3).MaximumLength(500);
    }
}

public sealed class DeactivateBranchCommandValidator : AbstractValidator<DeactivateBranchCommand>
{
    public DeactivateBranchCommandValidator()
    {
        RuleFor(x => x.BranchCode).NotEmpty();
        RuleFor(x => x.Reason).NotEmpty().MinimumLength(3).MaximumLength(500);
    }
}

public sealed class CreateSupplierHandler(
    IUnitOfWork unitOfWork, IPartyDirectory directory, IAuditRecorder audit)
    : IRequestHandler<CreateSupplierCommand, SupplierDto>
{
    public Task<SupplierDto> Handle(CreateSupplierCommand request, CancellationToken ct) =>
        unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            if (await directory.SupplierExistsAsync(request.SupplierCode, token))
            {
                throw new ValidationFailedException(new[]
                {
                    new ValidationFieldError("SupplierCode", "duplicate",
                        $"Supplier code '{request.SupplierCode}' already exists."),
                });
            }

            var supplier = new SupplierDto(request.SupplierCode, request.Name, request.CityCode,
                request.Province, request.Country, request.Phone, request.ContactPerson,
                request.CreditLimit, request.PaymentTerms,
                request.Address, request.PostCode,
                request.PhoneGenFax, request.PhoneAcDeptExt, request.PhoneAcDeptFax,
                request.PhoneSaleExt, request.PhoneSaleFax,
                request.PhoneServiceExt, request.PhoneServiceFax,
                request.AccountNo, request.DateStarted, request.Remarks,
                request.GstNumber, request.PstNumber,
                request.TollFreePhone1, request.TollFreePhone2,
                request.TollFreeFax1, request.TollFreeFax2);
            await directory.CreateSupplierAsync(supplier, token);
            await audit.RecordAsync(new AuditRecord("supplier.create", "Supplier", supplier.SupplierCode,
                JsonSerializer.Serialize(new
                {
                    reason = request.Reason,
                    after = new
                    {
                        supplier.SupplierCode, supplier.Name, supplier.Province,
                        supplier.Country, supplier.CreditLimit, supplier.PaymentTerms,
                    },
                })), token);
            return supplier;
        }, ct);
}

public sealed class GetSupplierHandler(IPartyDirectory directory)
    : IRequestHandler<GetSupplierQuery, SupplierDto>
{
    public async Task<SupplierDto> Handle(GetSupplierQuery request, CancellationToken ct) =>
        await directory.GetSupplierAsync(request.SupplierCode, ct)
            ?? throw new ValidationFailedException(new[]
            {
                new ValidationFieldError("SupplierCode", "not-found", "Supplier was not found."),
            });
}

public sealed class UpdateSupplierHandler(
    IUnitOfWork unitOfWork, IPartyDirectory directory, IAuditRecorder audit)
    : IRequestHandler<UpdateSupplierCommand, SupplierDto>
{
    public Task<SupplierDto> Handle(UpdateSupplierCommand request, CancellationToken ct) =>
        unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            if (!await directory.SupplierExistsAsync(request.Input.SupplierCode, token))
            {
                throw new ValidationFailedException(new[]
                {
                    new ValidationFieldError("SupplierCode", "not-found", "Supplier was not found."),
                });
            }
            await directory.UpdateSupplierAsync(request.Input, token);
            await audit.RecordAsync(new AuditRecord("supplier.update", "Supplier",
                request.Input.SupplierCode,
                JsonSerializer.Serialize(new
                {
                    reason = request.Reason,
                    after = new
                    {
                        request.Input.SupplierCode, request.Input.Name, request.Input.Province,
                        request.Input.Country, request.Input.CreditLimit, request.Input.PaymentTerms,
                    },
                })), token);
            return request.Input;
        }, ct);
}

public sealed class RetireSupplierHandler(
    IUnitOfWork unitOfWork, IPartyDirectory directory, IAuditRecorder audit, ICurrentPrincipal principal)
    : IRequestHandler<RetireSupplierCommand, bool>
{
    public Task<bool> Handle(RetireSupplierCommand request, CancellationToken ct) =>
        unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            var supplier = await directory.GetSupplierAsync(request.SupplierCode, token)
                ?? throw new ValidationFailedException(new[]
                {
                    new ValidationFieldError("SupplierCode", "not-found", "Supplier was not found."),
                });
            await directory.RetireSupplierAsync(supplier.SupplierCode, request.Reason, principal.UserId, token);
            await audit.RecordAsync(new AuditRecord("supplier.retire", "Supplier",
                supplier.SupplierCode, JsonSerializer.Serialize(new { reason = request.Reason })), token);
            return true;
        }, ct);
}

public sealed class GetDoctorQueryValidator : AbstractValidator<GetDoctorQuery>
{
    public GetDoctorQueryValidator() => RuleFor(x => x.Id).GreaterThan(0);
}

public sealed class UpdateDoctorCommandValidator : AbstractValidator<UpdateDoctorCommand>
{
    public UpdateDoctorCommandValidator()
    {
        RuleFor(x => x.Input.Id).GreaterThan(0);
        RuleFor(x => x.Input.Name).NotEmpty().MaximumLength(40);
        RuleFor(x => x.Input.Address).MaximumLength(128);
        RuleFor(x => x.Input.Phone).MaximumLength(10);
        RuleFor(x => x.Input.PostalCode).MaximumLength(7);
        RuleFor(x => x.Input.Fax).MaximumLength(10);
        RuleFor(x => x.Input.Emergency).MaximumLength(15);
        RuleFor(x => x.Reason).MaximumLength(500);
    }
}

public sealed class GetDoctorHandler(IPartyDirectory directory)
    : IRequestHandler<GetDoctorQuery, DoctorDto?>
{
    public Task<DoctorDto?> Handle(GetDoctorQuery request, CancellationToken ct) =>
        directory.GetDoctorAsync(request.Id, ct);
}

public sealed class CreateDoctorHandler(
    IUnitOfWork unitOfWork, IPartyDirectory directory, IAuditRecorder audit)
    : IRequestHandler<CreateDoctorCommand, DoctorDto>
{
    public Task<DoctorDto> Handle(CreateDoctorCommand request, CancellationToken ct) =>
        unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            var doctor = new DoctorDto(await directory.NextDoctorIdAsync(token), request.Name,
                request.Address, request.CityCode, request.Province, request.Country, request.Phone,
                request.PostalCode, request.Fax, request.Emergency);
            await directory.CreateDoctorAsync(doctor, token);
            await audit.RecordAsync(new AuditRecord("doctor.create", "Doctor", doctor.Id.ToString(),
                JsonSerializer.Serialize(new
                {
                    reason = request.Reason,
                    after = new { doctor.Id, doctor.Name, doctor.Province, doctor.Country },
                })), token);
            return doctor;
        }, ct);
}

public sealed class UpdateDoctorHandler(
    IUnitOfWork unitOfWork, IPartyDirectory directory, IAuditRecorder audit)
    : IRequestHandler<UpdateDoctorCommand, DoctorDto>
{
    public Task<DoctorDto> Handle(UpdateDoctorCommand request, CancellationToken ct) =>
        unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            var before = await directory.GetDoctorAsync(request.Input.Id, token)
                ?? throw new ValidationFailedException(new[]
                {
                    new ValidationFieldError("Id", "not-found", "Doctor was not found."),
                });
            await directory.UpdateDoctorAsync(request.Input, token);
            await audit.RecordAsync(new AuditRecord("doctor.update", "Doctor",
                request.Input.Id.ToString(), JsonSerializer.Serialize(new
                {
                    reason = request.Reason, before, after = request.Input,
                })), token);
            return request.Input;
        }, ct);
}

public sealed class CreateSupplierContactHandler(
    IUnitOfWork unitOfWork, IPartyDirectory directory, IAuditRecorder audit)
    : IRequestHandler<CreateSupplierContactCommand, SupplierContactDto>
{
    public Task<SupplierContactDto> Handle(CreateSupplierContactCommand request, CancellationToken ct) =>
        unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            if (!await directory.SupplierExistsAsync(request.SupplierCode, token))
            {
                throw new ValidationFailedException(new[]
                {
                    new ValidationFieldError("SupplierCode", "not-found",
                        $"Supplier '{request.SupplierCode}' was not found."),
                });
            }

            var initial = request.Initial ?? string.Empty;
            if (await directory.ContactExistsAsync(request.SupplierCode, request.FirstName, initial, request.LastName, token))
            {
                throw new ValidationFailedException(new[]
                {
                    new ValidationFieldError("LastName", "duplicate",
                        "A contact with this name already exists for the supplier."),
                });
            }

            var contact = new SupplierContactDto(request.SupplierCode, request.FirstName, initial,
                request.LastName, $"{request.FirstName} {request.LastName}".Trim(), request.JobTitle,
                request.Phone, null);
            await directory.CreateContactAsync(contact, token);
            await audit.RecordAsync(new AuditRecord("supplier.contact.create", "Supplier", request.SupplierCode,
                JsonSerializer.Serialize(new
                {
                    reason = request.Reason,
                    after = new { contact.FirstName, contact.Initial, contact.LastName, contact.JobTitle },
                })), token);
            return contact;
        }, ct);
}

public sealed class DeactivateBranchHandler(
    IUnitOfWork unitOfWork, IPartyDirectory directory, IAuditRecorder audit, ICurrentPrincipal principal)
    : IRequestHandler<DeactivateBranchCommand, bool>
{
    public Task<bool> Handle(DeactivateBranchCommand request, CancellationToken ct) =>
        unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            if (!await directory.BranchExistsAsync(request.BranchCode, token))
            {
                throw new ValidationFailedException(new[]
                {
                    new ValidationFieldError("BranchCode", "not-found",
                        $"Branch '{request.BranchCode}' was not found."),
                });
            }

            if (await directory.BranchCountAsync(token) <= 1)
            {
                throw new ValidationFailedException(new[]
                {
                    new ValidationFieldError("BranchCode", "last-branch",
                        "The last active branch cannot be deactivated."),
                });
            }

            var staff = await directory.StaffScopedToBranchAsync(request.BranchCode, token);
            var inventory = await directory.BranchInventoryRowsAsync(request.BranchCode, token);
            if (staff + inventory > 0)
            {
                if (string.IsNullOrWhiteSpace(request.TargetBranchCode))
                {
                    throw new ValidationFailedException(new[]
                    {
                        new ValidationFieldError("TargetBranchCode", "required",
                            $"Branch '{request.BranchCode}' still owns {staff} staff and {inventory} inventory rows; supply a target branch or record a closure decision."),
                    });
                }

                if (request.TargetBranchCode == request.BranchCode
                    || !await directory.BranchExistsAsync(request.TargetBranchCode, token))
                {
                    throw new ValidationFailedException(new[]
                    {
                        new ValidationFieldError("TargetBranchCode", "invalid",
                            "The target branch must exist and differ from the deactivated branch."),
                    });
                }
            }

            await directory.RetireBranchAsync(request.BranchCode, request.Reason, principal.UserId, token);
            await audit.RecordAsync(new AuditRecord("branch.deactivate", "Branch", request.BranchCode,
                JsonSerializer.Serialize(new
                {
                    reason = request.Reason, staff, inventory, target = request.TargetBranchCode,
                })), token);
            return true;
        }, ct);
}
