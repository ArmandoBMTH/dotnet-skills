using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.Cookies;
using MyApp.ServerSentEvents;
using Sample.Orders;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

builder.Services.AddProblemDetails();

// Browsers cannot set headers on an EventSource: the session cookie authenticates the stream (sign-in is not shown).
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(options =>
{
    options.Cookie.Name = "__Host-session";
    options.Cookie.HttpOnly = true;
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    options.Cookie.SameSite = SameSiteMode.Lax;
});
builder.Services.AddAuthorization();
builder.Services.AddRequestTimeouts(options => options.DefaultPolicy = new() { Timeout = TimeSpan.FromSeconds(30) });

// One open stream holds one permit until it ends: this caps the open streams per user. The sample stays standalone; with
// the dotnet-problem-details kit, also set options.OnRejected = RateLimiterProblemDetails.OnRejectedAsync.
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy(OrderEndpoints.StreamConnectionsPolicy, context =>
        RateLimitPartition.GetConcurrencyLimiter(
            context.User.FindFirstValue("sub") ?? context.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "anonymous",
            _ => new ConcurrencyLimiterOptions { PermitLimit = 3, QueueLimit = 0 }));
});

builder.Services.AddServerSentEvents();
builder.Services.AddSseEventHub(OrderEndpoints.StreamName, options => options.ReplayCapacity = 2048);
builder.Services.AddSingleton<OrderStatusNotifier>();

WebApplication app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseAuthentication();
app.UseAuthorization();
app.UseRequestTimeouts();
app.UseRateLimiter();

app.MapOrders();

app.Run();
