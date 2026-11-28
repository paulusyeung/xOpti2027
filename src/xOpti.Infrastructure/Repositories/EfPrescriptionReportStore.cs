using Microsoft.EntityFrameworkCore;
using xOpti.Application.Reporting;
using xOpti.Domain.Values;
using xOpti.Infrastructure.Persistence;
using xOpti.Infrastructure.Persistence.Entities;

namespace xOpti.Infrastructure.Repositories;

public sealed class EfPrescriptionReportStore(XOptiDbContext context) : ICustomerLookupStore,
    IPrescriptionReportStore
{
    private static readonly TransactionType[] ReferenceTypes =
        [TransactionType.SalesOrder, TransactionType.RetailInvoice, TransactionType.RetailRefund];

    public async Task<IReadOnlyList<PrescriptionCustomerDto>> SearchAsync(
        string? phone, string? fullName, CancellationToken cancellationToken)
    {
        var query = context.Customers.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(phone))
            query = query.Where(row =>
                (row.HomePhone != null && row.HomePhone.Contains(phone))
                || (row.BizPhone != null && row.BizPhone.Contains(phone)));
        if (!string.IsNullOrWhiteSpace(fullName))
        {
            var pattern = "%" + fullName
                .Replace("\\", "\\\\", StringComparison.Ordinal)
                .Replace("%", "\\%", StringComparison.Ordinal)
                .Replace("_", "\\_", StringComparison.Ordinal) + "%";
            query = query.Where(row => row.FullName != null
                && EF.Functions.ILike(row.FullName, pattern, "\\"));
        }
        if (string.IsNullOrWhiteSpace(phone) && string.IsNullOrWhiteSpace(fullName))
            return [];

        return await query.OrderBy(row => row.FullName).Take(50)
            .Select(row => new PrescriptionCustomerDto(
                row.Id, row.FullName, row.LastName, row.FirstName, row.HomePhone, row.BizPhone))
            .ToListAsync(cancellationToken);
    }

    public Task<PrescriptionReportDto?> GetAsync(
        int customerId, CancellationToken cancellationToken) =>
        BuildAsync(customerId, null, cancellationToken);

    public async Task<PrescriptionReportDto?> GetByTxAsync(
        string txNumber, CancellationToken cancellationToken)
    {
        var header = await context.TxHeaders.AsNoTracking()
            .SingleOrDefaultAsync(row => row.TxNumber == txNumber, cancellationToken);
        return header is null
            ? null
            : await BuildAsync(header.CustomerId, header, cancellationToken);
    }

    private async Task<PrescriptionReportDto?> BuildAsync(
        int customerId, TxHeader? onlyHeader, CancellationToken cancellationToken)
    {
        var customer = await context.Customers.AsNoTracking()
            .Where(row => row.Id == customerId)
            .Select(row => new { row.LastName, row.FirstName, row.HomePhone, row.BizPhone })
            .SingleOrDefaultAsync(cancellationToken);
        if (customer is null) return null;

        var doctors = await context.Doctors.AsNoTracking()
            .ToDictionaryAsync(row => row.Id, row => row.DoctorName, cancellationToken);

        var headers = onlyHeader is not null
            ? [onlyHeader]
            : await context.TxHeaders.AsNoTracking()
                .Where(row => row.CustomerId == customerId && ReferenceTypes.Contains(row.TxType))
                .OrderByDescending(row => row.DateOfEntry)
                .ThenByDescending(row => row.TxNumber)
                .Take(2)
                .ToListAsync(cancellationToken);

        var pages = new List<RxPrescriptionPage>();
        foreach (var header in headers)
        {
            var lensRow = await context.TxSOrderLenses.AsNoTracking()
                .Where(row => row.TxNumber == header.TxNumber)
                .OrderBy(row => row.LineNumber)
                .FirstOrDefaultAsync(cancellationToken);
            var contactRow = await context.TxSOrderConts.AsNoTracking()
                .Where(row => row.TxNumber == header.TxNumber)
                .OrderBy(row => row.LineNumber)
                .FirstOrDefaultAsync(cancellationToken);

            var reference = header.TxNumber
                + (header.DateOfEntry is { } date ? " dated " + date.ToString("MMM dd, yyyy") : string.Empty)
                + (string.IsNullOrWhiteSpace(header.RefNumber) ? string.Empty : "  (" + header.RefNumber + ")");

            pages.Add(new RxPrescriptionPage(
                reference,
                lensRow is null ? RxPrescriptionTable.Empty : FromOrderLens(lensRow, doctors),
                contactRow is null ? RxPrescriptionTable.Empty : FromOrderContact(contactRow, doctors)));
        }

        var latestLens = await context.CustomerPresLenses.AsNoTracking()
            .Where(row => row.CustomerId == customerId)
            .OrderByDescending(row => row.IssuedOn)
            .FirstOrDefaultAsync(cancellationToken);
        var latestContact = await context.CustomerPresContacts.AsNoTracking()
            .Where(row => row.CustomerId == customerId)
            .OrderByDescending(row => row.IssuedOn)
            .FirstOrDefaultAsync(cancellationToken);

        return new PrescriptionReportDto(
            customerId,
            customer.LastName ?? string.Empty,
            customer.FirstName ?? string.Empty,
            string.IsNullOrWhiteSpace(customer.HomePhone) ? customer.BizPhone : customer.HomePhone,
            pages,
            latestLens is null ? RxPrescriptionTable.Empty : FromBookLens(latestLens, doctors),
            latestContact is null ? RxPrescriptionTable.Empty : FromBookContact(latestContact, doctors));
    }

    private static RxPrescriptionTable FromOrderLens(
        TxSOrderLens row, IReadOnlyDictionary<int, string?> doctors) => new(
        new RxEyeRow(
            Num(row.RightSphere), Num(row.RightCylinder), Int(row.RightAxis),
            Num(row.RightPdDist), Num(row.RightPdNear), Num(row.RightPrism),
            Num(row.RightAdd), Num(row.RightPupil), null, null, null, null, null,
            row.RightStyle, Num(row.RightSegHt), Num(row.RightOc), Num(row.RightBase), Num(row.RightVd)),
        new RxEyeRow(
            Num(row.LeftSphere), Num(row.LeftCylinder), Int(row.LeftAxis),
            Num(row.LeftPdDist), Num(row.LeftPdNear), Num(row.LeftPrism),
            Num(row.LeftAdd), Num(row.LeftPupil), null, null, null, null, null,
            row.LeftStyle, Num(row.LeftSegHt), Num(row.LeftOc), Num(row.LeftBase), Num(row.LeftVd)),
        Lookup(doctors, row.IssuedBy),
        row.IssuedOn);

    private static RxPrescriptionTable FromOrderContact(
        TxSOrderCont row, IReadOnlyDictionary<int, string?> doctors) => new(
        ContactRight(row.RightSphere, row.RightCylinder, row.RightAxis, row.RightKReadingV,
            row.RightKReadingH, row.RightPalp, row.RightCorn, row.RightPupil),
        ContactLeft(row.LeftSphere, row.LeftCylinder, row.LeftAxis, row.LeftKReadingV,
            row.LeftKReadingH, row.LeftPalp, row.LeftCorn, row.LeftPupil),
        Lookup(doctors, row.IssuedBy),
        row.IssuedOn);

    private static RxPrescriptionTable FromBookLens(
        CustomerPresLens row, IReadOnlyDictionary<int, string?> doctors) => new(
        new RxEyeRow(
            Num(row.RightSphere), Num(row.RightCylinder), Int(row.RightAxis),
            Num(row.RightPdDist), Num(row.RightPdNear), Num(row.RightPrism),
            Num(row.RightAdd), Num(row.RightPupil), null, null, null, null, null,
            null, null, null, null, null),
        new RxEyeRow(
            Num(row.LeftSphere), Num(row.LeftCylinder), Int(row.LeftAxis),
            Num(row.LeftPdDist), Num(row.LeftPdNear), Num(row.LeftPrism),
            Num(row.LeftAdd), Num(row.LeftPupil), null, null, null, null, null,
            null, null, null, null, null),
        Lookup(doctors, row.IssuedByDr),
        row.IssuedOn);

    private static RxPrescriptionTable FromBookContact(
        CustomerPresContact row, IReadOnlyDictionary<int, string?> doctors) => new(
        ContactRight(row.RightSphere, row.RightCylinder, row.RightAxis, row.RightKReadingV,
            row.RightKReadingH, row.RightPalp, row.RightCorn, row.RightPupil),
        ContactLeft(row.LeftSphere, row.LeftCylinder, row.LeftAxis, row.LeftKReadingV,
            row.LeftKReadingH, row.LeftPalp, row.LeftCorn, row.LeftPupil),
        Lookup(doctors, row.IssuedByDr),
        row.IssuedOn);

    private static RxEyeRow ContactRight(double sphere, double cylinder, int axis,
        double kReadingV, double kReadingH, double palp, double corn, double pupil) => new(
        Num(sphere), Num(cylinder), Int(axis), null, null, null, null, Num(pupil),
        Num(kReadingV), Num(kReadingH), Num(palp), null, Num(corn),
        null, null, null, null, null);

    private static RxEyeRow ContactLeft(double sphere, double cylinder, int axis,
        double kReadingV, double kReadingH, double palp, double corn, double pupil) => new(
        Num(sphere), Num(cylinder), Int(axis), null, null, null, null, Num(pupil),
        Num(kReadingV), Num(kReadingH), Num(palp), null, Num(corn),
        null, null, null, null, null);

    private static string? Lookup(IReadOnlyDictionary<int, string?> doctors, int id) =>
        doctors.TryGetValue(id, out var name) ? name : null;

    private static string? Num(double value) =>
        Math.Abs(value) < 0.005 ? null : value.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);

    private static string? Int(int value) => value == 0 ? null : value.ToString();
}
