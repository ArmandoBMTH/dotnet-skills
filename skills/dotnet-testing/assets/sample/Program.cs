using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Http.Resilience;
using Sample.Bookings;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

builder.Services.AddProblemDetails();
builder.Services.AddSingleton(TimeProvider.System);
// Claims keep their token names (sub, roles), as in the JWT baseline of dotnet-owasp-security; issuer, audience and keys
// come from the Authentication:Schemes:Bearer configuration section.
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
{
    options.MapInboundClaims = false;
    options.TokenValidationParameters.NameClaimType = "sub";
    options.TokenValidationParameters.RoleClaimType = "roles";
});
builder.Services.AddAuthorization();

// Bounded retries and the standard outbound handler, as in entity-framework-core and dotnet-resilience. An outage of the
// directory surfaces as an exception; the 503 handler of dotnet-resilience turns it into 503 with Retry-After.
builder.Services.AddDbContext<BookingsDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("Bookings"), npgsql => npgsql
        .EnableRetryOnFailure(maxRetryCount: 3, maxRetryDelay: TimeSpan.FromSeconds(5), errorCodesToAdd: null)));
builder.Services.AddHttpClient<RoomDirectoryClient>(client =>
        client.BaseAddress = new Uri(builder.Configuration["RoomDirectory:BaseUrl"]
            ?? throw new InvalidOperationException("RoomDirectory:BaseUrl is not configured.")))
    .AddStandardResilienceHandler(options => options.Retry.DisableFor(HttpMethod.Post, HttpMethod.Patch));

WebApplication app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseAuthentication();
app.UseAuthorization();

app.MapBookings();

await app.RunAsync();
