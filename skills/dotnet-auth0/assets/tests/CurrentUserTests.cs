using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using MyApp.Identity.Authorization;

namespace MyApp.Identity.Tests;

public sealed class CurrentUserTests
{
    private const string Namespace = "https://myapp.example.com/";

    private static readonly Auth0AuthorizationOptions s_options = CreateOptions();

    [Fact]
    public void From_Rfc9068Token_ReadsTheClientFromClientId()
    {
        CurrentUser user = CurrentUser.From(Principal(("sub", "auth0|1"), ("client_id", "ios-app-client")), s_options)!;

        Assert.Equal(("ios-app-client", ApiClientKind.MobileApp), (user.ClientId, user.ClientKind));
    }

    [Fact]
    public void From_NamespacedClaims_ExposesRolesAndMetadata()
    {
        CurrentUser user = CurrentUser.From(
            Principal(("sub", "auth0|1"), ("azp", "web-bff-client"), (Namespace + "roles", "viewer"), (Namespace + "tenant_id", "42")),
            s_options)!;

        Assert.Equal(["viewer"], user.Roles);
        Assert.Equal(["read:orders"], user.Permissions);
        Assert.Equal("42", user.Metadata("tenant_id"));
    }

    [Fact]
    public void From_AnonymousPrincipal_ReturnsNull()
    {
        Assert.Null(CurrentUser.From(new ClaimsPrincipal(new ClaimsIdentity()), s_options));
    }

    [Fact]
    public async Task PermissionHandler_MachineTokenWithPermissions_DoesNotSucceed()
    {
        // Machines have no user: even a permissions claim does not satisfy a user permission.
        ClaimsPrincipal machine = Principal(("sub", "sync-service-client@clients"), ("azp", "sync-service-client"), ("gty", "client-credentials"), ("permissions", "read:orders"));
        PermissionRequirement requirement = new("read:orders");
        AuthorizationHandlerContext context = new([requirement], machine, resource: null);

        await new PermissionAuthorizationHandler(Options.Create(s_options)).HandleAsync(context);

        Assert.False(context.HasSucceeded);
    }

    private static ClaimsPrincipal Principal(params (string Type, string Value)[] claims) =>
        new(new ClaimsIdentity(claims.Select(claim => new Claim(claim.Type, claim.Value)), authenticationType: "Test"));

    private static Auth0AuthorizationOptions CreateOptions()
    {
        Auth0AuthorizationOptions options = new() { ClaimsNamespace = Namespace };
        options.Clients["web-bff-client"] = ApiClientKind.WebBackendForFrontend;
        options.Clients["ios-app-client"] = ApiClientKind.MobileApp;
        options.Clients["sync-service-client"] = ApiClientKind.MachineToMachine;
        options.RolePermissions["viewer"] = ["read:orders"];
        return options;
    }
}
