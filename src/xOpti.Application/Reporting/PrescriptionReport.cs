using FluentValidation;
using xOpti.Application.Authorization;
using xOpti.Application.Common;
using xOpti.Application.Pipeline;
using xOpti.Application.Sales.Documents;
using xOpti.Application.Settings;

namespace xOpti.Application.Reporting;

/// <summary>One Rx row (R or L) across the spectacle and contact tables.</summary>
public sealed record RxEyeRow(
    string? Sphere, string? Cylinder, string? Axis, string? PdDist, string? PdNear,
    string? Prism, string? Add, string? Pupil,
    string? KReadingV, string? KReadingH, string? Palp, string? Aperture,
    string? CornDia, string? Style, string? SegHt, string? Oc, string? Base, string? Vd);

public sealed record RxPrescriptionTable(
    RxEyeRow Right, RxEyeRow Left, string? IssuedBy, DateTimeOffset? IssuedOn)
{
    public static readonly RxEyeRow BlankEye = new(
        null, null, null, null, null, null, null, null, null, null, null, null, null,
        null, null, null, null, null);

    public static RxPrescriptionTable Empty { get; } = new(BlankEye, BlankEye, null, null);
}

public sealed record RxPrescriptionPage(
    string ReferenceText, RxPrescriptionTable Lens, RxPrescriptionTable Contact);

public sealed record PrescriptionReportDto(
    int CustomerId,
    string LastName,
    string FirstName,
    string? HomePhone,
    IReadOnlyList<RxPrescriptionPage> Pages,
    RxPrescriptionTable LatestLens,
    RxPrescriptionTable LatestContact);

public sealed record PrescriptionCustomerDto(
    int Id, string? FullName, string? LastName, string? FirstName,
    string? HomePhone, string? BizPhone);

public interface ICustomerLookupStore
{
    Task<IReadOnlyList<PrescriptionCustomerDto>> SearchAsync(
        string? phone, string? fullName, CancellationToken cancellationToken);
}

public interface IPrescriptionReportStore
{
    Task<PrescriptionReportDto?> GetAsync(int customerId, CancellationToken cancellationToken);

    Task<PrescriptionReportDto?> GetByTxAsync(string txNumber, CancellationToken cancellationToken);
}

public sealed record SearchPrescriptionCustomersQuery(string? Phone, string? FullName)
    : IQuery<IReadOnlyList<PrescriptionCustomerDto>>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.ReportFinancial };
}

public sealed class SearchPrescriptionCustomersHandler(ICustomerLookupStore store)
    : IRequestHandler<SearchPrescriptionCustomersQuery, IReadOnlyList<PrescriptionCustomerDto>>
{
    public Task<IReadOnlyList<PrescriptionCustomerDto>> Handle(
        SearchPrescriptionCustomersQuery request, CancellationToken ct) =>
        store.SearchAsync(request.Phone, request.FullName, ct);
}

public sealed record PrintPrescriptionReportCommand(int CustomerId, string Reason)
    : ICommand<RenderedDocument>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.ReportFinancial };
}

public sealed class PrintPrescriptionReportCommandValidator
    : AbstractValidator<PrintPrescriptionReportCommand>
{
    public PrintPrescriptionReportCommandValidator()
    {
        RuleFor(x => x.CustomerId).GreaterThan(0);
        RuleFor(x => x.Reason).NotEmpty().MinimumLength(3).MaximumLength(500);
    }
}

public sealed class PrintPrescriptionReportHandler(
    IPrescriptionReportStore store,
    IReportRenderer renderer,
    IPreferencesStore preferences)
    : IRequestHandler<PrintPrescriptionReportCommand, RenderedDocument>
{
    public async Task<RenderedDocument> Handle(
        PrintPrescriptionReportCommand request, CancellationToken cancellationToken)
    {
        var report = await store.GetAsync(request.CustomerId, cancellationToken);
        if (report is null)
        {
            throw new DomainRuleException($"No prescription found for customer {request.CustomerId}.");
        }

        var letterhead = ReportLetterheadDto.From(await preferences.GetAsync(cancellationToken));
        return renderer.RenderPrescriptionReport(report, letterhead);
    }
}

/// <summary>Legacy RxTxNum report, selected by order/invoice number.</summary>
public sealed record PrintPrescriptionByTxCommand(string ReferenceNumber, string Reason)
    : ICommand<RenderedDocument>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.ReportFinancial };

    public static string Normalize(string value)
    {
        var trimmed = value.Trim();
        if (!trimmed.StartsWith("RC", StringComparison.OrdinalIgnoreCase))
            return trimmed.ToUpperInvariant();
        var digits = trimmed[2..];
        return int.TryParse(digits, out var number) && number > 0
            ? $"RC{number:D8}"
            : trimmed.ToUpperInvariant();
    }
}

public sealed class PrintPrescriptionByTxCommandValidator
    : AbstractValidator<PrintPrescriptionByTxCommand>
{
    public PrintPrescriptionByTxCommandValidator()
    {
        RuleFor(x => x.ReferenceNumber).NotEmpty().MaximumLength(20);
        RuleFor(x => x.Reason).NotEmpty().MinimumLength(3).MaximumLength(500);
    }
}

public sealed class PrintPrescriptionByTxHandler(
    IPrescriptionReportStore store,
    IReportRenderer renderer,
    IPreferencesStore preferences)
    : IRequestHandler<PrintPrescriptionByTxCommand, RenderedDocument>
{
    public async Task<RenderedDocument> Handle(
        PrintPrescriptionByTxCommand request, CancellationToken cancellationToken)
    {
        var txNumber = PrintPrescriptionByTxCommand.Normalize(request.ReferenceNumber);
        var report = await store.GetByTxAsync(txNumber, cancellationToken);
        if (report is null)
        {
            throw new DomainRuleException($"No prescription found for '{txNumber}'.");
        }

        var letterhead = ReportLetterheadDto.From(await preferences.GetAsync(cancellationToken));
        return renderer.RenderPrescriptionReport(report, letterhead);
    }
}
