using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
using xOpti.Application.Authorization;
using xOpti.Application.Analytics;
using xOpti.Application.Cash;
using xOpti.Application.Claims;
using xOpti.Application.Customers;
using xOpti.Application.Common;
using xOpti.Application.Identity;
using xOpti.Application.Identity.ListBranches;
using xOpti.Application.Identity.Staff;
using xOpti.Application.Inventory.AdjustStock;
using xOpti.Application.Inventory.Availability;
using xOpti.Application.Inventory.Documents;
using xOpti.Application.Inventory.IssueStock;
using xOpti.Application.Inventory.Reconciliation;
using xOpti.Application.Inventory.Summaries;
using xOpti.Application.Inventory.StockTake;
using xOpti.Application.Inventory.TransferStock;
using xOpti.Application.Inventory.Catalogue;
using xOpti.Application.Inventory.Valuation;
using xOpti.Application.Purchasing.ReceiveStock;
using xOpti.Application.Purchasing.RejectStock;
using xOpti.Application.Purchasing.SupplierDocuments;
using xOpti.Application.Inventory.GetInventorySummary;
using xOpti.Application.Reference;
using xOpti.Application.Sales.Documents;
using xOpti.Application.Sales.OrderEntry;
using xOpti.Application.Optical;
using xOpti.Application.Payments;
using xOpti.Application.Reporting;
using xOpti.Application.Wholesale;
using xOpti.Application.Prescriptions;
using xOpti.Application.Sales.Retail;
using xOpti.Application.Settings;
using xOpti.Application.Identity.UpdateBranchName;
using xOpti.Application.Sales.HoldSale;
using xOpti.Api.Middleware;

namespace xOpti.Api.Endpoints;

public static class Endpoints
{
    public static void MapAuthEndpoints(this WebApplication app)
    {
        var auth = app.MapGroup("/api/v1/auth");

        auth.MapGet("/csrf-token", (IAntiforgery antiforgery, HttpContext http) =>
        {
            var tokens = antiforgery.GetAndStoreTokens(http);
            return Results.Ok(new { token = tokens.RequestToken });
        }).AllowAnonymous().ExcludeFromDescription();

        auth.MapPost("/sign-in", async (
            SignInRequest request,
            SignInManager<xOpti.Infrastructure.Identity.XoptiUser> signInManager,
            UserManager<xOpti.Infrastructure.Identity.XoptiUser> users,
            xOpti.Application.Identity.ILegacyStaffAuthenticator legacyStaff,
            CancellationToken cancellationToken) =>
        {
            // Legacy staff authentication is the production path: staff_code +
            // staff.password, with job_title mapped to the approved app role.
            var staff = await legacyStaff.AuthenticateAsync(
                request.Username ?? string.Empty, request.Password ?? string.Empty,
                cancellationToken);
            if (staff is not null)
            {
                if (staff.Role is null)
                {
                    return InvalidCredentials();
                }

                var staffUser = await users.FindByNameAsync(staff.StaffCode);
                if (staffUser is null)
                {
                    staffUser = new xOpti.Infrastructure.Identity.XoptiUser
                    {
                        UserName = staff.StaffCode,
                        DisplayName = staff.DisplayName,
                        LegacyLevel = staff.SecurityLevel,
                        ResetRequired = false,
                        EmailConfirmed = false,
                    };
                    var created = await users.CreateAsync(staffUser);
                    if (!created.Succeeded)
                    {
                        return InvalidCredentials();
                    }
                }

                if (staffUser.Disabled)
                {
                    return InvalidCredentials();
                }

                staffUser.DisplayName = staff.DisplayName;
                staffUser.LegacyLevel = staff.SecurityLevel;
                staffUser.ResetRequired = false;
                var updated = await users.UpdateAsync(staffUser);
                if (!updated.Succeeded)
                {
                    return InvalidCredentials();
                }

                var roles = await users.GetRolesAsync(staffUser);
                foreach (var existing in roles.Where(role => role != staff.Role))
                {
                    await users.RemoveFromRoleAsync(staffUser, existing);
                }
                if (!roles.Contains(staff.Role))
                {
                    var added = await users.AddToRoleAsync(staffUser, staff.Role);
                    if (!added.Succeeded)
                    {
                        return InvalidCredentials();
                    }
                }

                await signInManager.SignInAsync(
                    staffUser, isPersistent: request.KeepSignedIn);
                return Results.Ok(new
                {
                    username = staffUser.UserName,
                    displayName = staffUser.DisplayName,
                });
            }

            // Non-staff application accounts (administrative/reset accounts)
            // continue to use the Identity password path.
            var user = string.IsNullOrWhiteSpace(request.Username)
                ? null
                : await users.FindByNameAsync(request.Username!);

            // Uniform failure shape whether the user is missing, locked out,
            // or the password is wrong: never reveal account existence.
            if (user is null || user.Disabled)
            {
                return InvalidCredentials();
            }

            if (user.ResetRequired)
            {
                return Results.Problem(new ProblemDetails
                {
                    Type = Problems.ResetRequired,
                    Title = "Password reset required",
                    Status = StatusCodes.Status403Forbidden,
                    Detail = "This account is not activated; complete the administrator-issued password reset first.",
                });
            }

            var result = await signInManager.PasswordSignInAsync(
                user,
                request.Password ?? string.Empty,
                isPersistent: request.KeepSignedIn,
                lockoutOnFailure: true);

            if (result.Succeeded)
            {
                return Results.Ok(new { username = user.UserName, displayName = user.DisplayName });
            }

            return InvalidCredentials();
        }).AllowAnonymous();

        auth.MapPost("/reset-password", async (
            CompleteResetRequest request,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new CompletePasswordResetCommand(request.Username, request.Token, request.NewPassword),
                cancellationToken);
            return Results.Ok(result);
        })
        .AllowAnonymous()
        .Produces<PasswordResetCompletedDto>();

        auth.MapPost("/sign-out", async (
            SignInManager<xOpti.Infrastructure.Identity.XoptiUser> signInManager) =>
        {
            await signInManager.SignOutAsync();
            return Results.NoContent();
        });

        // Read-only session identity for the SPA shell (permission-driven navigation).
        // Returns no tokens or secret material; the API remains the authority for
        // every permission check.
        auth.MapGet("/me", async (
            ClaimsPrincipal principal,
            UserManager<xOpti.Infrastructure.Identity.XoptiUser> users) =>
        {
            var user = await users.GetUserAsync(principal);
            if (user is null)
            {
                return Results.Problem(new ProblemDetails
                {
                    Type = Problems.Unauthenticated,
                    Title = "Unauthorized",
                    Status = StatusCodes.Status401Unauthorized,
                    Detail = "No valid session.",
                });
            }

            var permissions = principal
                .FindAll(xOpti.Infrastructure.ClaimsCurrentPrincipal.PermissionClaimType)
                .Select(claim => claim.Value)
                .Distinct(StringComparer.Ordinal)
                .OrderBy(value => value, StringComparer.Ordinal)
                .ToArray();

            var branch = principal.FindFirstValue(xOpti.Infrastructure.ClaimsCurrentPrincipal.BranchClaimType);
            return Results.Ok(new CurrentUserResponse(
                user.UserName ?? string.Empty, user.DisplayName, branch, permissions));
        })
        .RequireAuthorization()
        .Produces<CurrentUserResponse>(StatusCodes.Status200OK)
        .Produces(StatusCodes.Status401Unauthorized);

