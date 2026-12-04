using System.Net.Http.Headers;
using System.Net.ServerSentEvents;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MyApp.ServerSentEvents.Tests;

/// <summary>
/// Hosts the sample order stream in memory, with a test authentication scheme that reads the user from a header.
/// </summary>
public sealed class OrdersAppFactory : WebApplicationFactory<Program>
{
    public const string UserHeader = "X-Test-User";

    /// <summary>
    /// Opens the order stream as a user and returns the response and its parsed events.
    /// </summary>
    public async Task<StreamConnection> OpenStreamAsync(string? userId, string? lastEventIdHeader = null, string? query = null)
    {
        HttpClient client = CreateClient();
        using HttpRequestMessage request = new(HttpMethod.Get, "/api/orders/events" + query);

        // What a browser EventSource sends: errors before the stream do not get a negotiated Problem Details body.
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
        if (userId is not null)
        {
            request.Headers.Add(UserHeader, userId);
        }

        if (lastEventIdHeader is not null)
        {
            request.Headers.Add(LastEventId.HeaderName, lastEventIdHeader);
        }

        // The headers must arrive at once (the immediate first event); a stream that withholds them fails the test.
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        HttpResponseMessage response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
        return new StreamConnection(client, response);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureTestServices(services =>
        {
            services.AddAuthentication().AddScheme<AuthenticationSchemeOptions, HeaderAuthenticationHandler>("Test", _ => { });
            services.PostConfigure<AuthenticationOptions>(options =>
            {
                options.DefaultScheme = "Test";
                options.DefaultAuthenticateScheme = "Test";
                options.DefaultChallengeScheme = "Test";
                options.DefaultForbidScheme = "Test";
            });
        });
    }

    /// <summary>
    /// An open stream response; disposing it closes the connection, as a client that goes away.
    /// </summary>
    public sealed class StreamConnection(HttpClient client, HttpResponseMessage response) : IAsyncDisposable
    {
        private IAsyncEnumerator<SseItem<string>>? _events;

        public HttpResponseMessage Response => response;

        /// <summary>
        /// Reads the next event, failing the test if none arrives within five seconds.
        /// </summary>
        public async Task<SseItem<string>> NextAsync(bool skipHeartbeats = true)
        {
            using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(5));
            _events ??= SseParser.Create(await response.Content.ReadAsStreamAsync(timeout.Token))
                .EnumerateAsync(TestContext.Current.CancellationToken)
                .GetAsyncEnumerator(TestContext.Current.CancellationToken);
            while (true)
            {
                Assert.True(await _events.MoveNextAsync().AsTask().WaitAsync(timeout.Token), "The stream ended.");
                if (!skipHeartbeats || _events.Current.EventType != "heartbeat")
                {
                    return _events.Current;
                }
            }
        }

        public async ValueTask DisposeAsync()
        {
            if (_events is not null)
            {
                await _events.DisposeAsync();
            }

            response.Dispose();
            client.Dispose();
        }
    }

    private sealed class HeaderAuthenticationHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            string? userId = Request.Headers[UserHeader];
            if (string.IsNullOrEmpty(userId))
            {
                return Task.FromResult(AuthenticateResult.NoResult());
            }

            ClaimsIdentity identity = new([new Claim(ClaimTypes.NameIdentifier, userId)], Scheme.Name);
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name)));
        }
    }
}
