using System.Text.Json.Serialization;
using Auth0.AspNetCore.Authentication.Api.DPoP;
using MyApp.Identity;
using Sample.Orders;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

builder.Services.AddProblemDetails();
builder.Services.AddValidation();
builder.Services.AddHealthChecks();

// Strict JSON as in dotnet-owasp-security: unknown and duplicate members, numbers in strings and deep nesting are
// rejected.
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow;
    options.SerializerOptions.AllowDuplicateProperties = false;
    options.SerializerOptions.RespectNullableAnnotations = true;
    options.SerializerOptions.RespectRequiredConstructorParameters = true;
    options.SerializerOptions.NumberHandling = JsonNumberHandling.Strict;
    options.SerializerOptions.MaxDepth = 32;
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false));
});

// Auth0 access tokens for one API; every endpoint requires a user of a configured app unless it calls AllowAnonymous()
// or states its own requirement. Register it after any other code that sets the fallback or default policy.
// DPoP-bound tokens (mobile apps) are opt-in per environment: Auth0:DPoP:Mode = Allowed, later Required.
DPoPModes? dpopMode = builder.Configuration.GetValue<DPoPModes?>("Auth0:DPoP:Mode");
builder.Services.AddAuth0Api(
    builder.Configuration.GetSection("Auth0"),
    dpopMode is { } mode and not DPoPModes.Disabled ? dpop => dpop.Mode = mode : null);

WebApplication app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseAuthentication();
app.UseAuthorization();

// Probes as in dotnet-resilience: the orchestrator calls them without a token.
app.MapHealthChecks("/health/live", new() { Predicate = _ => false }).AllowAnonymous();
app.MapHealthChecks("/health/ready", new() { Predicate = check => check.Tags.Contains("ready") }).AllowAnonymous();
app.MapOrderEndpoints();

app.Run();
