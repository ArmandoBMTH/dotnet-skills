using System.ComponentModel.DataAnnotations;
using MyApp.Identity;
using MyApp.Identity.Authorization;

namespace Sample.Orders;

/// <summary>
/// Endpoints grouped by who may call them: any signed-in user, the web backend for frontend, the mobile apps, a role, or
/// a machine client.
/// </summary>
public static class OrderEndpoints
{
    extension(IEndpointRouteBuilder endpoints)
    {
        /// <summary>
        /// Maps the sample endpoints.
        /// </summary>
        /// <returns>The same builder, for chaining.</returns>
        public IEndpointRouteBuilder MapOrderEndpoints()
        {
            // Users of any configured app (web or mobile); machines are excluded.
            RouteGroupBuilder api = endpoints.MapGroup("/api")
                .RequireClient(ApiClientKind.WebBackendForFrontend, ApiClientKind.MobileApp);

            api.MapGet("/me", (CurrentUser user) => TypedResults.Ok(UserProfile.From(user)));
            api.MapGet("/orders", () => TypedResults.Ok(Array.Empty<OrderSummary>())).RequirePermission("read:orders");
            api.MapPost("/orders", (CreateOrder order, CurrentUser user) =>
                    TypedResults.Created($"/api/orders/{Guid.CreateVersion7()}", new OrderSummary(order.Reference, user.Id)))
                .RequirePermission("create:orders");
            api.MapGet("/admin/audit", () => TypedResults.Ok(Array.Empty<string>())).RequireAnyRole("admin");

            // Only the Next.js backend for frontend: pages that exist only on the web.
            endpoints.MapGroup("/api/web").RequireClient(ApiClientKind.WebBackendForFrontend)
                .MapGet("/dashboard", (CurrentUser user) => TypedResults.Ok(new Dashboard(user.Id)))
                .RequirePermission("read:dashboard");

            // Only the iOS and Android apps: push notification devices.
            endpoints.MapGroup("/api/mobile").RequireClient(ApiClientKind.MobileApp)
                .MapPost("/devices", (RegisterDevice device, CurrentUser user) => TypedResults.NoContent());

            // Only machine clients with a granted scope.
            endpoints.MapPost("/api/machine/orders/sync", () => TypedResults.Accepted((string?)null))
                .RequireClient(ApiClientKind.MachineToMachine)
                .RequireMachineScope("sync:orders");

            // No requirement of its own: the fallback policy requires a user of a configured user application.
            endpoints.MapGet("/api/catalog", () => TypedResults.Ok(Array.Empty<string>()));

            // A plain RequireAuthorization() uses the default policy, which the kit sets to the same rule.
            endpoints.MapGet("/api/announcements", () => TypedResults.Ok(Array.Empty<string>())).RequireAuthorization();
            return endpoints;
        }
    }
}

/// <summary>
/// What the API knows about the caller.
/// </summary>
/// <param name="Id">The Auth0 user identifier.</param>
/// <param name="Client">The kind of client application.</param>
/// <param name="Roles">The roles.</param>
/// <param name="Permissions">The effective permissions.</param>
/// <param name="Email">The email address, when the post-login Action adds it.</param>
public sealed record UserProfile(string Id, ApiClientKind? Client, IReadOnlyCollection<string> Roles, IReadOnlyCollection<string> Permissions, string? Email)
{
    /// <summary>
    /// Builds the profile of the current user.
    /// </summary>
    /// <param name="user">The current user.</param>
    /// <returns>The profile.</returns>
    public static UserProfile From(CurrentUser user)
    {
        ArgumentNullException.ThrowIfNull(user);
        return new(user.Id, user.ClientKind, [.. user.Roles.Order(StringComparer.Ordinal)], [.. user.Permissions.Order(StringComparer.Ordinal)], user.Email);
    }
}

/// <summary>
/// An order in a list.
/// </summary>
/// <param name="Reference">The order reference.</param>
/// <param name="CreatedBy">The Auth0 identifier of the user who created it.</param>
public sealed record OrderSummary(string Reference, string CreatedBy);

/// <summary>
/// The request to create an order.
/// </summary>
/// <param name="Reference">The order reference.</param>
public sealed record CreateOrder([Required, StringLength(64, MinimumLength = 1)] string Reference);

/// <summary>
/// The web dashboard.
/// </summary>
/// <param name="UserId">The Auth0 user identifier.</param>
public sealed record Dashboard(string UserId);

/// <summary>
/// The request to register a device for push notifications.
/// </summary>
/// <param name="DeviceToken">The push token of the device.</param>
public sealed record RegisterDevice([Required, StringLength(4096, MinimumLength = 1)] string DeviceToken);