        auth.MapGet("/menu-access", async (
            ClaimsPrincipal principal,
            UserManager<xOpti.Infrastructure.Identity.XoptiUser> users,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var user = await users.GetUserAsync(principal);
            if (user is null || string.IsNullOrWhiteSpace(user.UserName))
            {
                return Results.Problem(new ProblemDetails
                {
                    Type = Problems.Unauthenticated,
                    Title = "Unauthorized",
                    Status = StatusCodes.Status401Unauthorized,
                    Detail = "No valid session.",
                });
            }

            var result = await dispatcher.DispatchAsync(
                new GetEffectiveMenuAccessQuery(user.UserName), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization()
        .ExcludeFromDescription();

        static IResult InvalidCredentials() => Results.Problem(new ProblemDetails
        {
            Type = Problems.Unauthenticated,
            Title = "Invalid credentials",
            Status = StatusCodes.Status401Unauthorized,
            Detail = "The username or password is incorrect.",
        });
    }

    public static void MapXOptiApiVersioned(this WebApplication app)
    {
        var versionSet = app.NewApiVersionSet()
            .HasApiVersion(new Asp.Versioning.ApiVersion(1, 0))
            .ReportApiVersions()
            .Build();

        // Literal /api/v1 prefix so the OpenAPI contract carries stable paths;
        // the version set reports v1. New versions mount /api/v2 alongside.
        var v1 = app.MapGroup("/api/v1")
            .WithApiVersionSet(versionSet);

        v1.MapGet("/branches", async (
            string? cursor,
            int? pageSize,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new ListBranchesQuery(cursor, pageSize ?? 20), cancellationToken);
            return Results.Json(result);
        })
        .Produces<PagedResult<BranchDto>>();

        v1.MapGet("/admin/branches", async (
            string? search, string? cursor, int? pageSize, bool? includeRetired,
            IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new ListBranchCodingQuery(search, cursor, pageSize ?? 50, includeRetired ?? false),
                cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.MasterDataMaintain}")
        .Produces<PagedResult<BranchCodingDto>>();

        v1.MapGet("/admin/branches/{code}", async (
            string code, IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetBranchCodingQuery(code), cancellationToken);
            return result is null ? Results.NotFound() : Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.MasterDataMaintain}")
        .Produces<BranchCodingDto>()
        .Produces(StatusCodes.Status404NotFound);

        v1.MapPost("/admin/branches", async (
            BranchCodingRequest request, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new CreateBranchCodingCommand(
                request.BranchCode ?? string.Empty, ToBranchCodingInput(request), request.Reason),
                cancellationToken);
            return Results.Created($"/api/v1/admin/branches/{result.BranchCode}", result);
        })
        .RequireAuthorization($"perm:{PermissionNames.MasterDataMaintain}")
        .Produces<BranchCodingDto>(StatusCodes.Status201Created);

        v1.MapPut("/admin/branches/{code}", async (
            string code, BranchCodingRequest request, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new UpdateBranchCodingCommand(
                code, ToBranchCodingInput(request), request.Reason), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.MasterDataMaintain}")
        .Produces<BranchCodingDto>();

        v1.MapGet("/admin/payment-methods", async (
            string? search, string? cursor, int? pageSize, bool? includeRetired,
            IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new ListPaymentCodingQuery(search, cursor, pageSize ?? 50, includeRetired ?? false),
                cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.MasterDataMaintain}")
        .Produces<PagedResult<PaymentCodingDto>>();

        v1.MapGet("/admin/payment-methods/{code}", async (
            string code, IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetPaymentCodingQuery(code), cancellationToken);
            return result is null ? Results.NotFound() : Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.MasterDataMaintain}")
        .Produces<PaymentCodingDto>()
        .Produces(StatusCodes.Status404NotFound);

        v1.MapPost("/admin/payment-methods", async (
            PaymentCodingRequest request, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new CreatePaymentCodingCommand(
                request.Code ?? string.Empty, ToPaymentCodingInput(request), request.Reason),
                cancellationToken);
            return Results.Created($"/api/v1/admin/payment-methods/{result.Code}", result);
        })
        .RequireAuthorization($"perm:{PermissionNames.MasterDataMaintain}")
        .Produces<PaymentCodingDto>(StatusCodes.Status201Created);

        v1.MapPut("/admin/payment-methods/{code}", async (
            string code, PaymentCodingRequest request, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new UpdatePaymentCodingCommand(
                code, ToPaymentCodingInput(request), request.Reason), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.MasterDataMaintain}")
        .Produces<PaymentCodingDto>();

        v1.MapGet("/admin/staff/{id}", async (
            string id,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new GetStaffQuery(id), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.MasterDataMaintain}")
        .Produces<StaffAccountDto>();

        v1.MapPost("/admin/staff", async (
            CreateStaffRequest request,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new CreateStaffCommand(request.UserName, request.DisplayName, request.Role, request.BranchCode, request.Reason),
                cancellationToken);
            return Results.Created($"/api/v1/admin/staff/{result.Account.Id}", result);
        })
        .RequireAuthorization($"perm:{PermissionNames.MasterDataMaintain}")
        .Produces<StaffCredentialsDto>(StatusCodes.Status201Created);

        v1.MapPost("/admin/staff/{id}/disable", async (
            string id,
            ReasonRequest request,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new DisableStaffCommand(id, request.Reason), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.MasterDataMaintain}")
        .Produces<StaffAccountDto>();

        v1.MapPost("/admin/staff/{id}/enable", async (
            string id,
            ReasonRequest request,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new EnableStaffCommand(id, request.Reason), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.MasterDataMaintain}")
        .Produces<StaffAccountDto>();

        v1.MapPost("/admin/staff/{id}/force-reset", async (
            string id,
            ReasonRequest request,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new ForceStaffResetCommand(id, request.Reason), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.MasterDataMaintain}")
        .Produces<StaffCredentialsDto>();

        v1.MapPut("/admin/staff/{id}/role", async (
            string id,
            ChangeRoleRequest request,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new ChangeStaffRoleCommand(id, request.Role, request.Reason), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.MasterDataMaintain}")
        .Produces<StaffAccountDto>();

        v1.MapPut("/admin/staff/{id}/branch", async (
            string id,
            SetBranchRequest request,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new SetStaffBranchCommand(id, request.BranchCode, request.Reason), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.MasterDataMaintain}")
        .Produces<StaffAccountDto>();

        v1.MapPost("/admin/import", async (
            ImportRequest request, IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new ImportMasterDataCommand(request.Kind, request.Csv, request.DryRun, request.Reason),
                cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.MasterDataMaintain}")
        .Produces<ImportResultDto>();

        v1.MapGet("/admin/preferences", async (
            IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new GetPreferencesQuery(), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.MasterDataMaintain}")
        .Produces<PreferenceSettingsDto>();

        v1.MapPut("/admin/preferences", async (
            UpdatePreferencesRequest request, IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new UpdatePreferencesCommand(
                request.ProductName, request.UserName, request.UserAddress, request.OwnerName,
                request.OwnerAddress, request.GstNumber, request.PstNumber,
                request.TaxARate, request.TaxBRate, request.Reason,
                request.UserPhone, request.UserFax, request.OwnerPhone, request.OwnerFax,
                request.UserCityCode, request.UserProvince,
                request.UserPostalCode, request.UserCountryCode,
                request.UserContactPerson, request.OwnerCityCode, request.OwnerProvince,
                request.OwnerPostalCode, request.OwnerCountry, request.OwnerContactPerson),
                cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.MasterDataMaintain}")
        .Produces<PreferencesDto>();

        v1.MapPut("/admin/preferences/transaction-numbers/{prefix}", async (
            string prefix, UpdateTransactionNumberRequest request,
            IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new UpdateTransactionNumberCommand(
                prefix, request.NextNumber, request.Description, request.Value,
                request.Remarks, request.Reason),
                cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.MasterDataMaintain}")
        .Produces<CounterDto>();

        v1.MapGet("/inventory/{sku}/valuation", async (
            string sku, IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new GetInventoryValuationQuery(sku), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryAdjust}")
        .Produces<InventoryValuationDto>();

        v1.MapGet("/inventory/{sku}/availability", async (
            string sku, IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new GetSkuAvailabilityQuery(sku), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryAdjust}")
        .Produces<SkuAvailabilityDto>();

        v1.MapGet("/inventory/{sku}/movements", async (
            string sku, string? cursor, int? pageSize,
            IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new ListSkuMovementsQuery(sku, cursor, pageSize ?? 50), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryAdjust}")
        .Produces<PagedResult<MovementDto>>();

        v1.MapGet("/admin/skus", async (
            string? search, string? cursor, int? pageSize, int? page,
            string? sortBy, string? sortDirection,
            string? departmentCode, string? classCode, string? categoryCode,
            string? supplierCode, string? brandCode, string? model, string? size,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new ListCatalogueQuery(search, cursor, pageSize ?? 50, page, sortBy, sortDirection,
                    departmentCode, classCode, categoryCode, supplierCode, brandCode, model, size),
                cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryAdjust}")
        .Produces<PagedResult<CatalogueItemDto>>();

        v1.MapPost("/admin/skus/generate", async (
            IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new GenerateSkuCommand(), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryAdjust}")
        .Produces<GeneratedSkuDto>();

        v1.MapGet("/admin/skus/{sku}", async (
            string sku, IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new GetSkuQuery(sku), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryAdjust}")
        .Produces<CatalogueItemDto>();

        v1.MapPost("/admin/skus", async (
            CreateSkuRequest request, IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new CreateSkuCommand(
                request.Sku, request.Name, request.DepartmentCode, request.ClassCode, request.CategoryCode,
                request.SupplierCode, request.BrandCode, request.MaterialCode, request.LotTracked,
                request.RetailPriceFlag, request.WholesalePriceFlag, request.Reason,
                request.Model, request.Color, request.Size, request.Bridge, request.Temple,
                request.Sphere, request.Cylinder, request.Diameter, request.BaseCurve,
                request.Remarks, request.ReorderLevel, request.ReorderQty), cancellationToken);
            return Results.Created($"/api/v1/admin/skus/{result.Sku}", result);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryAdjust}")
        .Produces<CatalogueItemDto>(StatusCodes.Status201Created);

        v1.MapPut("/admin/skus/{sku}", async (
            string sku, UpdateSkuRequest request,
            IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new UpdateSkuCommand(
                sku, request.Name, request.DepartmentCode, request.ClassCode, request.CategoryCode,
                request.SupplierCode, request.BrandCode, request.MaterialCode, request.LotTracked,
                request.RetailPriceFlag, request.WholesalePriceFlag, request.Reason,
                request.Model, request.Color, request.Size, request.Bridge, request.Temple,
                request.Sphere, request.Cylinder, request.Diameter, request.BaseCurve,
                request.Remarks, request.ReorderLevel, request.ReorderQty), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryAdjust}")
        .Produces<CatalogueItemDto>();

        v1.MapPost("/admin/skus/{sku}/retire", async (
            string sku, RetireSkuRequest request,
            IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new RetireSkuCommand(sku, request.Reason, request.ConfirmOnHand), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryAdjust}")
        .Produces<CatalogueItemDto>();

        v1.MapGet("/admin/skus/{sku}/prices", async (
            string sku, IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new GetSkuPricesQuery(sku), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryAdjust}")
        .Produces<SkuPricesDto>();

        v1.MapPut("/admin/skus/{sku}/prices", async (
            string sku, SetPricesRequest request,
            IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new SetSkuPricesCommand(
                sku, request.RetailPrice, request.LeastSellingPrice, request.RetailMarkdownAmount,
                request.RetailMarkdownPercent, request.SuggestedRetailPrice,
                request.GradeA, request.GradeB, request.GradeC, request.Reason), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryAdjust}")
        .Produces<SkuPricesDto>();

        v1.MapPost("/admin/skus/{sku}/barcode", async (
            string sku, ReasonRequest request,
            IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GenerateBarcodeTagCommand(sku, request.Reason), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryAdjust}")
        .Produces<BarcodeTagDto>();

        v1.MapGet("/admin/skus/{sku}/barcode", async (
            string sku, IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new ReprintBarcodeTagCommand(sku), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryAdjust}")
        .Produces<BarcodeTagDto>();

        v1.MapGet("/admin/suppliers", async (
            string? search, string? cursor, int? pageSize, int? page,
            string? sortBy, string? sortDirection, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new ListSuppliersQuery(search, cursor, pageSize ?? 50, page, sortBy, sortDirection), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.MasterDataMaintain}")
        .Produces<PagedResult<SupplierDto>>();

        v1.MapGet("/admin/suppliers/coding-options", async (
            IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetSupplierCodingOptionsQuery(), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.MasterDataMaintain}")
        .Produces<SupplierCodingOptionsDto>();

        v1.MapPost("/admin/suppliers", async (
            CreateSupplierRequest request, IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new CreateSupplierCommand(
                request.SupplierCode, request.Name, request.CityCode, request.Province,
                request.Country, request.Phone, request.ContactPerson, request.CreditLimit,
                request.PaymentTerms, request.Reason,
                request.Address, request.PostCode,
                request.PhoneGenFax, request.PhoneAcDeptExt, request.PhoneAcDeptFax,
                request.PhoneSaleExt, request.PhoneSaleFax,
                request.PhoneServiceExt, request.PhoneServiceFax,
                request.AccountNo, request.DateStarted, request.Remarks,
                request.GstNumber, request.PstNumber,
                request.TollFreePhone1, request.TollFreePhone2,
                request.TollFreeFax1, request.TollFreeFax2), cancellationToken);
            return Results.Created($"/api/v1/admin/suppliers/{result.SupplierCode}", result);
        })
        .RequireAuthorization($"perm:{PermissionNames.MasterDataMaintain}")
        .Produces<SupplierDto>(StatusCodes.Status201Created);

        v1.MapGet("/admin/suppliers/{code}", async (
            string code, IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new GetSupplierQuery(code), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.MasterDataMaintain}")
        .Produces<SupplierDto>();

        v1.MapPut("/admin/suppliers/{code}", async (
            string code, UpdateSupplierRequest request, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new UpdateSupplierCommand(request.Input with { SupplierCode = code }, request.Reason),
                cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.MasterDataMaintain}")
        .Produces<SupplierDto>();

        v1.MapPost("/admin/suppliers/{code}/retire", async (
            string code, RetireSupplierRequest request, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            await dispatcher.DispatchAsync(
                new RetireSupplierCommand(code, request.Reason), cancellationToken);
            return Results.NoContent();
        })
        .RequireAuthorization($"perm:{PermissionNames.MasterDataMaintain}")
        .Produces(StatusCodes.Status204NoContent);

        v1.MapGet("/admin/suppliers/{code}/contacts", async (
            string code, IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new ListSupplierContactsQuery(code), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.MasterDataMaintain}")
        .Produces<IReadOnlyList<SupplierContactDto>>();

        v1.MapPost("/admin/suppliers/{code}/contacts", async (
            string code, CreateContactRequest request,
            IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new CreateSupplierContactCommand(
                code, request.FirstName, request.Initial, request.LastName,
                request.JobTitle, request.Phone, request.Reason), cancellationToken);
            return Results.Created($"/api/v1/admin/suppliers/{code}/contacts", result);
        })
        .RequireAuthorization($"perm:{PermissionNames.MasterDataMaintain}")
        .Produces<SupplierContactDto>(StatusCodes.Status201Created);

        v1.MapGet("/admin/doctors/coding-options", async (
            IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetSupplierCodingOptionsQuery(), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.MasterDataMaintain}")
        .Produces<SupplierCodingOptionsDto>();

        v1.MapGet("/admin/doctors", async (
            string? search, string? cursor, int? pageSize, bool? includeRetired,
            IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new ListDoctorsQuery(search, cursor, pageSize ?? 50, includeRetired ?? false),
                cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.MasterDataMaintain}")
        .Produces<PagedResult<DoctorDto>>();

        v1.MapPost("/admin/doctors", async (
            CreateDoctorRequest request, IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new CreateDoctorCommand(
                request.Name, request.Address, request.CityCode, request.Province,
                request.Country, request.Phone, request.PostalCode, request.Reason,
                request.Fax, request.Emergency), cancellationToken);
            return Results.Created($"/api/v1/admin/doctors/{result.Id}", result);
        })
        .RequireAuthorization($"perm:{PermissionNames.MasterDataMaintain}")
        .Produces<DoctorDto>(StatusCodes.Status201Created);

        v1.MapGet("/admin/doctors/{id:int}", async (
            int id, IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new GetDoctorQuery(id), cancellationToken);
            return result is null ? Results.NotFound() : Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.MasterDataMaintain}")
        .Produces<DoctorDto>()
        .Produces(StatusCodes.Status404NotFound);

        v1.MapPut("/admin/doctors/{id:int}", async (
            int id, UpdateDoctorRequest request, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var input = new DoctorDto(id, request.Name, request.Address, request.CityCode,
                request.Province, request.Country, request.Phone, request.PostalCode,
                request.Fax, request.Emergency);
            var result = await dispatcher.DispatchAsync(
                new UpdateDoctorCommand(input, request.Reason), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.MasterDataMaintain}")
        .Produces<DoctorDto>();

        v1.MapPost("/admin/branches/{code}/deactivate", async (
            string code, DeactivateBranchRequest request,
            IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new DeactivateBranchCommand(code, request.Reason, request.TargetBranchCode), cancellationToken);
            return Results.Ok(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.MasterDataMaintain}")
        .Produces<bool>();

        v1.MapGet("/admin/reference/{kind}", async (
            ReferenceKind kind,
            string? search,
            string? cursor,
            int? pageSize,
            string? country,
            bool? includeRetired,
            int? page,
            string? sortBy,
            string? sortDirection,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new ListReferencesQuery(
                    kind, search, cursor, pageSize ?? 50, country, includeRetired ?? false,
                    page, sortBy, sortDirection), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.MasterDataMaintain}")
        .Produces<PagedResult<ReferenceItemDto>>();

        v1.MapGet("/admin/reference/{kind}/export", async (
            ReferenceKind kind,
            string? search,
            bool? includeRetired,
            string? sortBy,
            string? sortDirection,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new ExportReferencesQuery(
                    kind, search, includeRetired ?? false, sortBy, sortDirection), cancellationToken);
            return Results.File(result.Content, result.ContentType, result.FileName);
        })
        .RequireAuthorization($"perm:{PermissionNames.MasterDataMaintain}");

        v1.MapGet("/admin/customer-reports/options", async (
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetCustomerReportOptionsQuery(), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.SalesOrderCreate}")
        .Produces<CustomerReportOptionsDto>();

        v1.MapGet("/admin/customer-reports/{kind}", async (
            CustomerReportKind kind,
            int? days,
            bool? includeZeroPurchase,
            string? country,
            string? lastName,
            int? page,
            int? pageSize,
            string? sortBy,
            string? sortDirection,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetCustomerReportQuery(
                    kind, days ?? 30, includeZeroPurchase ?? true, country, lastName,
                    page ?? 1, pageSize ?? 50, sortBy, sortDirection), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.SalesOrderCreate}")
        .Produces<CustomerReportPageDto>();

        v1.MapGet("/admin/customer-reports/{kind}/export", async (
            CustomerReportKind kind,
            int? days,
            bool? includeZeroPurchase,
            string? country,
            string? lastName,
            string? sortBy,
            string? sortDirection,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new ExportCustomerReportQuery(
                    kind, days ?? 30, includeZeroPurchase ?? true, country, lastName,
                    sortBy, sortDirection), cancellationToken);
            return Results.File(result.Content, result.ContentType, result.FileName);
        })
        .RequireAuthorization($"perm:{PermissionNames.SalesOrderCreate}");

        v1.MapGet("/admin/inventory-reports/insufficient-stock/options", async (
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetInsufficientStockOptionsQuery(), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryAdjust}")
        .Produces<InsufficientStockOptionsDto>();

        v1.MapGet("/admin/inventory-reports/insufficient-stock", async (
            string? department,
            string? @class,
            string? category,
            int? page,
            int? pageSize,
            string? sortBy,
            string? sortDirection,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetInsufficientStockReportQuery(
                    department, @class, category, page ?? 1, pageSize ?? 50,
                    sortBy, sortDirection), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryAdjust}")
        .Produces<InsufficientStockPageDto>();

        v1.MapGet("/admin/inventory-reports/insufficient-stock/export", async (
            string? department,
            string? @class,
            string? category,
            string? sortBy,
            string? sortDirection,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new ExportInsufficientStockReportQuery(
                    department, @class, category, sortBy, sortDirection), cancellationToken);
            return Results.File(result.Content, result.ContentType, result.FileName);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryAdjust}");

        v1.MapGet("/admin/inventory-reports/special-on-hand/export", async (
            bool? includeLocal,
            bool? includeLsp,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new ExportInventorySpecialOnHandQuery(includeLocal ?? true, includeLsp ?? false),
                cancellationToken);
            return Results.File(result.Content, result.ContentType, result.FileName);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryAdjust}");

        v1.MapGet("/admin/inventory-reports/special-on-hand", async (
            bool? includeLocal,
            bool? includeLsp,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetInventorySpecialOnHandQuery(includeLocal ?? true, includeLsp ?? false),
                cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryAdjust}")
        .Produces<InventoryOnHandSummaryDto>();

        v1.MapGet("/admin/inventory-reports/special-purchase/export", async (
            DateOnly? dateFrom,
            DateOnly? dateTo,
            bool? includeLocal,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new ExportInventorySpecialPurchaseQuery(
                    dateFrom ?? InventorySpecialPurchaseDefaults.From,
                    dateTo ?? InventorySpecialPurchaseDefaults.To,
                    includeLocal ?? true),
                cancellationToken);
            return Results.File(result.Content, result.ContentType, result.FileName);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryAdjust}");

        v1.MapGet("/admin/inventory-reports/special-purchase", async (
            DateOnly? dateFrom,
            DateOnly? dateTo,
            bool? includeLocal,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetInventorySpecialPurchaseQuery(
                    dateFrom ?? InventorySpecialPurchaseDefaults.From,
                    dateTo ?? InventorySpecialPurchaseDefaults.To,
                    includeLocal ?? true),
                cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryAdjust}")
        .Produces<InventoryOnHandSummaryDto>();

        v1.MapGet("/admin/inventory-reports/restocking/export", async (
            DateOnly? dateFrom,
            DateOnly? dateTo,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new ExportRestockingReportQuery(
                    dateFrom ?? RestockingReportDefaults.From,
                    dateTo ?? RestockingReportDefaults.To),
                cancellationToken);
            return Results.File(result.Content, result.ContentType, result.FileName);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryAdjust}");

        v1.MapGet("/admin/inventory-reports/restocking", async (
            DateOnly? dateFrom,
            DateOnly? dateTo,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetRestockingReportQuery(
                    dateFrom ?? RestockingReportDefaults.From,
                    dateTo ?? RestockingReportDefaults.To),
                cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryAdjust}")
        .Produces<RestockingReportDto>();

        v1.MapGet("/admin/inventory-reports/sales-by-category/export", async (
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new ExportSalesByCategoryQuery(), cancellationToken);
            return Results.File(result.Content, result.ContentType, result.FileName);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}");

        v1.MapGet("/admin/inventory-reports/sales-by-category", async (
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetSalesByCategoryQuery(), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}")
        .Produces<SalesByCategoryDto>();

        v1.MapGet("/admin/inventory-reports/on-hand-summary/export", async (
            bool? includeLsp,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new ExportInventoryOnHandSummaryQuery(includeLsp ?? false), cancellationToken);
            return Results.File(result.Content, result.ContentType, result.FileName);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryAdjust}");

        v1.MapGet("/admin/inventory-reports/on-hand-summary", async (
            bool? includeLsp,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetInventoryOnHandSummaryQuery(includeLsp ?? false), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryAdjust}")
        .Produces<InventoryOnHandSummaryDto>();

        v1.MapGet("/admin/inventory-reports/slow-movement/export", async (
            long? days,
            string? sortBy,
            string? sortDirection,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new ExportSlowMovementQuery(days ?? 30, sortBy, sortDirection),
                cancellationToken);
            return Results.File(result.Content, result.ContentType, result.FileName);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryAdjust}");

        v1.MapGet("/admin/inventory-reports/slow-movement", async (
            long? days,
            int? page,
            int? pageSize,
            string? sortBy,
            string? sortDirection,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetSlowMovementQuery(
                    days ?? 30, page ?? 1, pageSize ?? 50, sortBy, sortDirection),
                cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryAdjust}")
        .Produces<SlowMovementPageDto>();

        v1.MapGet("/admin/inventory-reports/stock-adjustment/export", async (
            DateOnly? dateFrom,
            DateOnly? dateTo,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new ExportStockAdjustmentListingQuery(
                    dateFrom ?? StockAdjustmentListingDefaults.From,
                    dateTo ?? StockAdjustmentListingDefaults.To),
                cancellationToken);
            return Results.File(result.Content, result.ContentType, result.FileName);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryAdjust}");

        v1.MapGet("/admin/inventory-reports/stock-adjustment", async (
            DateOnly? dateFrom,
            DateOnly? dateTo,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetStockAdjustmentListingQuery(
                    dateFrom ?? StockAdjustmentListingDefaults.From,
                    dateTo ?? StockAdjustmentListingDefaults.To),
                cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryAdjust}")
        .Produces<StockAdjustmentListingDto>();

        v1.MapGet("/admin/inventory-reports/stock-received/export", async (
            DateOnly? dateFrom,
            DateOnly? dateTo,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new ExportStockReceivedListingQuery(
                    dateFrom ?? StockReceivedListingDefaults.From,
                    dateTo ?? StockReceivedListingDefaults.To),
                cancellationToken);
            return Results.File(result.Content, result.ContentType, result.FileName);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryAdjust}");

        v1.MapGet("/admin/inventory-reports/stock-received", async (
            DateOnly? dateFrom,
            DateOnly? dateTo,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetStockReceivedListingQuery(
                    dateFrom ?? StockReceivedListingDefaults.From,
                    dateTo ?? StockReceivedListingDefaults.To),
                cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryAdjust}")
        .Produces<StockReceivedListingDto>();

        v1.MapGet("/admin/inventory-reports/stock-received-by-supplier/export", async (
            DateOnly? dateFrom,
            DateOnly? dateTo,
            string? supplierCode,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new ExportStockReceivedBySupplierQuery(
                    dateFrom ?? StockReceivedBySupplierDefaults.From,
                    dateTo ?? StockReceivedBySupplierDefaults.To,
                    supplierCode),
                cancellationToken);
            return Results.File(result.Content, result.ContentType, result.FileName);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryAdjust}");

        v1.MapGet("/admin/inventory-reports/stock-received-by-supplier", async (
            DateOnly? dateFrom,
            DateOnly? dateTo,
            string? supplierCode,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetStockReceivedBySupplierQuery(
                    dateFrom ?? StockReceivedBySupplierDefaults.From,
                    dateTo ?? StockReceivedBySupplierDefaults.To,
                    supplierCode),
                cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryAdjust}")
        .Produces<StockReceivedBySupplierDto>();

        v1.MapGet("/admin/inventory-reports/stock-rejected/export", async (
            DateOnly? dateFrom,
            DateOnly? dateTo,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new ExportStockRejectedListingQuery(
                    dateFrom ?? StockRejectedListingDefaults.From,
                    dateTo ?? StockRejectedListingDefaults.To),
                cancellationToken);
            return Results.File(result.Content, result.ContentType, result.FileName);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryAdjust}");

        v1.MapGet("/admin/inventory-reports/stock-rejected", async (
            DateOnly? dateFrom,
            DateOnly? dateTo,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetStockRejectedListingQuery(
                    dateFrom ?? StockRejectedListingDefaults.From,
                    dateTo ?? StockRejectedListingDefaults.To),
                cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryAdjust}")
        .Produces<StockRejectedListingDto>();

        v1.MapGet("/admin/inventory-reports/cost-margin/options", async (
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetCostMarginOptionsQuery(), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.CostView}")
        .Produces<InsufficientStockOptionsDto>();

        v1.MapGet("/admin/inventory-reports/cost-margin/export", async (
            string? department,
            string? @class,
            string? category,
            string? sortBy,
            string? sortDirection,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new ExportCostMarginQuery(department, @class, category, sortBy, sortDirection),
                cancellationToken);
            return Results.File(result.Content, result.ContentType, result.FileName);
        })
        .RequireAuthorization($"perm:{PermissionNames.CostView}");

        v1.MapGet("/admin/inventory-reports/cost-margin", async (
            string? department,
            string? @class,
            string? category,
            int? page,
            int? pageSize,
            string? sortBy,
            string? sortDirection,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetCostMarginQuery(
                    department, @class, category, page ?? 1, pageSize ?? 50, sortBy, sortDirection),
                cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.CostView}")
        .Produces<CostMarginPageDto>();

        v1.MapGet("/admin/pos/daily-closing/{reportId}/pdf", async (
            string reportId,
            DateOnly date,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetDailyClosingReportPdfQuery(reportId, date), cancellationToken);
            return Results.File(result.Content, result.ContentType, result.FileName);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}")
        .Produces(StatusCodes.Status200OK, contentType: "application/pdf");

        v1.MapGet("/admin/inventory-reports/daily-cash-receipts/export", async (
            DateOnly? dateFrom,
            DateOnly? dateTo,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new ExportDailyCashReceiptsQuery(
                    dateFrom ?? DailyCashReceiptsDefaults.From,
                    dateTo ?? DailyCashReceiptsDefaults.To),
                cancellationToken);
            return Results.File(result.Content, result.ContentType, result.FileName);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}");

        v1.MapGet("/admin/inventory-reports/daily-cash-receipts", async (
            DateOnly? dateFrom,
            DateOnly? dateTo,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetDailyCashReceiptsQuery(
                    dateFrom ?? DailyCashReceiptsDefaults.From,
                    dateTo ?? DailyCashReceiptsDefaults.To),
                cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}")
        .Produces<DailyCashReceiptsDto>();

        v1.MapGet("/admin/inventory-reports/exceptional-sales/export", async (
            DateOnly? dateFrom,
            DateOnly? dateTo,
            decimal? pctBelow,
            decimal? pctAbove,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new ExportExceptionalSalesReportQuery(
                    dateFrom ?? ExceptionalSalesDefaults.From,
                    dateTo ?? ExceptionalSalesDefaults.To,
                    pctBelow ?? ExceptionalSalesDefaults.PctBelow,
                    pctAbove ?? ExceptionalSalesDefaults.PctAbove),
                cancellationToken);
            return Results.File(result.Content, result.ContentType, result.FileName);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}");

        v1.MapGet("/admin/inventory-reports/exceptional-sales", async (
            DateOnly? dateFrom,
            DateOnly? dateTo,
            decimal? pctBelow,
            decimal? pctAbove,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetExceptionalSalesReportQuery(
                    dateFrom ?? ExceptionalSalesDefaults.From,
                    dateTo ?? ExceptionalSalesDefaults.To,
                    pctBelow ?? ExceptionalSalesDefaults.PctBelow,
                    pctAbove ?? ExceptionalSalesDefaults.PctAbove),
                cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}")
        .Produces<ExceptionalSalesDto>();

        v1.MapGet("/admin/inventory-reports/invoice-list-by-date/export", async (
            DateOnly? dateFrom,
            DateOnly? dateTo,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new ExportInvoiceListByDateQuery(
                    dateFrom ?? InvoiceListByDateDefaults.From,
                    dateTo ?? InvoiceListByDateDefaults.To),
                cancellationToken);
            return Results.File(result.Content, result.ContentType, result.FileName);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}");

        v1.MapGet("/admin/inventory-reports/invoice-list-by-date", async (
            DateOnly? dateFrom,
            DateOnly? dateTo,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetInvoiceListByDateQuery(
                    dateFrom ?? InvoiceListByDateDefaults.From,
                    dateTo ?? InvoiceListByDateDefaults.To),
                cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}")
        .Produces<InvoiceListByDateDto>();

        v1.MapGet("/admin/inventory-reports/invoice-list-by-invoice-no/export", async (
            string? txNumberFrom,
            string? txNumberTo,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new ExportInvoiceListByInvoiceNoQuery(
                    txNumberFrom ?? InvoiceListByInvoiceNoDefaults.From,
                    txNumberTo ?? InvoiceListByInvoiceNoDefaults.To),
                cancellationToken);
            return Results.File(result.Content, result.ContentType, result.FileName);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}");

        v1.MapGet("/admin/inventory-reports/invoice-list-by-invoice-no", async (
            string? txNumberFrom,
            string? txNumberTo,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetInvoiceListByInvoiceNoQuery(
                    txNumberFrom ?? InvoiceListByInvoiceNoDefaults.From,
                    txNumberTo ?? InvoiceListByInvoiceNoDefaults.To),
                cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}")
        .Produces<InvoiceListByInvoiceNoDto>();

        v1.MapGet("/admin/inventory-reports/orders-by-date/export", async (
            DateOnly? dateFrom,
            DateOnly? dateTo,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new ExportOrdersByDateQuery(
                    dateFrom ?? OrdersByDateDefaults.From,
                    dateTo ?? OrdersByDateDefaults.To),
                cancellationToken);
            return Results.File(result.Content, result.ContentType, result.FileName);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}");

        v1.MapGet("/admin/inventory-reports/orders-by-date", async (
            DateOnly? dateFrom,
            DateOnly? dateTo,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetOrdersByDateQuery(
                    dateFrom ?? OrdersByDateDefaults.From,
                    dateTo ?? OrdersByDateDefaults.To),
                cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}")
        .Produces<OrdersByDateDto>();

        v1.MapGet("/admin/inventory-reports/orders-by-order-no/export", async (
            string? txNumberFrom,
            string? txNumberTo,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new ExportOrdersByOrderNoQuery(
                    txNumberFrom ?? OrdersByOrderNoDefaults.From,
                    txNumberTo ?? OrdersByOrderNoDefaults.To),
                cancellationToken);
            return Results.File(result.Content, result.ContentType, result.FileName);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}");

        v1.MapGet("/admin/inventory-reports/orders-by-order-no", async (
            string? txNumberFrom,
            string? txNumberTo,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetOrdersByOrderNoQuery(
                    txNumberFrom ?? OrdersByOrderNoDefaults.From,
                    txNumberTo ?? OrdersByOrderNoDefaults.To),
                cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}")
        .Produces<OrdersByOrderNoDto>();

        v1.MapGet("/admin/inventory-reports/outstanding-orders/export", async (
            DateOnly? dateFrom,
            DateOnly? dateTo,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new ExportOutstandingOrdersQuery(
                    dateFrom ?? OutstandingOrdersDefaults.From,
                    dateTo ?? OutstandingOrdersDefaults.To),
                cancellationToken);
            return Results.File(result.Content, result.ContentType, result.FileName);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}");

        v1.MapGet("/admin/inventory-reports/outstanding-orders", async (
            DateOnly? dateFrom,
            DateOnly? dateTo,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetOutstandingOrdersQuery(
                    dateFrom ?? OutstandingOrdersDefaults.From,
                    dateTo ?? OutstandingOrdersDefaults.To),
                cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}")
        .Produces<OutstandingOrdersDto>();

        v1.MapGet("/admin/inventory-reports/receipts/export", async (
            DateOnly? dateFrom,
            DateOnly? dateTo,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new ExportReceiptsReportQuery(
                    dateFrom ?? ReceiptsReportDefaults.From,
                    dateTo ?? ReceiptsReportDefaults.To),
                cancellationToken);
            return Results.File(result.Content, result.ContentType, result.FileName);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}");

        v1.MapGet("/admin/inventory-reports/receipts", async (
            DateOnly? dateFrom,
            DateOnly? dateTo,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetReceiptsReportQuery(
                    dateFrom ?? ReceiptsReportDefaults.From,
                    dateTo ?? ReceiptsReportDefaults.To),
                cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}")
        .Produces<ReceiptsReportDto>();

        v1.MapGet("/admin/inventory-reports/sales-return-journal/export", async (
            DateOnly? dateFrom,
            DateOnly? dateTo,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new ExportSalesReturnJournalQuery(
                    dateFrom ?? SalesReturnJournalDefaults.From,
                    dateTo ?? SalesReturnJournalDefaults.To),
                cancellationToken);
            return Results.File(result.Content, result.ContentType, result.FileName);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}");

        v1.MapGet("/admin/inventory-reports/sales-return-journal", async (
            DateOnly? dateFrom,
            DateOnly? dateTo,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetSalesReturnJournalQuery(
                    dateFrom ?? SalesReturnJournalDefaults.From,
                    dateTo ?? SalesReturnJournalDefaults.To),
                cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}")
        .Produces<SalesReturnJournalDto>();

        v1.MapGet("/admin/inventory-reports/sales-report/export", async (
            DateOnly? dateFrom,
            DateOnly? dateTo,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new ExportSalesReportQuery(
                    dateFrom ?? SalesReportDefaults.From,
                    dateTo ?? SalesReportDefaults.To),
                cancellationToken);
            return Results.File(result.Content, result.ContentType, result.FileName);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}");

        v1.MapGet("/admin/inventory-reports/sales-report", async (
            DateOnly? dateFrom,
            DateOnly? dateTo,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetSalesReportQuery(
                    dateFrom ?? SalesReportDefaults.From,
                    dateTo ?? SalesReportDefaults.To),
                cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}")
        .Produces<SalesReportDto>();

        v1.MapGet("/admin/inventory-reports/wholesales-summary-by-date/export", async (
            DateOnly? dateFrom,
            DateOnly? dateTo,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new ExportWholesalesSummaryByDateQuery(
                    dateFrom ?? WholesalesSummaryByDateDefaults.From,
                    dateTo ?? WholesalesSummaryByDateDefaults.To),
                cancellationToken);
            return Results.File(result.Content, result.ContentType, result.FileName);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}");

        v1.MapGet("/admin/inventory-reports/wholesales-summary-by-date", async (
            DateOnly? dateFrom,
            DateOnly? dateTo,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetWholesalesSummaryByDateQuery(
                    dateFrom ?? WholesalesSummaryByDateDefaults.From,
                    dateTo ?? WholesalesSummaryByDateDefaults.To),
                cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}")
        .Produces<WholesalesSummaryByDateDto>();

        v1.MapGet("/admin/inventory-reports/wholesales-summary-by-no/export", async (
            string? txNumberFrom,
            string? txNumberTo,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new ExportWholesalesSummaryByNoQuery(
                    txNumberFrom ?? WholesalesSummaryByNoDefaults.From,
                    txNumberTo ?? WholesalesSummaryByNoDefaults.To),
                cancellationToken);
            return Results.File(result.Content, result.ContentType, result.FileName);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}");

        v1.MapGet("/admin/inventory-reports/wholesales-summary-by-no", async (
            string? txNumberFrom,
            string? txNumberTo,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetWholesalesSummaryByNoQuery(
                    txNumberFrom ?? WholesalesSummaryByNoDefaults.From,
                    txNumberTo ?? WholesalesSummaryByNoDefaults.To),
                cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}")
        .Produces<WholesalesSummaryByNoDto>();

        v1.MapGet("/admin/inventory-reports/olap-sales-by-cost", async (
            DateOnly? dateFrom,
            DateOnly? dateTo,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetOlapSalesByCostQuery(
                    dateFrom ?? OlapSalesByCostDefaults.From,
                    dateTo ?? OlapSalesByCostDefaults.To),
                cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}")
        .Produces<OlapSalesByCostDto>();

        v1.MapGet("/admin/inventory-reports/olap-sales-by-lsp", async (
            DateOnly? dateFrom,
            DateOnly? dateTo,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetOlapSalesByLspQuery(
                    dateFrom ?? OlapSalesByLspDefaults.From,
                    dateTo ?? OlapSalesByLspDefaults.To),
                cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}")
        .Produces<OlapSalesByLspDto>();

        v1.MapGet("/admin/inventory-reports/olap-order-in-progress", async (
            DateOnly? dateFrom,
            DateOnly? dateTo,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetOlapOrderInProgressQuery(
                    dateFrom ?? OlapOrderInProgressDefaults.From,
                    dateTo ?? OlapOrderInProgressDefaults.To),
                cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}")
        .Produces<OlapOrderInProgressDto>();

        v1.MapGet("/admin/inventory-reports/short/export", async (
            string? department,
            string? @class,
            string? category,
            bool? excludeZero,
            string? lastReceivedBefore,
            string? sortBy,
            string? sortDirection,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new ExportInventoryShortQuery(
                    department, @class, category, excludeZero ?? false,
                    lastReceivedBefore, sortBy, sortDirection), cancellationToken);
            return Results.File(result.Content, result.ContentType, result.FileName);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryAdjust}");

        v1.MapGet("/admin/inventory-reports/short", async (
            string? department,
            string? @class,
            string? category,
            bool? excludeZero,
            string? lastReceivedBefore,
            int? page,
            int? pageSize,
            string? sortBy,
            string? sortDirection,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetInventoryShortQuery(
                    department, @class, category, excludeZero ?? false, lastReceivedBefore,
                    page ?? 1, pageSize ?? 50, sortBy, sortDirection), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryAdjust}")
        .Produces<InventoryShortPageDto>();

        v1.MapGet("/admin/inventory-reports/lsp/export", async (
            string? department,
            string? @class,
            string? category,
            bool? excludeZero,
            string? lastReceivedBefore,
            string? sortBy,
            string? sortDirection,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new ExportInventoryLspQuery(
                    department, @class, category, excludeZero ?? false,
                    lastReceivedBefore, sortBy, sortDirection), cancellationToken);
            return Results.File(result.Content, result.ContentType, result.FileName);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryAdjust}");

        v1.MapGet("/admin/inventory-reports/lsp", async (
            string? department,
            string? @class,
            string? category,
            bool? excludeZero,
            string? lastReceivedBefore,
            int? page,
            int? pageSize,
            string? sortBy,
            string? sortDirection,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetInventoryLspQuery(
                    department, @class, category, excludeZero ?? false, lastReceivedBefore,
                    page ?? 1, pageSize ?? 50, sortBy, sortDirection), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryAdjust}")
        .Produces<InventoryLspPageDto>();

        v1.MapGet("/admin/inventory-reports/ledger/export", async (
            string? department,
            string? @class,
            string? category,
            bool? excludeZero,
            string? lastReceivedBefore,
            string? sortBy,
            string? sortDirection,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new ExportInventoryLedgerQuery(
                    department, @class, category, excludeZero ?? false,
                    lastReceivedBefore, sortBy, sortDirection), cancellationToken);
            return Results.File(result.Content, result.ContentType, result.FileName);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryAdjust}");

        v1.MapGet("/admin/inventory-reports/ledger/export-excel", async (
            string? department,
            string? @class,
            string? category,
            bool? excludeZero,
            string? lastReceivedBefore,
            string? sortBy,
            string? sortDirection,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new ExportInventoryLedgerExcelQuery(
                    department, @class, category, excludeZero ?? false,
                    lastReceivedBefore, sortBy, sortDirection), cancellationToken);
            return Results.File(result.Content, result.ContentType, result.FileName);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryAdjust}");

        v1.MapGet("/admin/inventory-reports/ledger/{sku}/lines", async (
            string sku,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetInventoryLedgerLinesQuery(sku), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryAdjust}")
        .Produces<InventoryLedgerDetailDto>();

        v1.MapGet("/admin/inventory-reports/ledger/preview", async (
            string? department,
            string? @class,
            string? category,
            bool? excludeZero,
            string? lastReceivedBefore,
            string? sortBy,
            string? sortDirection,
            IRequestDispatcher dispatcher,
            HttpContext http,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new ExportInventoryLedgerQuery(
                    department, @class, category, excludeZero ?? false,
                    lastReceivedBefore, sortBy, sortDirection), cancellationToken);
            // Serving the PDF inline over HTTP lets the viewer's Save button
            // default to the descriptive report name instead of a blob UUID.
            http.Response.Headers.ContentDisposition = $"inline; filename=\"{result.FileName}\"";
            return Results.File(result.Content, result.ContentType, enableRangeProcessing: true);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryAdjust}");

        v1.MapGet("/admin/inventory-reports/ledger", async (
            string? department,
            string? @class,
            string? category,
            bool? excludeZero,
            string? lastReceivedBefore,
            int? page,
            int? pageSize,
            string? sortBy,
            string? sortDirection,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetInventoryLedgerQuery(
                    department, @class, category, excludeZero ?? false, lastReceivedBefore,
                    page ?? 1, pageSize ?? 50, sortBy, sortDirection), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryAdjust}")
        .Produces<InventoryLedgerPageDto>();

        v1.MapGet("/admin/reports/employees", async (
            string? search,
            int? page,
            int? pageSize,
            string? sortBy,
            string? sortDirection,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetEmployeeReportQuery(
                    search, page ?? 1, pageSize ?? 50, sortBy, sortDirection), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.MasterDataMaintain}")
        .Produces<EmployeeReportPageDto>();

        v1.MapGet("/admin/reports/employees/export", async (
            string? search,
            string? sortBy,
            string? sortDirection,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new ExportEmployeeReportQuery(search, sortBy, sortDirection), cancellationToken);
            return Results.File(result.Content, result.ContentType, result.FileName);
        })
        .RequireAuthorization($"perm:{PermissionNames.MasterDataMaintain}");

        v1.MapPost("/admin/reference/{kind}", async (
            ReferenceKind kind,
            ReferenceMutationRequest request,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new CreateReferenceCommand(request.ToMutation(kind), request.Reason), cancellationToken);
            return Results.Created($"/api/v1/admin/reference/{kind}/{result.Key}", result);
        })
        .RequireAuthorization($"perm:{PermissionNames.MasterDataMaintain}")
        .Produces<ReferenceItemDto>(StatusCodes.Status201Created);

        v1.MapPut("/admin/reference/{kind}", async (
            ReferenceKind kind,
            ReferenceMutationRequest request,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new UpdateReferenceCommand(request.ToMutation(kind), request.Reason), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.MasterDataMaintain}")
        .Produces<ReferenceItemDto>();

        v1.MapPost("/admin/reference/{kind}/retire", async (
            ReferenceKind kind,
            RetireReferenceRequest request,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new RetireReferenceCommand(kind, request.Key, request.Reason, request.ConfirmReferenced),
                cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.MasterDataMaintain}")
        .Produces<ReferenceItemDto>();

        v1.MapPost("/admin/reference/{kind}/unretire", async (
            ReferenceKind kind,
            UnretireReferenceRequest request,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new UnretireReferenceCommand(kind, request.Key, request.Reason), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.MasterDataMaintain}")
        .Produces<ReferenceItemDto>();

        v1.MapGet("/admin/roles", async (IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new GetRolesQuery(), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.MasterDataMaintain}")
        .Produces<RoleCatalogueDto>();

        v1.MapGet("/admin/permissions", async (IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new GetPermissionsQuery(), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.MasterDataMaintain}")
        .Produces<PermissionCatalogueDto>();

        v1.MapGet("/admin/security/menu-access/{subjectType}/{subjectKey}", async (
            string subjectType,
            string subjectKey,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetMenuAccessPolicyQuery(subjectType, subjectKey), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.MasterDataMaintain}")
        .Produces<MenuAccessPolicyDto>()
        .ExcludeFromDescription();

        v1.MapPut("/admin/security/menu-access/{subjectType}/{subjectKey}", async (
            string subjectType,
            string subjectKey,
            MenuAccessPolicyRequest request,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new SaveMenuAccessPolicyCommand(
                    subjectType, subjectKey, request.Values), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.MasterDataMaintain}")
        .Produces<MenuAccessPolicyDto>()
        .ExcludeFromDescription();

        v1.MapDelete("/admin/security/menu-access/{subjectType}/{subjectKey}", async (
            string subjectType,
            string subjectKey,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            await dispatcher.DispatchAsync(
                new DeleteMenuAccessPolicyCommand(subjectType, subjectKey), cancellationToken);
            return Results.NoContent();
        })
        .RequireAuthorization($"perm:{PermissionNames.MasterDataMaintain}")
        .Produces(StatusCodes.Status204NoContent)
        .ExcludeFromDescription();

        v1.MapGet("/admin/staff", async (
            string? cursor,
            int? pageSize,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new ListStaffQuery(cursor, pageSize ?? 50), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.MasterDataMaintain}")
        .Produces<PagedResult<StaffAccountDto>>();

        v1.MapGet("/admin/staff/directory", async (
            string? search,
            string? cursor,
            int? pageSize,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new xOpti.Application.Identity.Staff.ListLegacyStaffQuery(search, cursor, pageSize ?? 50),
                cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.MasterDataMaintain}")
        .Produces<PagedResult<xOpti.Application.Identity.Staff.LegacyStaffDto>>();

        v1.MapGet("/admin/staff/options", async (
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new xOpti.Application.Identity.Staff.GetStaffFormOptionsQuery(), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.MasterDataMaintain}")
        .Produces<xOpti.Application.Identity.Staff.StaffFormOptionsDto>();

        v1.MapGet("/admin/staff/legacy/{code}", async (
            string code,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new xOpti.Application.Identity.Staff.GetLegacyStaffQuery(code), cancellationToken);
            return result is null ? Results.NotFound() : Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.MasterDataMaintain}")
        .Produces<xOpti.Application.Identity.Staff.LegacyStaffDetailsDto>();

        v1.MapPost("/admin/staff/legacy", async (
            CreateLegacyStaffRequest request,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var update = new xOpti.Application.Identity.Staff.LegacyStaffUpdate(
                request.Code, request.FullName, request.FirstName, request.Initial, request.LastName,
                request.JobTitle, request.JobNature, request.SecurityLevel, request.Password,
                request.DateHired, request.DateLeaved,
                request.SalaryBasic, request.SalaryPer, request.SalaryPayPeriod,
                request.CommissionRate, request.CommissionBonus, request.CommissionGeneral,
                request.Sin, request.Sex, request.MaritalStatus, request.Birthday,
                request.HomeAddress, request.HomeCity, request.HomeProvince, request.HomePostalCode,
                request.HomeCountry, request.HomePhone, request.HomeFax);
            var result = await dispatcher.DispatchAsync(
                new xOpti.Application.Identity.Staff.CreateLegacyStaffCommand(update, request.Reason),
                cancellationToken);
            return Results.Created($"/api/v1/admin/staff/legacy/{result.Code}", result);
        })
        .RequireAuthorization($"perm:{PermissionNames.MasterDataMaintain}")
        .Produces<xOpti.Application.Identity.Staff.LegacyStaffDetailsDto>(StatusCodes.Status201Created);

        v1.MapPut("/admin/staff/legacy/{code}", async (
            string code,
            UpdateLegacyStaffRequest request,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var update = new xOpti.Application.Identity.Staff.LegacyStaffUpdate(
                code, request.FullName, request.FirstName, request.Initial, request.LastName,
                request.JobTitle, request.JobNature, request.SecurityLevel, request.Password,
                request.DateHired, request.DateLeaved,
                request.SalaryBasic, request.SalaryPer, request.SalaryPayPeriod,
                request.CommissionRate, request.CommissionBonus, request.CommissionGeneral,
                request.Sin, request.Sex, request.MaritalStatus, request.Birthday,
                request.HomeAddress, request.HomeCity, request.HomeProvince, request.HomePostalCode,
                request.HomeCountry, request.HomePhone, request.HomeFax);
            var result = await dispatcher.DispatchAsync(
                new xOpti.Application.Identity.Staff.UpdateLegacyStaffCommand(update, request.Reason),
                cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.MasterDataMaintain}")
        .Produces<xOpti.Application.Identity.Staff.LegacyStaffDetailsDto>();

        v1.MapGet("/inventory/{sku}", async (
            string sku,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new GetInventorySummaryQuery(sku), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryAdjust}");

        v1.MapPatch("/branches/{branchCode}", async (
            string branchCode,
            RenameBranchRequest request,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new UpdateBranchNameCommand(branchCode, request.Name, request.ExpectedCurrentName), cancellationToken);
            return Results.Json(result);
        })
        .Produces<BranchDto>();

        v1.MapGet("/purchasing/documents/{txNumber}", async (
            string txNumber, IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new GetSupplierDocumentQuery(txNumber), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryReceive}")
        .Produces<SupplierDocumentDto>();

        v1.MapGet("/purchasing/suppliers/{code}/activity", async (
            string code, DateOnly from, DateOnly to, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new GetSupplierActivityQuery(code, from, to), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryReceive}")
        .Produces<SupplierActivityDto>();

        v1.MapGet("/wholesale/invoices/{txNumber}/packing-list", async (
            string txNumber, bool? includePrices, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new GetWholesalePackingListQuery(
                txNumber, includePrices ?? false), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.WholesaleInvoicePost}")
        .Produces<WholesalePackingListDto>();

        v1.MapPost("/wholesale/invoices/{txNumber}/packing-list/prints", async (
            string txNumber, WholesalePackingListPrintRequest request,
            IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new PrintWholesalePackingListCommand(
                txNumber, request.IncludePrices, request.Reprint, request.TerminalCode,
                request.Reason), cancellationToken);
            return Results.File(result.Content, result.ContentType, result.FileName);
        })
        .RequireAuthorization($"perm:{PermissionNames.WholesaleInvoicePost}");

        v1.MapGet("/wholesale/invoices/{txNumber}/packing-list/preview", async (
            string txNumber, bool? includePrices, bool? reprint,
            IRequestDispatcher dispatcher, HttpContext http, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new PrintWholesalePackingListCommand(
                txNumber, includePrices ?? false, reprint ?? false, null, "packing list preview"),
                cancellationToken);
            http.Response.Headers.ContentDisposition = $"inline; filename=\"{result.FileName}\"";
            return Results.File(result.Content, result.ContentType, enableRangeProcessing: true);
        })
        .RequireAuthorization($"perm:{PermissionNames.WholesaleInvoicePost}");

        v1.MapGet("/wholesale/customers/{customerId:int}/balance", async (
            int customerId, IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetWholesaleBalanceQuery(customerId), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.WholesaleInvoicePost}")
        .Produces<WholesaleBalanceDto>();

        v1.MapGet("/wholesale/customers/{customerId:int}/statement", async (
            int customerId, DateOnly from, DateOnly to, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetWholesaleStatementQuery(customerId, from, to), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}")
        .Produces<WholesaleStatementDto>();

        v1.MapGet("/wholesale/customers/{customerId:int}/statement/render", async (
            int customerId, DateOnly from, DateOnly to, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetWholesaleStatementRenderQuery(customerId, from, to), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}")
        .Produces<WholesaleStatementRenderDto>();

        v1.MapPost("/wholesale/customers/{customerId:int}/statement/prints", async (
            int customerId, WholesaleStatementPrintRequest request,
            IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new PrintWholesaleStatementCommand(
                customerId, request.From, request.To, request.Reprint,
                request.TerminalCode, request.Reason), cancellationToken);
            return Results.File(result.Content, result.ContentType, result.FileName);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}");

        v1.MapGet("/wholesale/invoices/{txNumber}/returnable", async (
            string txNumber, IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetWholesaleReturnableQuery(txNumber), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.WholesaleInvoicePost}")
        .Produces<WholesaleReturnableInvoiceDto>();

        v1.MapGet("/wholesale/returns/recent", async (
            int? limit, IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetRecentWholesaleReturnsQuery(limit ?? 5), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.WholesaleInvoicePost}")
        .Produces<IReadOnlyList<RecentWholesaleReturnDto>>();

        v1.MapGet("/wholesale/returns/{txNumber}/render", async (
            string txNumber, IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetWholesaleReturnRenderQuery(txNumber), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.WholesaleInvoicePost}")
        .Produces<WholesaleReturnRenderDto>();

        v1.MapPost("/wholesale/returns/{txNumber}/prints", async (
            string txNumber, WholesaleReturnPrintRequest request,
            IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new PrintWholesaleReturnCommand(
                txNumber, request.Reprint, request.TerminalCode, request.Reason),
                cancellationToken);
            return Results.File(result.Content, result.ContentType, result.FileName);
        })
        .RequireAuthorization($"perm:{PermissionNames.WholesaleInvoicePost}");

        v1.MapGet("/wholesale/returns/{txNumber}/preview", async (
            string txNumber, bool? reprint, IRequestDispatcher dispatcher,
            HttpContext http, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new PrintWholesaleReturnCommand(
                txNumber, reprint ?? false, null, "wholesale return preview"), cancellationToken);
            http.Response.Headers.ContentDisposition = $"inline; filename=\"{result.FileName}\"";
            return Results.File(result.Content, result.ContentType, enableRangeProcessing: true);
        })
        .RequireAuthorization($"perm:{PermissionNames.WholesaleInvoicePost}");

        v1.MapGet("/wholesale/returns", async (
            int? customerId, string? status, string? cursor, int? pageSize,
            IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new ListWholesaleReturnsQuery(
                customerId, status, cursor, pageSize ?? 25), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.WholesaleInvoicePost}")
        .Produces<PagedResult<WholesaleReturnDto>>();

        v1.MapGet("/wholesale/returns/{txNumber}", async (
            string txNumber, IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetWholesaleReturnQuery(txNumber), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.WholesaleInvoicePost}")
        .Produces<WholesaleReturnDto>();

        v1.MapPost("/wholesale/returns", async (
            HttpContext http, WholesaleReturnWriteRequest request,
            IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var key = http.Request.Headers["Idempotency-Key"].FirstOrDefault();
            var result = await dispatcher.DispatchAsync(new CreateWholesaleReturnCommand(
                request.OriginalInvoiceNumber, request.StaffCode, request.Lines,
                request.Tenders, request.Reason, key,
                request.ReturnedOn, request.SupplierCode, request.RefNumber,
                request.Particulars, request.Freight ?? 0, request.ManualEntry), cancellationToken);
            return Results.Created($"/api/v1/wholesale/returns/{result.TxNumber}", result);
        })
        .RequireAuthorization($"perm:{PermissionNames.WholesaleInvoicePost}")
        .AddEndpointFilter<IdempotencyKeyFilter>()
        .Produces<WholesaleReturnDto>(StatusCodes.Status201Created);

        v1.MapPut("/wholesale/returns/{txNumber}", async (
            string txNumber, WholesaleReturnWriteRequest request,
            IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new UpdateWholesaleReturnCommand(
                txNumber, request.OriginalInvoiceNumber, request.StaffCode, request.Lines,
                request.Tenders, request.Reason,
                request.RefNumber, request.Particulars, request.Freight ?? 0,
                request.ManualEntry, request.SupplierCode, request.ReturnedOn), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.WholesaleInvoicePost}")
        .Produces<WholesaleReturnDto>();

        v1.MapPost("/wholesale/returns/{txNumber}/post", async (
            string txNumber, HttpContext http, WholesaleReturnPostRequest request,
            IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var key = http.Request.Headers["Idempotency-Key"].FirstOrDefault();
            var result = await dispatcher.DispatchAsync(new PostWholesaleReturnCommand(
                txNumber, request.Tenders, request.Reason, key), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.WholesaleInvoicePost}")
        .AddEndpointFilter<IdempotencyKeyFilter>()
        .Produces<WholesaleReturnDto>();

        v1.MapGet("/wholesale/invoices", async (
            int? customerId, string? status, string? cursor, int? pageSize,
            IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new ListWholesaleInvoicesQuery(
                customerId, status, cursor, pageSize ?? 25), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.WholesaleInvoicePost}")
        .Produces<PagedResult<WholesaleInvoiceDto>>();

        v1.MapGet("/wholesale/invoices/recent", async (
            int? limit, IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetRecentWholesaleInvoicesQuery(limit ?? 5), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.WholesaleInvoicePost}")
        .Produces<IReadOnlyList<RecentWholesaleInvoiceDto>>();

        v1.MapGet("/wholesale/tax-rates", async (
            IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetWholesaleTaxRatesQuery(), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.WholesaleInvoicePost}")
        .Produces<WholesaleTaxRatesDto>();

        v1.MapGet("/wholesale/invoices/{txNumber}", async (
            string txNumber, IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetWholesaleInvoiceQuery(txNumber), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.WholesaleInvoicePost}")
        .Produces<WholesaleInvoiceDto>();

        v1.MapPost("/wholesale/invoices", async (
            HttpContext http, WholesaleInvoiceWriteRequest request,
            IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var key = http.Request.Headers["Idempotency-Key"].FirstOrDefault();
            var result = await dispatcher.DispatchAsync(new CreateWholesaleInvoiceCommand(
                request.CustomerId, request.StaffCode, request.Lines, request.Tenders,
                request.Shipping, request.Reason, key,
                request.SoldOn, request.RefNumber, request.Particulars,
                request.Freight ?? 0, request.SupplierCode), cancellationToken);
            return Results.Created($"/api/v1/wholesale/invoices/{result.TxNumber}", result);
        })
        .RequireAuthorization($"perm:{PermissionNames.WholesaleInvoicePost}")
        .AddEndpointFilter<IdempotencyKeyFilter>()
        .Produces<WholesaleInvoiceDto>(StatusCodes.Status201Created);

        v1.MapGet("/wholesale/invoices/{txNumber}/backorders", async (
            string txNumber, IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetWholesaleBackordersQuery(txNumber), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.WholesaleInvoicePost}")
        .Produces<IReadOnlyList<WholesaleBackorderDto>>();

        v1.MapGet("/wholesale/invoices/{txNumber}/render", async (
            string txNumber, IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetWholesaleInvoiceRenderQuery(txNumber), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.WholesaleInvoicePost}")
        .Produces<WholesaleInvoiceRenderDto>();

        v1.MapPost("/wholesale/invoices/{txNumber}/prints", async (
            string txNumber, WholesaleInvoicePrintRequest request,
            IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new PrintWholesaleInvoiceCommand(
                txNumber, request.Reprint, request.TerminalCode, request.Reason),
                cancellationToken);
            return Results.File(result.Content, result.ContentType, result.FileName);
        })
        .RequireAuthorization($"perm:{PermissionNames.WholesaleInvoicePost}");

        v1.MapGet("/wholesale/invoices/{txNumber}/preview", async (
            string txNumber, bool? reprint, IRequestDispatcher dispatcher,
            HttpContext http, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new PrintWholesaleInvoiceCommand(
                    txNumber, reprint ?? false, null, "wholesale invoice preview"),
                cancellationToken);
            http.Response.Headers.ContentDisposition =
                $"inline; filename=\"{result.FileName}\"";
            return Results.File(result.Content, result.ContentType, enableRangeProcessing: true);
        })
        .RequireAuthorization($"perm:{PermissionNames.WholesaleInvoicePost}");

        v1.MapPost("/wholesale/invoices/{txNumber}/post", async (
            string txNumber, HttpContext http, WholesaleInvoicePostRequest request,
            IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var key = http.Request.Headers["Idempotency-Key"].FirstOrDefault();
            var result = await dispatcher.DispatchAsync(new PostWholesaleInvoiceCommand(
                txNumber, request.Tenders, request.Reason, key), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.WholesaleInvoicePost}")
        .AddEndpointFilter<IdempotencyKeyFilter>()
        .Produces<WholesaleInvoiceDto>();

        v1.MapPut("/wholesale/invoices/{txNumber}", async (
            string txNumber, WholesaleInvoiceWriteRequest request,
            IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new UpdateWholesaleInvoiceCommand(
                txNumber, request.CustomerId, request.StaffCode, request.Lines,
                request.Tenders, request.Shipping, request.Reason,
                request.RefNumber, request.Particulars, request.Freight ?? 0,
                request.SupplierCode), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.WholesaleInvoicePost}")
        .Produces<WholesaleInvoiceDto>();

        v1.MapGet("/wholesale/price-lists", async (
            IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new ListWholesalePriceListsQuery(), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.WholesaleInvoicePost}")
        .Produces<IReadOnlyList<WholesalePriceListDto>>();

        v1.MapPost("/wholesale/price-lists", async (
            PublishWholesalePriceListRequest request, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new PublishWholesalePriceListCommand(request.Input, request.Reason),
                cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.MasterDataMaintain}")
        .Produces<WholesalePriceListDto>();

        v1.MapPost("/wholesale/price-lists/import-legacy", async (
            ReasonRequest request, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new ImportLegacyWholesalePricesCommand(request.Reason), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.MasterDataMaintain}")
        .Produces<int>();

        v1.MapGet("/wholesale/customers/{customerId:int}/price", async (
            int customerId, string sku, decimal? unitPrice, string? overrideReason,
            IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new GetWholesalePriceQuoteQuery(
                customerId, sku, unitPrice, overrideReason), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.WholesaleInvoicePost}")
        .Produces<WholesalePriceQuoteDto>();

        v1.MapGet("/wholesale/documents/{txNumber}/lines", async (
            string txNumber, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetWholesaleDocumentLinesQuery(txNumber), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.WholesaleInvoicePost}")
        .Produces<IReadOnlyList<WholesaleDocumentLineDto>>();

        v1.MapPost("/reports/refresh", async (
            ReasonRequest request, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new RefreshReportingReadModelsCommand(request.Reason), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}")
        .Produces<bool>();

        v1.MapGet("/reports", async (
            IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new ListReportsQuery(), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}")
        .Produces<IReadOnlyList<ReportCatalogueDto>>();

        v1.MapGet("/reports/{reportId}", async (
            string reportId, IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetReportMetadataQuery(reportId), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}")
        .Produces<ReportCatalogueDto>();

        v1.MapPost("/reports/{reportId}/preview", async (
            string reportId, ReportParameterRequest request, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new PreviewReportQuery(
                reportId, request.Parameters), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}")
        .Produces<ReportPreviewDto>();

        v1.MapPost("/reports/{reportId}/print", async (
            string reportId, ReportPrintRequest request, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new GenerateReportCommand(
                reportId, request.Parameters, request.Duplicate, request.TerminalCode,
                request.Reason), cancellationToken);
            return Results.File(result.Content, result.ContentType, result.FileName);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}");

        v1.MapPost("/special-reports/bar-code-tag/print", async (
            BarCodeTagPrintRequest request,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new PrintBarCodeTagsCommand(
                request.FromNumber, request.ToNumber, request.Duplicate, request.Reason ?? "bar code tag print"),
                cancellationToken);
            return Results.File(result.Content, result.ContentType, result.FileName);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}");

        v1.MapGet("/special-reports/bar-code-tag/preview", async (
            string fromNumber,
            string toNumber,
            IRequestDispatcher dispatcher,
            HttpContext http,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new PrintBarCodeTagsCommand(
                fromNumber, toNumber, false, "bar code tag preview"), cancellationToken);
            // Chromium names a PDF opened from a blob: URL with the blob UUID.
            // Serving the same report inline over HTTP lets the viewer's Save
            // button default to the descriptive report name instead.
            http.Response.Headers.ContentDisposition = $"inline; filename=\"{result.FileName}\"";
            return Results.File(result.Content, result.ContentType, enableRangeProcessing: true);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}");

        v1.MapPost("/special-reports/claim-receipt/print", async (
            ClaimReceiptReportPrintRequest request,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new PrintClaimReceiptReportCommand(
                request.OrderInvoiceNumber, request.Reason ?? "claim receipt print"),
                cancellationToken);
            return Results.File(result.Content, result.ContentType, result.FileName);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}");

        v1.MapGet("/special-reports/claim-receipt/preview", async (
            string orderInvoiceNumber,
            IRequestDispatcher dispatcher,
            HttpContext http,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new PrintClaimReceiptReportCommand(
                orderInvoiceNumber, "claim receipt preview"), cancellationToken);
            http.Response.Headers.ContentDisposition = $"inline; filename=\"{result.FileName}\"";
            return Results.File(result.Content, result.ContentType, enableRangeProcessing: true);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}");

        v1.MapPost("/special-reports/invoice/print", async (
            InvoiceReportPrintRequest request,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new PrintInvoiceReportCommand(
                request.InvoiceNumber, request.Reason ?? "invoice print"), cancellationToken);
            return Results.File(result.Content, result.ContentType, result.FileName);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}");

        v1.MapGet("/special-reports/invoice/preview", async (
            string invoiceNumber,
            IRequestDispatcher dispatcher,
            HttpContext http,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new PrintInvoiceReportCommand(
                invoiceNumber, "invoice preview"), cancellationToken);
            http.Response.Headers.ContentDisposition = $"inline; filename=\"{result.FileName}\"";
            return Results.File(result.Content, result.ContentType, enableRangeProcessing: true);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}");

        v1.MapPost("/special-reports/order/print", async (
            OrderReportPrintRequest request,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new PrintOrderReportCommand(
                request.OrderNumber, request.Reason ?? "order print"), cancellationToken);
            return Results.File(result.Content, result.ContentType, result.FileName);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}");

        v1.MapGet("/special-reports/order/preview", async (
            string orderNumber,
            IRequestDispatcher dispatcher,
            HttpContext http,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new PrintOrderReportCommand(
                orderNumber, "order preview"), cancellationToken);
            http.Response.Headers.ContentDisposition = $"inline; filename=\"{result.FileName}\"";
            return Results.File(result.Content, result.ContentType, enableRangeProcessing: true);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}");

        v1.MapGet("/special-reports/prescription/customers", async (
            string? phone, string? fullName, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new SearchPrescriptionCustomersQuery(phone, fullName), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}");

        v1.MapPost("/special-reports/prescription/print", async (
            PrintPrescriptionReportRequest request,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new PrintPrescriptionReportCommand(
                request.CustomerId, request.Reason ?? "prescription print"), cancellationToken);
            return Results.File(result.Content, result.ContentType, result.FileName);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}");

        v1.MapGet("/special-reports/prescription/preview", async (
            int customerId,
            IRequestDispatcher dispatcher,
            HttpContext http,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new PrintPrescriptionReportCommand(
                customerId, "prescription preview"), cancellationToken);
            http.Response.Headers.ContentDisposition = $"inline; filename=\"{result.FileName}\"";
            return Results.File(result.Content, result.ContentType, enableRangeProcessing: true);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}");

        v1.MapPost("/special-reports/prescription-by-tx/print", async (
            PrintPrescriptionByTxRequest request,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new PrintPrescriptionByTxCommand(
                request.ReferenceNumber, request.Reason ?? "prescription print"), cancellationToken);
            return Results.File(result.Content, result.ContentType, result.FileName);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}");

        v1.MapGet("/special-reports/prescription-by-tx/preview", async (
            string referenceNumber,
            IRequestDispatcher dispatcher,
            HttpContext http,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new PrintPrescriptionByTxCommand(
                referenceNumber, "prescription preview"), cancellationToken);
            http.Response.Headers.ContentDisposition = $"inline; filename=\"{result.FileName}\"";
            return Results.File(result.Content, result.ContentType, enableRangeProcessing: true);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}");

        v1.MapPost("/special-reports/stock-adjustment/print", async (
            StockAdjustmentPrintRequest request,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new PrintStockAdjustmentCommand(
                request.TransactionNumber, request.Reason ?? "stock adjustment print"), cancellationToken);
            return Results.File(result.Content, result.ContentType, result.FileName);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}");

        v1.MapGet("/special-reports/stock-adjustment/preview", async (
            string txNumber,
            IRequestDispatcher dispatcher,
            HttpContext http,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new PrintStockAdjustmentCommand(
                txNumber, "stock adjustment preview"), cancellationToken);
            http.Response.Headers.ContentDisposition = $"inline; filename=\"{result.FileName}\"";
            return Results.File(result.Content, result.ContentType, enableRangeProcessing: true);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}");

        v1.MapPost("/special-reports/stock-received/print", async (
            StockReceivedPrintRequest request,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new PrintStockReceivedCommand(
                request.TransactionNumber, request.Reason ?? "stock received print"), cancellationToken);
            return Results.File(result.Content, result.ContentType, result.FileName);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}");

        v1.MapGet("/special-reports/stock-received/preview", async (
            string txNumber,
            IRequestDispatcher dispatcher,
            HttpContext http,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new PrintStockReceivedCommand(
                txNumber, "stock received preview"), cancellationToken);
            http.Response.Headers.ContentDisposition = $"inline; filename=\"{result.FileName}\"";
            return Results.File(result.Content, result.ContentType, enableRangeProcessing: true);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}");

        v1.MapPost("/special-reports/stock-rejected/print", async (
            StockRejectedPrintRequest request,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new PrintStockRejectedCommand(
                request.TransactionNumber, request.Reason ?? "stock rejected print"), cancellationToken);
            return Results.File(result.Content, result.ContentType, result.FileName);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}");

        v1.MapGet("/special-reports/stock-rejected/preview", async (
            string txNumber,
            IRequestDispatcher dispatcher,
            HttpContext http,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new PrintStockRejectedCommand(
                txNumber, "stock rejected preview"), cancellationToken);
            http.Response.Headers.ContentDisposition = $"inline; filename=\"{result.FileName}\"";
            return Results.File(result.Content, result.ContentType, enableRangeProcessing: true);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}");

        v1.MapPost("/reports/{reportId}/export", async (
            string reportId, ReportExportRequest request, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new ExportReportCommand(
                reportId, request.Parameters, request.Reason), cancellationToken);
            return Results.File(result.Content, result.ContentType, result.FileName);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}");

        v1.MapGet("/analytics/views", async (
            IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new ListAnalyticsViewsQuery(), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}")
        .Produces<IReadOnlyList<AnalyticsViewDefinition>>();

        v1.MapGet("/analytics/views/{viewKey}", async (
            string viewKey, string? from, string? to, string? branch, string? staff,
            string? department, string? classCode, string? category,
            IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new GetAnalyticsFeedQuery(
                viewKey, from, to, branch, staff, department, classCode, category),
                cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}")
        .Produces<AnalyticsFeedDto>();

        v1.MapGet("/analytics/views/{viewKey}/export", async (
            string viewKey, string? from, string? to, string? branch, string? staff,
            string? department, string? classCode, string? category, string? reason,
            IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new ExportAnalyticsFeedQuery(
                viewKey, from, to, branch, staff, department, classCode, category,
                reason ?? "analytics export"), cancellationToken);
            return Results.File(result.Content, result.ContentType, result.FileName);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}");

        v1.MapGet("/analytics/saved", async (
            IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new ListSavedAnalyticsViewsQuery(), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}")
        .Produces<IReadOnlyList<AnalyticsViewDto>>();

        v1.MapGet("/analytics/saved/{id:long}", async (
            long id, IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetSavedAnalyticsViewQuery(id), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}")
        .Produces<AnalyticsViewDto>();

        v1.MapPost("/analytics/saved", async (
            SaveAnalyticsViewRequest request, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new SaveAnalyticsViewCommand(
                request.ViewKey, request.Name, request.IsShared, request.ConfigJson,
                request.Reason), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}")
        .Produces<AnalyticsViewDto>();

        v1.MapDelete("/analytics/saved/{id:long}", async (
            long id, string? reason, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new DeleteAnalyticsViewCommand(
                id, reason ?? "delete saved view"), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}")
        .Produces<bool>();

        v1.MapGet("/wholesale/accounts/{customerId:int}", async (
            int customerId, IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetWholesaleAccountQuery(customerId), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.WholesaleInvoicePost}")
        .Produces<WholesaleAccountDto>();

        v1.MapPut("/wholesale/accounts/{customerId:int}", async (
            int customerId, WholesaleAccountWriteRequest request,
            IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new SaveWholesaleAccountCommand(
                customerId, request.Input, request.Reason), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.MasterDataMaintain}")
        .Produces<WholesaleAccountDto>();

        v1.MapGet("/claims/plans", async (
            bool? currentOnly, IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new ListInsurancePlansQuery(currentOnly ?? true), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}")
        .Produces<IReadOnlyList<PlanDto>>();

        v1.MapPost("/claims/plans", async (
            CreateInsurancePlanRequest request, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new CreateInsurancePlanCommand(
                new CreatePlanInput(request.PlanCode, request.Name, request.PayerName,
                    request.Rules), request.Reason), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}")
        .Produces<PlanDto>();

        v1.MapGet("/claims/members", async (
            int customerId, IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetInsuranceMembersQuery(customerId), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}")
        .Produces<IReadOnlyList<MemberDto>>();

        v1.MapPost("/claims/members", async (
            AssignInsuranceMemberRequest request, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new AssignInsuranceMemberCommand(
                request.CustomerId, request.PlanId, request.MemberNumber, request.GroupNumber,
                request.EffectiveFrom, request.EffectiveTo, request.EligibilityNote,
                request.Reason), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}")
        .Produces<MemberDto>();

        v1.MapPost("/claims", async (
            CreateClaimRequest request, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new CreateClaimCommand(
                new CreateClaimInput(request.InvoiceTxNumber, request.MemberId,
                    request.InvoiceRowNumbers), request.Reason), cancellationToken);
            return Results.Created($"/api/v1/claims/{result.Id}", result);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}")
        .Produces<ClaimDto>(StatusCodes.Status201Created);

        v1.MapGet("/claims", async (
            string? invoiceTxNumber, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new ListClaimsQuery(invoiceTxNumber), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}")
        .Produces<IReadOnlyList<ClaimDto>>();

        v1.MapGet("/claims/reconciliation", async (
            IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetClaimReconciliationQuery(), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}")
        .Produces<IReadOnlyList<ClaimReconciliationDto>>();

        v1.MapGet("/claims/{claimId:long}/receipt", async (
            long claimId, IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetClaimReceiptQuery(claimId), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}")
        .Produces<ClaimReceiptDto>();

        v1.MapPost("/claims/{claimId:long}/receipt/prints", async (
            long claimId, ClaimReceiptPrintRequest request, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new PrintClaimReceiptCommand(
                claimId, request.Reprint, request.TerminalCode, request.Reason),
                cancellationToken);
            return Results.File(result.Content, result.ContentType, result.FileName);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}");

        v1.MapGet("/claims/rbic", async (
            DateOnly from, DateOnly to, string? reason, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new ExportRbicCommand(
                from, to, reason ?? "RBIC export"), cancellationToken);
            return Results.File(result.Content, result.ContentType, result.FileName);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}");

        v1.MapGet("/claims/{claimId:long}", async (
            long claimId, IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new GetClaimQuery(claimId), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}")
        .Produces<ClaimDto>();

        v1.MapPost("/claims/{claimId:long}/adjudicate", async (
            long claimId, AdjudicateClaimRequest request, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new AdjudicateClaimCommand(
                claimId, request.ApprovedAmount, request.Reason, request.Reference,
                request.Note), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}")
        .Produces<ClaimDto>();

        v1.MapPost("/claims/{claimId:long}/reject", async (
            long claimId, ReasonRequest request, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new RejectClaimCommand(claimId, request.Reason), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}")
        .Produces<ClaimDto>();

        v1.MapPost("/claims/{claimId:long}/resubmit", async (
            long claimId, ResubmitClaimRequest request, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new ResubmitClaimCommand(
                claimId, request.Reason, request.Reference), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}")
        .Produces<ClaimDto>();

        v1.MapPost("/claims/{claimId:long}/payments", async (
            long claimId, ClaimPaymentRequest request, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new AddClaimPaymentCommand(
                claimId, request.Amount, request.Method, request.Reference, request.Reason),
                cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}")
        .Produces<ClaimDto>();

        v1.MapGet("/customers", async (
            string? search, string? cursor, int? pageSize, int? page,
            string? sortBy, string? sortDirection, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new SearchCustomersQuery(search, cursor, pageSize ?? 25, page, sortBy, sortDirection), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.SalesOrderCreate}")
        .Produces<PagedResult<CustomerSummaryDto>>();

        v1.MapGet("/customers/duplicates", async (
            string? fullName, string? phone, string? email, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new FindCustomerDuplicatesQuery(fullName, phone, email), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.SalesOrderCreate}")
        .Produces<IReadOnlyList<CustomerDuplicateDto>>();

        v1.MapGet("/customers/{customerId:int}", async (
            int customerId, IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetCustomerQuery(customerId), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.SalesOrderCreate}")
        .Produces<CustomerViewDto>();

        v1.MapGet("/customers/coding-options", async (
            IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetCustomerCodingOptionsQuery(), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.SalesOrderCreate}")
        .Produces<CustomerCodingOptionsDto>();

        v1.MapGet("/customers/{customerId:int}/prescription-coding", async (
            int customerId, IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetCustomerPrescriptionCodingQuery(customerId), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.SalesOrderCreate}")
        .Produces<LegacyPrescriptionCodingDto>();

        v1.MapPut("/customers/{customerId:int}/prescription-coding", async (
            int customerId, LegacyLensPrescriptionInput request, string? reason,
            IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            await dispatcher.DispatchAsync(new StoreCustomerLensPrescriptionCommand(
                customerId, request, reason ?? "store lens prescription from order entry"),
                cancellationToken);
            return Results.NoContent();
        })
        .RequireAuthorization($"perm:{PermissionNames.SalesOrderCreate}")
        .Produces(StatusCodes.Status204NoContent);

        v1.MapPut("/customers/{customerId:int}/prescription-coding/contact", async (
            int customerId, LegacyContactPrescriptionInput request, string? reason,
            IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            await dispatcher.DispatchAsync(new StoreCustomerContactPrescriptionCommand(
                customerId, request, reason ?? "store contact prescription from order entry"),
                cancellationToken);
            return Results.NoContent();
        })
        .RequireAuthorization($"perm:{PermissionNames.SalesOrderCreate}")
        .Produces(StatusCodes.Status204NoContent);

        v1.MapPost("/customers", async (
            CustomerWriteRequest request, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new CreateCustomerCommand(
                request.Input, request.ConfirmDuplicate, request.Reason, request.PrescriptionCoding),
                cancellationToken);
            return Results.Created($"/api/v1/customers/{result.Customer.Id}", result);
        })
        .RequireAuthorization($"perm:{PermissionNames.SalesOrderCreate}")
        .Produces<CustomerViewDto>(StatusCodes.Status201Created);

        v1.MapPut("/customers/{customerId:int}", async (
            int customerId, CustomerWriteRequest request, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new UpdateCustomerCommand(
                customerId, request.Input, request.ConfirmDuplicate, request.Reason,
                request.PrescriptionCoding),
                cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.SalesOrderCreate}")
        .Produces<CustomerViewDto>();

        v1.MapPost("/customers/{customerId:int}/retire", async (
            int customerId, RetireCustomerRequest request, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            await dispatcher.DispatchAsync(
                new RetireCustomerCommand(customerId, request.Reason), cancellationToken);
            return Results.NoContent();
        })
        .RequireAuthorization($"perm:{PermissionNames.SalesOrderCreate}")
        .Produces(StatusCodes.Status204NoContent);

        v1.MapGet("/customers/{customerId:int}/prescriptions", async (
            int customerId, IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetPrescriptionHistoryQuery(customerId), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.PrescriptionView}")
        .Produces<PrescriptionHistoryDto>();

        v1.MapPost("/customers/{customerId:int}/prescriptions/spectacle", async (
            int customerId, SpectaclePrescriptionRequest request, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new SaveSpectaclePrescriptionCommand(
                customerId, new SpectaclePrescriptionInput(request.IssuedOn, request.PrescriberId,
                    new SpectacleEyeValues(request.Right.Sphere, request.Right.Cylinder,
                        request.Right.Axis, request.Right.Add, request.Right.Prism,
                        request.Right.Base, request.Right.Pd),
                    new SpectacleEyeValues(request.Left.Sphere, request.Left.Cylinder,
                        request.Left.Axis, request.Left.Add, request.Left.Prism,
                        request.Left.Base, request.Left.Pd),
                    request.Notes), request.Reason), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.PrescriptionEnter}")
        .Produces<PrescriptionHistoryDto>();

        v1.MapPost("/customers/{customerId:int}/prescriptions/contact", async (
            int customerId, ContactLensPrescriptionRequest request, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new SaveContactLensPrescriptionCommand(
                customerId, new ContactLensPrescriptionInput(request.IssuedOn, request.PrescriberId,
                    request.Brand, request.BaseCurve, request.Diameter, request.RightPower,
                    request.RightCylinder, request.RightAxis, request.LeftPower,
                    request.LeftCylinder, request.LeftAxis, request.ReplacementSchedule,
                    request.Notes), request.Reason), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.PrescriptionEnter}")
        .Produces<PrescriptionHistoryDto>();

        v1.MapPost("/customers/{customerId:int}/prescriptions/verify", async (
            int customerId, VerifyPrescriptionRequest request, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new VerifyPrescriptionCommand(
                customerId, request.Type, request.VersionId, request.Note, request.Reason),
                cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.PrescriptionEnter}")
        .Produces<PrescriptionHistoryDto>();

        v1.MapPost("/customers/{customerId:int}/medical-notes", async (
            int customerId, MedicalNoteRequest request, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new AddMedicalNoteCommand(customerId, request.Note, request.Reason),
                cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.PrescriptionEnter}")
        .Produces<PrescriptionHistoryDto>();

        v1.MapPost("/customers/{customerId:int}/attachments", async (
            int customerId, HttpRequest http, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            if (!http.HasFormContentType)
                return Results.BadRequest("A multipart attachment upload is required.");
            var form = await http.ReadFormAsync(cancellationToken);
            var file = form.Files.GetFile("file");
            if (file is null) return Results.BadRequest("A file is required.");
            using var stream = new MemoryStream();
            await file.CopyToAsync(stream, cancellationToken);
            var result = await dispatcher.DispatchAsync(new UploadPatientAttachmentCommand(
                customerId, form["kind"].ToString(), form["prescriptionType"].ToString(),
                long.TryParse(form["versionId"], out var versionId) ? versionId : null,
                file.FileName, file.ContentType, stream.ToArray(),
                form["reason"].ToString()), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.PrescriptionEnter}")
        .Produces<PrescriptionHistoryDto>();

        v1.MapGet("/customers/attachments/{attachmentId:long}", async (
            long attachmentId, IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetPatientAttachmentQuery(attachmentId), cancellationToken);
            return Results.File(result.Content, result.Metadata.ContentType,
                result.Metadata.FileName);
        })
        .RequireAuthorization($"perm:{PermissionNames.PrescriptionView}");

        v1.MapGet("/customers/{customerId:int}/account", async (
            int customerId, IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetCustomerAccountQuery(customerId), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.SalesOrderCreate}")
        .Produces<CustomerBalanceDto>();

        v1.MapGet("/customers/{customerId:int}/history", async (
            int customerId, DateOnly? from, DateOnly? to, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetCustomerHistoryQuery(customerId, from, to), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.SalesOrderCreate}")
        .Produces<CustomerHistoryDto>();

        v1.MapGet("/customers/{customerId:int}/statement", async (
            int customerId, DateOnly from, DateOnly to, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetCustomerStatementQuery(customerId, from, to), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}")
        .Produces<CustomerStatementDto>();

        v1.MapPost("/customers/merge", async (
            MergeCustomersRequest request, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new MergeCustomersCommand(
                request.SourceId, request.TargetId, request.Phone, request.Email,
                request.FullName, request.Reason), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.MasterDataMaintain}")
        .Produces<CustomerViewDto>();

        v1.MapGet("/cash/sessions/open", async (
            string branchCode, IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new ListOpenCashSessionsQuery(branchCode), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.SalesInvoicePost}")
        .Produces<IReadOnlyList<CashSessionDto>>();

        v1.MapGet("/cash/sessions", async (
            string branchCode, DateOnly businessDate, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new ListCashSessionsQuery(branchCode, businessDate), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.SalesInvoicePost}")
        .Produces<IReadOnlyList<CashSessionDto>>();

        v1.MapGet("/cash/sessions/{sessionId:long}", async (
            long sessionId, IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new GetCashSessionQuery(sessionId), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.SalesInvoicePost}")
        .Produces<CashSessionDetailDto>();

        v1.MapGet("/cash/sessions/{sessionId:long}/count-context", async (
            long sessionId, IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetCashCountContextQuery(sessionId), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.SalesInvoicePost}")
        .Produces<CashCountContextDto>();

        v1.MapPost("/cash/sessions", async (
            OpenCashSessionRequest request, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new OpenCashSessionCommand(
                request.BranchCode, request.TerminalCode, request.OpeningFloat, request.Reason),
                cancellationToken);
            return Results.Created($"/api/v1/cash/sessions/{result.Id}", result);
        })
        .RequireAuthorization($"perm:{PermissionNames.SalesInvoicePost}")
        .Produces<CashSessionDto>(StatusCodes.Status201Created);

        v1.MapPost("/cash/sessions/{sessionId:long}/suspend", async (
            long sessionId, ReasonRequest request, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new SuspendCashSessionCommand(sessionId, request.Reason), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.SalesInvoicePost}")
        .Produces<CashSessionDto>();

        v1.MapPost("/cash/sessions/{sessionId:long}/resume", async (
            long sessionId, ReasonRequest request, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new ResumeCashSessionCommand(sessionId, request.Reason), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.SalesInvoicePost}")
        .Produces<CashSessionDto>();

        v1.MapPost("/cash/sessions/{sessionId:long}/close", async (
            long sessionId, CloseCashSessionRequest request, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new CloseCashSessionCommand(
                sessionId, request.CountedCash, request.VarianceReason, request.Reason),
                cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.SalesInvoicePost}")
        .Produces<CashSessionDto>();

        v1.MapPost("/cash/sessions/{sessionId:long}/counts", async (
            long sessionId, CashCountRequest request, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new RecordCashCountCommand(
                sessionId, request.Kind, request.Amount, request.Reason), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.SalesInvoicePost}")
        .Produces<CashSessionDetailDto>();

        v1.MapPost("/cash/sessions/{sessionId:long}/movements", async (
            long sessionId, CashMovementRequest request, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new RecordCashMovementCommand(
                sessionId, request.Kind, request.Amount, request.Reason,
                request.DestinationReference), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.SalesInvoicePost}")
        .Produces<CashSessionDetailDto>();

        v1.MapGet("/cash/journal", async (
            string branchCode, DateOnly businessDate, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetCashJournalQuery(branchCode, businessDate), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}")
        .Produces<CashJournalDto>();

        v1.MapPost("/cash/daily-closes", async (
            FinalizeDailyCloseRequest request, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new FinalizeDailyCloseCommand(
                request.BranchCode, request.BusinessDate, request.Reason), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.ReportFinancial}")
        .Produces<CashJournalDto>();

        v1.MapGet("/sales/payment-methods", async (
            IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new ListPaymentMethodsQuery(), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.SalesInvoicePost}")
        .Produces<IReadOnlyList<PaymentMethodDto>>();

        v1.MapPost("/sales/invoices", async (
            HttpContext http, PostRetailInvoiceRequest request, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var key = http.Request.Headers["Idempotency-Key"].FirstOrDefault();
            var result = await dispatcher.DispatchAsync(new PostRetailInvoiceCommand(
                request.CustomerId, request.StaffCode,
                request.Lines.Select(line => new RetailLineInput(line.Sku, line.Quantity,
                    line.UnitAmount, line.DiscountAmount, line.TaxCode)).ToList(),
                request.Tenders.Select(tender => new RetailTenderInput(
                    tender.Method, tender.Amount, tender.Reference, tender.OriginalPaymentLineNo)).ToList(),
                request.SessionId, request.Reason, key), cancellationToken);
            return Results.Created($"/api/v1/sales/documents/{result.TxNumber}", result);
        })
        .RequireAuthorization($"perm:{PermissionNames.SalesInvoicePost}")
        .AddEndpointFilter<IdempotencyKeyFilter>()
        .Produces<SalesDocumentDto>(StatusCodes.Status201Created);

        v1.MapGet("/sales/invoices/{txNumber}/refundable", async (
            string txNumber, IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetRefundableInvoiceQuery(txNumber), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.SalesInvoicePost}")
        .Produces<RefundableInvoiceDto>();

        v1.MapPost("/sales/refunds", async (
            HttpContext http, PostRetailRefundRequest request, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var key = http.Request.Headers["Idempotency-Key"].FirstOrDefault();
            var result = await dispatcher.DispatchAsync(new PostRetailRefundCommand(
                request.OriginalTxNumber, request.StaffCode,
                request.Lines.Select(line => new RefundLineInput(
                    line.OriginalRowNo, line.Quantity, line.Restock)).ToList(),
                request.Replacements.Select(line => new RetailLineInput(line.Sku, line.Quantity,
                    line.UnitAmount, line.DiscountAmount, line.TaxCode)).ToList(),
                request.RefundTenders.Select(tender => new RetailTenderInput(
                    tender.Method, tender.Amount, tender.Reference, tender.OriginalPaymentLineNo)).ToList(),
                request.SaleTenders.Select(tender => new RetailTenderInput(
                    tender.Method, tender.Amount, tender.Reference)).ToList(),
                request.SessionId, request.Reason, key), cancellationToken);
            return Results.Created($"/api/v1/sales/documents/{result.TxNumber}", result);
        })
        .RequireAuthorization($"perm:{PermissionNames.SalesInvoicePost}")
        .AddEndpointFilter<IdempotencyKeyFilter>()
        .Produces<SalesDocumentDto>(StatusCodes.Status201Created);

        v1.MapPost("/sales/orders", async (
            HttpContext http, CreateOrderRequest request, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var key = http.Request.Headers["Idempotency-Key"].FirstOrDefault();
            var result = await dispatcher.DispatchAsync(new CreateOrderCommand(
                request.CustomerId, request.StaffCode, request.Lines.Select(line => new OrderLineInput(line.Sku, line.Quantity, line.UnitAmount, line.TaxCode, line.DiscountAmount)).ToList(),
                request.DepositAmount, request.Reason, key, request.OrderNumber,
                ToOrderEntryFields(request.Fields)), cancellationToken);
            return Results.Created($"/api/v1/sales/orders/{result.TxNumber}", result);
        })
        .RequireAuthorization($"perm:{PermissionNames.SalesOrderCreate}")
        .AddEndpointFilter<IdempotencyKeyFilter>()
        .Produces<SalesDocumentDto>(StatusCodes.Status201Created);

        v1.MapPut("/sales/orders/{txNumber}", async (
            string txNumber, UpdateOrderRequest request, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new UpdateOrderCommand(
                txNumber, request.CustomerId, request.StaffCode,
                request.Lines.Select(line => new OrderLineInput(line.Sku, line.Quantity, line.UnitAmount, line.TaxCode, line.DiscountAmount)).ToList(), request.DepositAmount, request.Reason, ToOrderEntryFields(request.Fields)),
                cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.SalesOrderCreate}")
        .Produces<SalesDocumentDto>();

        v1.MapGet("/sales/orders/{txNumber}/optical", async (
            string txNumber, IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetOpticalOrderQuery(txNumber), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.SalesOrderCreate}")
        .Produces<OpticalOrderDto>();

        v1.MapPut("/sales/orders/{txNumber}/optical", async (
            string txNumber, SaveOpticalOrderRequest request, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new SaveOpticalOrderCommand(
                txNumber, request.Frames, request.Lenses, request.Contacts, request.Reason),
                cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.SalesOrderCreate}")
        .Produces<OpticalOrderDto>();

        v1.MapPost("/sales/orders/{txNumber}/optical/status", async (
            string txNumber, OpticalStatusRequest request, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new RecordOpticalStatusCommand(
                txNumber, request.Status, request.Reference, request.Notes, request.Reason),
                cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.SalesOrderCreate}")
        .Produces<OpticalOrderDto>();

        v1.MapPost("/sales/orders/{txNumber}/deposits", async (
            HttpContext http, string txNumber, AddOrderDepositRequest request,
            IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var key = http.Request.Headers["Idempotency-Key"].FirstOrDefault();
            var result = await dispatcher.DispatchAsync(new AddOrderDepositCommand(
                txNumber, request.Amount, request.Method, request.Reference, request.Reason, key),
                cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.SalesOrderCreate}")
        .AddEndpointFilter<IdempotencyKeyFilter>()
        .Produces<SalesDocumentDto>();

        v1.MapPost("/sales/orders/{txNumber}/cancel", async (
            string txNumber, ReasonRequest request, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new CancelOrderCommand(txNumber, request.Reason), cancellationToken);
            return Results.Ok(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.SalesOrderCreate}")
        .Produces<bool>();

        v1.MapPost("/sales/orders/{txNumber}/convert", async (
            HttpContext http, string txNumber, ConvertOrderRequest request,
            IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var key = http.Request.Headers["Idempotency-Key"].FirstOrDefault();
            var result = await dispatcher.DispatchAsync(new ConvertOrderCommand(
                txNumber, request.Tenders.Select(row => new TenderInput(
                    row.Method, row.Amount, row.Reference, row.TenderAmount, row.ExchangeRate)).ToList(),
                request.SessionId, request.Reason, key, request.DeliverOn), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.SalesInvoicePost}")
        .AddEndpointFilter<IdempotencyKeyFilter>()
        .Produces<SalesDocumentDto>();

        v1.MapGet("/sales/orders/planner", async (
            DateOnly from, DateOnly to, string? statuses, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var selected = (statuses ?? "0,1").Split(',', StringSplitOptions.RemoveEmptyEntries
                | StringSplitOptions.TrimEntries);
            var result = await dispatcher.DispatchAsync(
                new ListOrderPlannerQuery(from, to, selected), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.SalesOrderCreate}")
        .Produces<IReadOnlyList<OrderPlannerItemDto>>();

        v1.MapGet("/sales/orders/recent", async (
            int? limit, IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new ListRecentOrdersQuery(Math.Clamp(limit ?? 50, 1, 100)), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.SalesOrderCreate}")
        .Produces<IReadOnlyList<SalesDocumentDto>>();

        v1.MapGet("/sales/orders", async (
            int? customerId, string? status, string? cursor, int? pageSize,
            IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new ListOrdersQuery(customerId, status, cursor, pageSize ?? 25), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.SalesOrderCreate}")
        .Produces<PagedResult<SalesDocumentDto>>();

        v1.MapPost("/sales/orders/next-number", async (
            IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new ReserveNextSalesOrderNumberCommand(), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.SalesOrderCreate}")
        .Produces<NextSalesOrderNumberDto>();

        v1.MapGet("/sales/customers", async (
            string? search, int? limit, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new SearchPosCustomersQuery(search, limit ?? 20), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.SalesOrderCreate}")
        .Produces<IReadOnlyList<CustomerLookupDto>>();

        v1.MapGet("/sales/items", async (
            string? search, int? limit, string? supplierCode, string? brandCode,
            string? model, string? size,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new SearchPosItemsQuery(search, limit ?? 20, supplierCode, brandCode, model, size),
                cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.SalesOrderCreate}")
        .Produces<IReadOnlyList<SalesItemLookupDto>>();

        v1.MapGet("/sales/items/filter-options", async (
            IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetPosItemFilterOptionsQuery(), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.SalesOrderCreate}")
        .Produces<PosItemFilterOptionsDto>();

        v1.MapGet("/sales/order-entry/context", async (
            IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new GetPosContextQuery(), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.SalesOrderCreate}")
        .Produces<PosContextDto>();

        v1.MapGet("/sales/order-entry/staff", async (
            IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetPosStaffOptionsQuery(), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.SalesOrderCreate}")
        .Produces<IReadOnlyList<PosStaffOptionDto>>();

        v1.MapPost("/sales/documents/{txNumber}/prints", async (
            string txNumber, PrintDocumentRequest request, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new PrintPosDocumentCommand(
                txNumber, request.Reprint, request.Format, request.TerminalCode, request.Reason),
                cancellationToken);
            return Results.File(result.Content, result.ContentType, result.FileName);
        })
        .RequireAuthorization($"perm:{PermissionNames.SalesInvoicePost}")
        .Produces(StatusCodes.Status200OK, contentType: "application/pdf");

        v1.MapGet("/sales/documents/{txNumber}", async (
            string txNumber, IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new GetSalesDocumentQuery(txNumber), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.SalesOrderCreate}")
        .Produces<SalesDocumentDto>();

        v1.MapGet("/sales/documents", async (
            int? customerId, string? status, string? cursor, int? pageSize,
            IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new ListSalesDocumentsQuery(customerId, status, cursor, pageSize ?? 25), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.SalesOrderCreate}")
        .Produces<PagedResult<SalesDocumentDto>>();

        v1.MapPost("/inventory/issues", async (
            HttpContext http,
            IssueStockRequest request,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var key = http.Request.Headers["Idempotency-Key"].FirstOrDefault();
            var result = await dispatcher.DispatchAsync(new IssueStockCommand(
                request.Sku, request.BranchCode, request.Quantity, request.Reason, key), cancellationToken);
            return Results.Created($"/api/v1/inventory/issues/{result.TxNumber}", result);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryAdjust}")
        .AddEndpointFilter<IdempotencyKeyFilter>()
        .Produces<IssueStockResult>(StatusCodes.Status201Created);

        v1.MapGet("/inventory/summaries", async (
            DateOnly from, DateOnly to, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new GetInventorySummariesQuery(from, to), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryAdjust}")
        .Produces<InventorySummariesDto>();

        v1.MapGet("/inventory/reconciliation", async (
            IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new GetInventoryReconciliationQuery(), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryAdjust}")
        .Produces<InventoryReconciliationDto>();

        v1.MapGet("/inventory/stock-takes/worksheets", async (
            string? search, int? page, int? pageSize, string? sortBy, string? sortDirection,
            IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetStockTakeWorksheetsQuery(search, page ?? 1, pageSize ?? 25,
                    sortBy, sortDirection), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryAdjust}")
        .Produces<StockTakeWorksheetListPage>();

        v1.MapGet("/inventory/stock-takes/worksheets/filters/{kind}", async (
            string kind, string? department, string? @class, string? class2,
            string? category, string? supplier,
            IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetStockTakeFilterOptionsQuery(kind, new StockTakeSkuFilter(
                    department, @class, class2, category, supplier)), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryAdjust}")
        .Produces<IReadOnlyList<StockTakeFilterOption>>();

        v1.MapPost("/inventory/stock-takes/worksheets", async (
            CreateStockTakeWorksheetRequest request, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new CreateStockTakeWorksheetCommand(request.Name, request.Reason), cancellationToken);
            return Results.Created($"/api/v1/inventory/stock-takes/worksheets/{result.Id}", result);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryAdjust}")
        .Produces<StockTakeWorksheetDto>(StatusCodes.Status201Created);

        v1.MapGet("/inventory/stock-takes/worksheets/{id:int}", async (
            int id, string? search, string? findBy, bool? diffOnly, int? skip, int? take,
            IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetStockTakeWorksheetQuery(id, search, findBy, diffOnly ?? false,
                    skip ?? 0, take ?? 50), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryAdjust}")
        .Produces<StockTakeWorksheetPageDto>();

        v1.MapPost("/inventory/stock-takes/worksheets/{id:int}/skus", async (
            int id, AddStockTakeSkusRequest request, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new AddStockTakeSkusCommand(id, request.Filter ?? new StockTakeSkuFilter(),
                    request.Reason), cancellationToken);
            return Results.Json(new { added = result });
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryAdjust}");

        v1.MapPatch("/inventory/stock-takes/worksheets/{id:int}/counts", async (
            int id, SetStockTakeCountRequest request, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new SetStockTakeCountCommand(id, request.Sku, request.PhysicalQty, request.Reason),
                cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryAdjust}")
        .Produces<StockTakeWorksheetRowDto>();

        v1.MapPost("/inventory/stock-takes/worksheets/{id:int}/status", async (
            int id, SetStockTakeWorksheetStatusRequest request, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new SetStockTakeWorksheetStatusCommand(id, request.Status, request.Reason),
                cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryAdjust}")
        .Produces<StockTakeWorksheetDto>();

        v1.MapPost("/inventory/stock-takes/worksheets/{id:int}/import/select", async (
            int id, SelectStockTakeImportRequest request, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new SelectStockTakeImportCommand(id, request.FileName, request.Content,
                    request.Reason), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryAdjust}")
        .Produces<StockTakeImportSelectResult>();

        v1.MapGet("/inventory/stock-takes/worksheets/{id:int}/import/errors", async (
            int id, IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetStockTakeImportErrorsQuery(id), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryAdjust}")
        .Produces<IReadOnlyList<StockTakeImportErrorDto>>();

        v1.MapPost("/inventory/stock-takes/worksheets/{id:int}/import/write", async (
            int id, WorksheetReasonRequest request, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new WriteStockTakeImportCommand(id, request.Reason), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryAdjust}")
        .Produces<StockTakeImportWriteResult>();

        v1.MapPost("/inventory/stock-takes/worksheets/{id:int}/update", async (
            int id, WorksheetReasonRequest request, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new UpdateStockTakeWorksheetCommand(id, request.Reason), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryAdjust}")
        .Produces<StockTakeWorksheetUpdateResult>();

        v1.MapGet("/inventory/stock-takes/worksheets/{id:int}/render", async (
            int id, string? report, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetStockTakeRenderQuery(id, report), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryAdjust}")
        .Produces<StockTakeRenderDto>();

        v1.MapPost("/inventory/stock-takes/worksheets/{id:int}/prints", async (
            int id, PrintStockTakeWorksheetRequest request, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new PrintStockTakeWorksheetCommand(id, request.Report, request.Reprint,
                    request.TerminalCode, request.Reason), cancellationToken);
            return Results.File(result.Content, result.ContentType, result.FileName);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryAdjust}");

        v1.MapGet("/inventory/stock-takes/worksheets/{id:int}/preview", async (
            int id, string? report, bool? reprint, IRequestDispatcher dispatcher,
            HttpContext http, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new PrintStockTakeWorksheetCommand(id, report, reprint ?? false, null,
                    "stock take preview"), cancellationToken);
            http.Response.Headers.ContentDisposition = $"inline; filename=\"{result.FileName}\"";
            return Results.File(result.Content, result.ContentType, enableRangeProcessing: true);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryAdjust}");

        v1.MapPost("/inventory/stock-takes", async (
            CreateStockTakeRequest request, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new CreateStockTakeCommand(request.Name, request.BranchCode, request.Reason),
                cancellationToken);
            return Results.Created($"/api/v1/inventory/stock-takes/{result.Id}", result);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryAdjust}")
        .Produces<StockTakeDto>(StatusCodes.Status201Created);

        v1.MapPost("/inventory/stock-takes/{id}/counts", async (
            int id, ImportCountsRequest request, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new ImportStockTakeCountsCommand(id, request.Csv, request.DryRun, request.Reason),
                cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryAdjust}")
        .Produces<ImportStockTakeCountsResult>();

        v1.MapGet("/inventory/stock-takes/{id}/variances", async (
            int id, IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new GetStockTakeVariancesQuery(id), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryAdjust}")
        .Produces<StockTakeVarianceDto>();

        v1.MapPost("/inventory/stock-takes/{id}/approve", async (
            int id, ApproveStockTakeRequest request, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new ApproveStockTakeCommand(id, request.Reason), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryAdjust}")
        .Produces<StockTakeVarianceDto>();

        v1.MapPost("/inventory/stock-takes/{id}/post", async (
            int id, PostStockTakeRequest request, IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new PostStockTakeVariancesCommand(id, request.Reason), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryAdjust}")
        .Produces<PostStockTakeVariancesResult>();

        v1.MapGet("/inventory/documents/{txNumber}", async (
            string txNumber, IRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(new GetStockDocumentQuery(txNumber), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryAdjust}")
        .Produces<StockDocumentDto>();

        v1.MapPost("/inventory/transfers", async (
            HttpContext http,
            TransferStockRequest request,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var key = http.Request.Headers["Idempotency-Key"].FirstOrDefault();
            var result = await dispatcher.DispatchAsync(new TransferStockCommand(
                request.Sku, request.FromBranch, request.ToBranch,
                request.Quantity, request.Reason, key), cancellationToken);
            return Results.Created($"/api/v1/inventory/transfers/{result.TransferId}", result);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryAdjust}")
        .AddEndpointFilter<IdempotencyKeyFilter>()
        .Produces<TransferStockResult>(StatusCodes.Status201Created);

        v1.MapPost("/inventory/adjustments", async (
            HttpContext http,
            AdjustStockRequest request,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var key = http.Request.Headers["Idempotency-Key"].FirstOrDefault();
            var result = await dispatcher.DispatchAsync(new AdjustStockCommand(
                request.Sku, request.BranchCode, request.QuantityDelta,
                request.ReasonCode, request.Reason, request.AllowNegative, key), cancellationToken);
            return Results.Created($"/api/v1/inventory/adjustments/{result.TxNumber}", result);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryAdjust}")
        .AddEndpointFilter<IdempotencyKeyFilter>()
        .Produces<AdjustStockResult>(StatusCodes.Status201Created);

        v1.MapGet("/inventory/adjustments/recent", async (
            int? limit,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetRecentAdjustmentDocumentsQuery(limit ?? 5), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryAdjust}")
        .Produces<IReadOnlyList<RecentAdjustmentDocumentDto>>();

        v1.MapGet("/inventory/adjustments/{txNumber}", async (
            string txNumber,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetAdjustmentDocumentQuery(txNumber), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryAdjust}")
        .Produces<AdjustmentDocumentDto>();

        v1.MapPost("/inventory/adjustments/drafts", async (
            HttpContext http,
            SaveAdjustmentDocumentRequest request,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var key = http.Request.Headers["Idempotency-Key"].FirstOrDefault();
            var result = await dispatcher.DispatchAsync(
                ToSaveAdjustmentCommand(null, request, key), cancellationToken);
            return Results.Created($"/api/v1/inventory/adjustments/{result.TxNumber}", result);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryAdjust}")
        .AddEndpointFilter<IdempotencyKeyFilter>()
        .Produces<AdjustmentDocumentDto>(StatusCodes.Status201Created);

        v1.MapPut("/inventory/adjustments/drafts/{txNumber}", async (
            string txNumber,
            HttpContext http,
            SaveAdjustmentDocumentRequest request,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var key = http.Request.Headers["Idempotency-Key"].FirstOrDefault();
            var result = await dispatcher.DispatchAsync(
                ToSaveAdjustmentCommand(txNumber, request, key), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryAdjust}")
        .AddEndpointFilter<IdempotencyKeyFilter>()
        .Produces<AdjustmentDocumentDto>();

        v1.MapPost("/inventory/adjustments/{txNumber}/post", async (
            string txNumber,
            PostAdjustmentDocumentRequest request,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new PostAdjustmentDocumentCommand(txNumber, request.BranchCode), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryAdjust}")
        .Produces<AdjustmentDocumentDto>();

        v1.MapGet("/purchasing/skus", async (
            string? search,
            int? pageSize,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new SearchReceivingSkusQuery(search, pageSize ?? 20), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryReceive}")
        .Produces<IReadOnlyList<ReceivingSkuSummaryDto>>();

        v1.MapGet("/purchasing/skus/{sku}", async (
            string sku,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetReceivingSkuQuery(sku), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryReceive}")
        .Produces<ReceivingSkuDto>();

        v1.MapGet("/purchasing/staff", async (
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new ListReceivingStaffQuery(), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryReceive}")
        .Produces<IReadOnlyList<ReceivingStaffDto>>();

        v1.MapGet("/purchasing/suppliers", async (
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new ListReceivingSuppliersQuery(), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryReceive}")
        .Produces<IReadOnlyList<ReceivingSupplierDto>>();

        v1.MapGet("/purchasing/branches", async (
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetReceivingBranchesQuery(), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryReceive}")
        .Produces<ReceivingBranchesDto>();

        v1.MapPost("/purchasing/receipts", async (
            HttpContext http,
            ReceiveStockRequest request,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var key = http.Request.Headers["Idempotency-Key"].FirstOrDefault();
            var lines = request.Lines.Select(line => new ReceiveStockLine(
                line.Sku, line.LotNo, line.Quantity, line.UnitCost,
                line.GstAmount, line.PstAmount, line.TaxCode,
                line.MarkDownAmount ?? 0, line.MarkDownPercent ?? 0, line.UnitLsp ?? 0)).ToList();
            var result = await dispatcher.DispatchAsync(
                new ReceiveStockCommand(
                    request.SupplierCode, request.BranchCode, lines, key, request.Reason,
                    request.StaffCode, request.PurchaseOrderNumber, request.InvoiceNumber,
                    request.Particulars, request.Freight ?? 0, request.ReceivedOn),
                cancellationToken);
            return Results.Created($"/api/v1/purchasing/receipts/{result.TxNumber}", result);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryReceive}")
        .AddEndpointFilter<IdempotencyKeyFilter>()
        .Produces<ReceiveStockResult>(StatusCodes.Status201Created);

        v1.MapPost("/purchasing/rejections", async (
            HttpContext http,
            RejectStockRequest request,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var key = http.Request.Headers["Idempotency-Key"].FirstOrDefault();
            var lines = request.Lines.Select(line => new RejectStockLine(
                line.Sku, line.LotNo, line.Quantity, line.UnitCost,
                line.GstAmount, line.PstAmount, line.TaxCode)).ToList();
            var result = await dispatcher.DispatchAsync(
                new RejectStockCommand(request.SupplierCode, request.BranchCode,
                    request.OriginalTxNumber, lines, key, request.Reason), cancellationToken);
            return Results.Created($"/api/v1/purchasing/rejections/{result.TxNumber}", result);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryReceive}")
        .AddEndpointFilter<IdempotencyKeyFilter>()
        .Produces<RejectStockResult>(StatusCodes.Status201Created);

        v1.MapGet("/purchasing/rejections/recent", async (
            int? limit,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetRecentRejectDocumentsQuery(limit ?? 5), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryReceive}")
        .Produces<IReadOnlyList<RecentRejectDocumentDto>>();

        v1.MapGet("/purchasing/rejections/{txNumber}", async (
            string txNumber,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetRejectDocumentQuery(txNumber), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryReceive}")
        .Produces<RejectDocumentDto>();

        v1.MapPost("/purchasing/rejections/drafts", async (
            HttpContext http,
            SaveRejectDocumentRequest request,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var key = http.Request.Headers["Idempotency-Key"].FirstOrDefault();
            var result = await dispatcher.DispatchAsync(
                ToSaveRejectCommand(null, request, key), cancellationToken);
            return Results.Created($"/api/v1/purchasing/rejections/{result.TxNumber}", result);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryReceive}")
        .AddEndpointFilter<IdempotencyKeyFilter>()
        .Produces<RejectDocumentDto>(StatusCodes.Status201Created);

        v1.MapPut("/purchasing/rejections/drafts/{txNumber}", async (
            string txNumber,
            HttpContext http,
            SaveRejectDocumentRequest request,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var key = http.Request.Headers["Idempotency-Key"].FirstOrDefault();
            var result = await dispatcher.DispatchAsync(
                ToSaveRejectCommand(txNumber, request, key), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryReceive}")
        .AddEndpointFilter<IdempotencyKeyFilter>()
        .Produces<RejectDocumentDto>();

        v1.MapPost("/purchasing/rejections/{txNumber}/post", async (
            string txNumber,
            PostRejectDocumentRequest request,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new PostRejectDocumentCommand(txNumber, request.BranchCode), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryReceive}")
        .Produces<RejectDocumentDto>();

        v1.MapGet("/purchasing/receipts/recent", async (
            int? limit,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetRecentStockReceiptsQuery(limit ?? 5), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryReceive}")
        .Produces<IReadOnlyList<RecentStockReceiptDto>>();

        v1.MapGet("/purchasing/receipts/{txNumber}", async (
            string txNumber,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new GetStockReceiptQuery(txNumber), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryReceive}")
        .Produces<StockReceiptDto>();

        v1.MapPost("/purchasing/receipts/drafts", async (
            HttpContext http,
            SaveStockReceiptRequest request,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var key = http.Request.Headers["Idempotency-Key"].FirstOrDefault();
            var result = await dispatcher.DispatchAsync(
                ToSaveReceiptCommand(null, request, key), cancellationToken);
            return Results.Created($"/api/v1/purchasing/receipts/{result.TxNumber}", result);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryReceive}")
        .AddEndpointFilter<IdempotencyKeyFilter>()
        .Produces<StockReceiptDto>(StatusCodes.Status201Created);

        v1.MapPut("/purchasing/receipts/drafts/{txNumber}", async (
            string txNumber,
            HttpContext http,
            SaveStockReceiptRequest request,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var key = http.Request.Headers["Idempotency-Key"].FirstOrDefault();
            var result = await dispatcher.DispatchAsync(
                ToSaveReceiptCommand(txNumber, request, key), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryReceive}")
        .AddEndpointFilter<IdempotencyKeyFilter>()
        .Produces<StockReceiptDto>();

        v1.MapPost("/purchasing/receipts/{txNumber}/post", async (
            string txNumber,
            PostStockReceiptRequest request,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var result = await dispatcher.DispatchAsync(
                new PostStockReceiptCommand(txNumber, request.BranchCode), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.InventoryReceive}")
        .Produces<StockReceiptDto>();

        // Financial reference endpoint: idempotency key enforced by filter,
        // forwarded to the command; replay/conflict semantics live in the
        // Application pipeline.
        v1.MapPost("/sales/holds", async (
            HttpContext http,
            IRequestDispatcher dispatcher,
            CancellationToken cancellationToken) =>
        {
            var key = http.Request.Headers["Idempotency-Key"].FirstOrDefault();
            var result = await dispatcher.DispatchAsync(new HoldSaleCommand(key), cancellationToken);
            return Results.Json(result);
        })
        .RequireAuthorization($"perm:{PermissionNames.SalesInvoicePost}")
        .AddEndpointFilter<IdempotencyKeyFilter>();
    }

    private static OrderEntryFields? ToOrderEntryFields(OrderEntryFieldsRequest? fields) =>
        fields is null ? null : new OrderEntryFields(
            fields.OrderedOn, fields.DeliverOn, fields.Particulars, fields.Reference,
            fields.Mail, fields.Msd, fields.Redo, fields.Warranty,
            fields.Tenders?.Select(tender => new OrderTenderInput(
                tender.Method, tender.TenderAmount, tender.ExchangeRate,
                tender.LocalAmount, tender.Reference)).ToList());

    private static BranchCodingInput ToBranchCodingInput(BranchCodingRequest request) =>
        new(request.BranchName, request.ContactPerson, request.JobTitle, request.Address1,
            request.Address2, request.City, request.Province, request.PostalCode,
            request.Country, request.Phone, request.Fax);

    private static PaymentCodingInput ToPaymentCodingInput(PaymentCodingRequest request) =>
        new(request.NameLong, request.NameShort, request.ExchangeRate, request.AlertLevel);

    public static void MapXOptiHealth(this WebApplication app)
    {
        app.MapHealthChecks("/api/health/live", new HealthCheckOptions
        {
            Predicate = registration => registration.Tags.Contains("live"),
            ResponseWriter = (http, report) => http.Response.WriteAsync(report.Status.ToString()),
        }).AllowAnonymous();

        app.MapHealthChecks("/api/health/ready", new HealthCheckOptions
        {
            Predicate = registration => registration.Tags.Contains("ready"),
            ResponseWriter = (http, report) => http.Response.WriteAsync(report.Status.ToString()),
        }).AllowAnonymous();
    }

    private static SaveStockReceiptCommand ToSaveReceiptCommand(
        string? txNumber, SaveStockReceiptRequest request, string? key) =>
        new(txNumber, request.SupplierCode, request.StaffCode, request.PurchaseOrderNumber,
            request.InvoiceNumber, request.Particulars, request.Freight ?? 0,
            request.ReceivedOn ?? DateOnly.FromDateTime(DateTime.Today),
            request.Lines.Select(line => new SaveStockReceiptLine(
                line.Sku, line.LotNo, line.Qty, line.UnitCost, line.MarkDownAmount ?? 0,
                line.MarkDownPercent ?? 0, line.UnitLsp ?? 0, line.TaxCode ?? "N",
                line.GstAmount ?? 0, line.PstAmount ?? 0)).ToList(),
            key, request.TaxAmount ?? 0);

    private static SaveRejectDocumentCommand ToSaveRejectCommand(
        string? txNumber, SaveRejectDocumentRequest request, string? key) =>
        new(txNumber, request.SupplierCode, request.StaffCode, request.OriginalInvoiceNumber,
            request.Particulars,
            request.RejectedOn ?? DateOnly.FromDateTime(DateTime.Today),
            request.Lines.Select(line => new SaveRejectDocumentLine(
                line.Sku, line.Qty, line.UnitAmount)).ToList(),
            key);

    private static SaveAdjustmentDocumentCommand ToSaveAdjustmentCommand(
        string? txNumber, SaveAdjustmentDocumentRequest request, string? key) =>
        new(txNumber, request.StaffCode, request.ReferenceNumber, request.Particulars,
            request.AdjustedOn ?? DateOnly.FromDateTime(DateTime.Today),
            request.Lines.Select(line => new SaveAdjustmentDocumentLine(
                line.Sku, line.QtyIncr, line.QtyDecr, line.Remarks)).ToList(),
            key);
}

public sealed record SignInRequest(
    string? Username,
    string? Password,
    bool KeepSignedIn = false);


public sealed record CompleteResetRequest(string Username, string Token, string NewPassword);

public sealed record CreateStaffRequest(
    string UserName,
    string? DisplayName,
    string Role,
    string? BranchCode,
    string Reason);

public sealed record ReasonRequest(string Reason);

public sealed record ReferenceMutationRequest(
    string Key,
    string Name,
    string? Parent,
    bool? SummaryFlag,
    string? CostingMethod,
    string? InventoryMethod,
    string? TaxMethod,
    string? PaymentNameShort,
    double? ExchangeRate,
    string? PhoneCode,
    string Reason)
{
    public ReferenceMutation ToMutation(ReferenceKind kind) => new(
        kind, Key, Name, Parent, SummaryFlag, CostingMethod, InventoryMethod, TaxMethod,
        PaymentNameShort, ExchangeRate, PhoneCode);
}

public sealed record RetireReferenceRequest(string Key, string Reason, bool ConfirmReferenced);
public sealed record UnretireReferenceRequest(string Key, string Reason);

public sealed record CreateSupplierRequest(
    string SupplierCode, string Name, int? CityCode, string? Province, string? Country,
    string? Phone, string? ContactPerson, decimal? CreditLimit, string? PaymentTerms, string Reason,
    string? Address = null, string? PostCode = null,
    string? PhoneGenFax = null, string? PhoneAcDeptExt = null, string? PhoneAcDeptFax = null,
    string? PhoneSaleExt = null, string? PhoneSaleFax = null,
    string? PhoneServiceExt = null, string? PhoneServiceFax = null,
    string? AccountNo = null, DateTimeOffset? DateStarted = null, string? Remarks = null,
    string? GstNumber = null, string? PstNumber = null,
    string? TollFreePhone1 = null, string? TollFreePhone2 = null,
    string? TollFreeFax1 = null, string? TollFreeFax2 = null);

public sealed record UpdateSupplierRequest(SupplierDto Input, string Reason);
public sealed record RetireSupplierRequest(string Reason);

public sealed record CreateContactRequest(
    string FirstName, string? Initial, string LastName, string? JobTitle, string? Phone, string Reason);

public sealed record CreateDoctorRequest(
    string Name, string? Address, int? CityCode, string? Province, string? Country,
    string? Phone, string? PostalCode, string Reason,
    string? Fax = null, string? Emergency = null);

public sealed record UpdateDoctorRequest(
    string Name, string? Address, int? CityCode, string? Province, string? Country,
    string? Phone, string? PostalCode, string? Reason,
    string? Fax = null, string? Emergency = null);

public sealed record DeactivateBranchRequest(string Reason, string? TargetBranchCode);

public sealed record ApproveStockTakeRequest(string Reason);

public sealed record PostStockTakeRequest(string Reason);

public sealed record ImportCountsRequest(string Csv, bool DryRun, string Reason);

public sealed record WholesaleInvoicePrintRequest(
    bool Reprint, string? TerminalCode, string Reason);

public sealed record WholesaleInvoicePostRequest(
    IReadOnlyList<WholesaleTenderInput>? Tenders, string Reason);

public sealed record WholesalePackingListPrintRequest(
    bool IncludePrices, bool Reprint, string? TerminalCode, string Reason);

public sealed record WholesaleStatementPrintRequest(
    DateOnly From, DateOnly To, bool Reprint, string? TerminalCode, string Reason);

public sealed record WholesaleReturnPrintRequest(
    bool Reprint, string? TerminalCode, string Reason);

public sealed record WholesaleReturnWriteRequest(
    string OriginalInvoiceNumber, string StaffCode,
    IReadOnlyList<WholesaleReturnLineInput> Lines, IReadOnlyList<WholesaleTenderInput> Tenders,
    string Reason, DateOnly? ReturnedOn = null, string? SupplierCode = null,
    string? RefNumber = null, string? Particulars = null, decimal? Freight = null,
    bool ManualEntry = false);

public sealed record WholesaleReturnPostRequest(
    IReadOnlyList<WholesaleTenderInput>? Tenders, string Reason);

public sealed record WholesaleInvoiceWriteRequest(
    int CustomerId, string StaffCode, IReadOnlyList<WholesaleLineInput> Lines,
    IReadOnlyList<WholesaleTenderInput> Tenders, WholesaleShippingInput Shipping,
    string Reason, DateOnly? SoldOn = null, string? RefNumber = null,
    string? Particulars = null, decimal? Freight = null, string? SupplierCode = null);

public sealed record PublishWholesalePriceListRequest(
    PublishWholesalePriceListInput Input, string Reason);

public sealed record ReportParameterRequest(
    IReadOnlyDictionary<string, string?> Parameters);

public sealed record ReportPrintRequest(
    IReadOnlyDictionary<string, string?> Parameters, bool Duplicate,
    string? TerminalCode, string Reason);

public sealed record ReportExportRequest(
    IReadOnlyDictionary<string, string?> Parameters, string Reason);

public sealed record BarCodeTagPrintRequest(
    string FromNumber, string ToNumber, bool Duplicate, string? Reason);

public sealed record ClaimReceiptReportPrintRequest(string OrderInvoiceNumber, string? Reason);

public sealed record InvoiceReportPrintRequest(string InvoiceNumber, string? Reason);

public sealed record OrderReportPrintRequest(string OrderNumber, string? Reason);

public sealed record PrintPrescriptionReportRequest(int CustomerId, string? Reason);

public sealed record PrintPrescriptionByTxRequest(string ReferenceNumber, string? Reason);

public sealed record StockAdjustmentPrintRequest(string TransactionNumber, string? Reason);

public sealed record StockReceivedPrintRequest(string TransactionNumber, string? Reason);

public sealed record StockRejectedPrintRequest(string TransactionNumber, string? Reason);

public sealed record SaveAnalyticsViewRequest(
    string ViewKey, string Name, bool IsShared, string ConfigJson, string Reason);

public sealed record WholesaleAccountWriteRequest(
    WholesaleAccountInput Input, string Reason);

public sealed record ClaimReceiptPrintRequest(
    bool Reprint, string? TerminalCode, string Reason);

public sealed record CreateInsurancePlanRequest(
    string PlanCode, string Name, string PayerName,
    IReadOnlyList<CoverageRuleInput> Rules, string Reason);

public sealed record AssignInsuranceMemberRequest(
    int CustomerId, long PlanId, string MemberNumber, string? GroupNumber,
    DateOnly EffectiveFrom, DateOnly? EffectiveTo, string? EligibilityNote, string Reason);

public sealed record CreateClaimRequest(
    string InvoiceTxNumber, long MemberId, IReadOnlyList<int> InvoiceRowNumbers, string Reason);

public sealed record AdjudicateClaimRequest(
    decimal ApprovedAmount, string Reason, string? Reference, string? Note);

public sealed record ResubmitClaimRequest(string Reason, string? Reference);

public sealed record ClaimPaymentRequest(
    decimal Amount, string Method, string? Reference, string Reason);

public sealed record SaveOpticalOrderRequest(
    IReadOnlyList<FrameDetailInput> Frames, IReadOnlyList<LensDetailInput> Lenses,
    IReadOnlyList<ContactDetailInput> Contacts, string Reason);

public sealed record OpticalStatusRequest(
    string Status, string? Reference, string? Notes, string Reason);

public sealed record SpectacleEyeRequest(
    decimal? Sphere, decimal? Cylinder, int? Axis, decimal? Add, decimal? Prism,
    decimal? Base, decimal? Pd);

public sealed record SpectaclePrescriptionRequest(
    DateTimeOffset IssuedOn, int? PrescriberId, SpectacleEyeRequest Right,
    SpectacleEyeRequest Left, string? Notes, string Reason);

public sealed record ContactLensPrescriptionRequest(
    DateTimeOffset IssuedOn, int? PrescriberId, string? Brand, decimal? BaseCurve,
    decimal? Diameter, decimal? RightPower, decimal? RightCylinder, int? RightAxis,
    decimal? LeftPower, decimal? LeftCylinder, int? LeftAxis,
    string? ReplacementSchedule, string? Notes, string Reason);

public sealed record VerifyPrescriptionRequest(
    string Type, long VersionId, string? Note, string Reason);

public sealed record MedicalNoteRequest(string Note, string Reason);

public sealed record CustomerWriteRequest(
    CustomerInput Input, bool ConfirmDuplicate, string Reason,
    LegacyPrescriptionCodingInput? PrescriptionCoding = null);

public sealed record RetireCustomerRequest(string Reason);

public sealed record MergeCustomersRequest(
    int SourceId, int TargetId, string? Phone, string? Email, string? FullName, string Reason);

public sealed record PrintDocumentRequest(
    bool Reprint, string Format, string? TerminalCode, string Reason);

public sealed record OpenCashSessionRequest(
    string BranchCode, string TerminalCode, decimal OpeningFloat, string Reason);

public sealed record CloseCashSessionRequest(
    decimal CountedCash, string? VarianceReason, string Reason);

public sealed record CashCountRequest(string Kind, decimal Amount, string? Reason);

public sealed record CashMovementRequest(
    string Kind, decimal Amount, string Reason, string? DestinationReference);

public sealed record FinalizeDailyCloseRequest(
    string BranchCode, DateOnly BusinessDate, string Reason);

public sealed record AddOrderDepositRequest(
    decimal Amount, string Method, string? Reference, string Reason);

public sealed record RetailLineRequest(
    string Sku, int Quantity, decimal UnitAmount, decimal DiscountAmount, string TaxCode);

public sealed record RetailTenderRequest(
    string Method, decimal Amount, string? Reference, double? OriginalPaymentLineNo = null);

public sealed record PostRetailInvoiceRequest(
    int CustomerId, string StaffCode, IReadOnlyList<RetailLineRequest> Lines,
    IReadOnlyList<RetailTenderRequest> Tenders, long? SessionId, string Reason);

public sealed record RefundLineRequest(int OriginalRowNo, int Quantity, bool Restock);

public sealed record PostRetailRefundRequest(
    string OriginalTxNumber, string StaffCode, IReadOnlyList<RefundLineRequest> Lines,
    IReadOnlyList<RetailLineRequest> Replacements, IReadOnlyList<RetailTenderRequest> RefundTenders,
    IReadOnlyList<RetailTenderRequest> SaleTenders, long? SessionId, string Reason);

public sealed record OrderLineRequest(
    string Sku, int Quantity, decimal? UnitAmount, string TaxCode, decimal DiscountAmount);

public sealed record CreateOrderRequest(
    int CustomerId, string StaffCode, string OrderNumber, IReadOnlyList<OrderLineRequest> Lines,
    decimal DepositAmount, string Reason, OrderEntryFieldsRequest? Fields = null);

public sealed record UpdateOrderRequest(
    int CustomerId, string StaffCode, IReadOnlyList<OrderLineRequest> Lines,
    decimal DepositAmount, string Reason, OrderEntryFieldsRequest? Fields = null);

public sealed record OrderEntryFieldsRequest(
    DateOnly? OrderedOn, DateOnly? DeliverOn, string? Particulars, string? Reference,
    bool Mail, bool Msd, bool Redo, bool Warranty, IReadOnlyList<OrderTenderRequest>? Tenders);

public sealed record OrderTenderRequest(
    string Method, decimal TenderAmount, decimal ExchangeRate, decimal LocalAmount, string? Reference);

public sealed record ConvertOrderRequest(
    IReadOnlyList<TenderRequest> Tenders, long? SessionId, string Reason, DateOnly? DeliverOn = null);

public sealed record TenderRequest(
    string Method, decimal Amount, string? Reference, decimal? TenderAmount = null,
    decimal ExchangeRate = 1m);

public sealed record IssueStockRequest(string Sku, string BranchCode, int Quantity, string Reason);

public sealed record CreateStockTakeRequest(string Name, string? BranchCode, string Reason);

public sealed record CreateStockTakeWorksheetRequest(string Name, string Reason);

public sealed record AddStockTakeSkusRequest(
    StockTakeSkuFilter? Filter, string Reason);

public sealed record SetStockTakeCountRequest(string Sku, double PhysicalQty, string Reason);

public sealed record SetStockTakeWorksheetStatusRequest(short Status, string Reason);

public sealed record SelectStockTakeImportRequest(
    string FileName, string Content, string Reason);

public sealed record WorksheetReasonRequest(string Reason);

public sealed record PrintStockTakeWorksheetRequest(
    string? Report, bool Reprint, string? TerminalCode, string Reason);

public sealed record TransferStockRequest(
    string Sku, string FromBranch, string ToBranch, int Quantity, string Reason);

public sealed record AdjustStockRequest(
    string Sku, string BranchCode, int QuantityDelta,
    string ReasonCode, string Reason, bool AllowNegative);

public sealed record RejectStockLineRequest(
    string Sku, string LotNo, int Quantity, decimal UnitCost,
    decimal GstAmount, decimal PstAmount, string TaxCode);

public sealed record RejectStockRequest(
    string SupplierCode, string BranchCode, string? OriginalTxNumber,
    string Reason, IReadOnlyList<RejectStockLineRequest> Lines);

public sealed record ReceiveStockLineRequest(
    string Sku, string LotNo, int Quantity, decimal UnitCost,
    decimal GstAmount, decimal PstAmount, string TaxCode,
    decimal? MarkDownAmount = null, double? MarkDownPercent = null, decimal? UnitLsp = null);

public sealed record ReceiveStockRequest(
    string SupplierCode, string BranchCode, string Reason,
    IReadOnlyList<ReceiveStockLineRequest> Lines,
    string? StaffCode = null, string? PurchaseOrderNumber = null, string? InvoiceNumber = null,
    string? Particulars = null, decimal? Freight = null, DateOnly? ReceivedOn = null);

public sealed record SaveStockReceiptLineRequest(
    string Sku, string LotNo, int Qty, decimal UnitCost,
    decimal? MarkDownAmount = null, double? MarkDownPercent = null, decimal? UnitLsp = null,
    string? TaxCode = null, decimal? GstAmount = null, decimal? PstAmount = null);

public sealed record SaveStockReceiptRequest(
    string SupplierCode, string? StaffCode, string? PurchaseOrderNumber, string? InvoiceNumber,
    string? Particulars, decimal? Freight, DateOnly? ReceivedOn,
    IReadOnlyList<SaveStockReceiptLineRequest> Lines, decimal? TaxAmount = null);

public sealed record PostStockReceiptRequest(string BranchCode);

public sealed record SaveRejectDocumentLineRequest(string Sku, int Qty, decimal UnitAmount);

public sealed record SaveRejectDocumentRequest(
    string SupplierCode, string? StaffCode, string? OriginalInvoiceNumber,
    string? Particulars, DateOnly? RejectedOn,
    IReadOnlyList<SaveRejectDocumentLineRequest> Lines);

public sealed record PostRejectDocumentRequest(string BranchCode);

public sealed record SaveAdjustmentDocumentLineRequest(
    string Sku, int QtyIncr, int QtyDecr, string Remarks);

public sealed record SaveAdjustmentDocumentRequest(
    string? StaffCode, string? ReferenceNumber, string? Particulars,
    DateOnly? AdjustedOn,
    IReadOnlyList<SaveAdjustmentDocumentLineRequest> Lines);

public sealed record PostAdjustmentDocumentRequest(string BranchCode);

public sealed record CreateSkuRequest(
    string Sku, string Name, string DepartmentCode, string ClassCode, string CategoryCode,
    string SupplierCode, string BrandCode, string? MaterialCode,
    bool LotTracked, bool RetailPriceFlag, bool WholesalePriceFlag, string Reason,
    string? Model = null, string? Color = null, string? Size = null,
    int? Bridge = null, int? Temple = null, double? Sphere = null, double? Cylinder = null,
    double? Diameter = null, double? BaseCurve = null, string? Remarks = null,
    int? ReorderLevel = null, int? ReorderQty = null);

public sealed record UpdateSkuRequest(
    string Name, string DepartmentCode, string ClassCode, string CategoryCode,
    string SupplierCode, string BrandCode, string? MaterialCode,
    bool LotTracked, bool RetailPriceFlag, bool WholesalePriceFlag, string Reason,
    string? Model = null, string? Color = null, string? Size = null,
    int? Bridge = null, int? Temple = null, double? Sphere = null, double? Cylinder = null,
    double? Diameter = null, double? BaseCurve = null, string? Remarks = null,
    int? ReorderLevel = null, int? ReorderQty = null);

public sealed record RetireSkuRequest(string Reason, bool ConfirmOnHand);

public sealed record ImportRequest(ImportKind Kind, string Csv, bool DryRun, string Reason);

public sealed record UpdatePreferencesRequest(
    string ProductName, string UserName, string? UserAddress, string OwnerName, string? OwnerAddress,
    string? GstNumber, string? PstNumber, double TaxARate, double TaxBRate, string Reason,
    string? UserPhone = null, string? UserFax = null,
    string? OwnerPhone = null, string? OwnerFax = null,
    int? UserCityCode = null, string? UserProvince = null,
    string? UserPostalCode = null, string? UserCountryCode = null,
    string? UserContactPerson = null, int? OwnerCityCode = null,
    string? OwnerProvince = null, string? OwnerPostalCode = null,
    string? OwnerCountry = null, string? OwnerContactPerson = null);

public sealed record UpdateTransactionNumberRequest(
    int NextNumber, string Description, string? Value, string? Remarks, string Reason);

public sealed record SetPricesRequest(
    decimal? RetailPrice, decimal? LeastSellingPrice, decimal? RetailMarkdownAmount,
    double? RetailMarkdownPercent, decimal? SuggestedRetailPrice,
    decimal? GradeA, decimal? GradeB, decimal? GradeC, string Reason);

public sealed record ChangeRoleRequest(string Role, string Reason);

public sealed record CreateLegacyStaffRequest(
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
    string? HomeFax,
    string? Reason);

public sealed record UpdateLegacyStaffRequest(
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
    string? HomeFax,
    string? Reason);


public sealed record SetBranchRequest(string? BranchCode, string Reason);

public sealed record BranchCodingRequest(
    string? BranchCode,
    string BranchName,
    string? ContactPerson,
    string? JobTitle,
    string? Address1,
    string? Address2,
    string? City,
    string? Province,
    string? PostalCode,
    string? Country,
    string? Phone,
    string? Fax,
    string? Reason);

public sealed record PaymentCodingRequest(
    string? Code,
    string NameLong,
    string NameShort,
    double ExchangeRate,
    decimal AlertLevel,
    string? Reason);

public sealed record CurrentUserResponse(
    string Username,
    string? DisplayName,
    string? Branch,
    IReadOnlyList<string> Permissions);

public sealed record MenuAccessPolicyRequest(
    IReadOnlyDictionary<string, bool> Values);

public sealed record RenameBranchRequest(string Name, string? ExpectedCurrentName = null);

/// <summary>Requires the Idempotency-Key header on financial endpoints.</summary>
public sealed class IdempotencyKeyFilter : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(
        EndpointFilterInvocationContext context,
        EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        var key = http.Request.Headers["Idempotency-Key"].FirstOrDefault();

        if (string.IsNullOrWhiteSpace(key))
        {
            return Results.Problem(new ProblemDetails
            {
                Type = Problems.IdempotencyKeyRequired,
                Title = "Idempotency key required",
                Status = StatusCodes.Status400BadRequest,
                Detail = "This endpoint requires an Idempotency-Key header.",
            });
        }

        return await next(context);
    }
}
