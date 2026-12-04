using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace MyApp.ServerSentEvents;

/// <summary>
/// Registers the server-sent event services.
/// </summary>
public static class SseServiceCollectionExtensions
{
    // The longest delay a timer accepts (about 49.7 days).
    private static readonly TimeSpan s_maxTimerDelay = TimeSpan.FromMilliseconds(uint.MaxValue - 1);

    extension(IServiceCollection services)
    {
        /// <summary>
        /// Registers <see cref="SseConnectionPolicy"/> with validated <see cref="SseStreamOptions"/>, <see cref="SseMetrics"/>
        /// and <see cref="TimeProvider.System"/> when no clock is registered.
        /// </summary>
        /// <param name="configure">An optional change to the default options.</param>
        /// <returns>The same service collection, for chaining.</returns>
        public IServiceCollection AddServerSentEvents(Action<SseStreamOptions>? configure = null)
        {
            services.AddMetrics();
            services.TryAddSingleton(TimeProvider.System);
            services.TryAddSingleton<SseConnectionPolicy>();
            services.TryAddSingleton<SseMetrics>();
            services.AddOptions<SseStreamOptions>()
                .Configure(options => configure?.Invoke(options))
                .Validate(
                    options => options.HeartbeatInterval > TimeSpan.Zero
                        && ((options.MaxConnectionLifetime > TimeSpan.Zero && options.MaxConnectionLifetime <= s_maxTimerDelay)
                            || options.MaxConnectionLifetime == Timeout.InfiniteTimeSpan)
                        && options.ReconnectionDelay >= TimeSpan.Zero
                        && options.ReconnectionJitter >= TimeSpan.Zero
                        && !string.IsNullOrWhiteSpace(options.HeartbeatEventType),
                    "SseStreamOptions: the heartbeat interval and the lifetime (at most about 49 days, or infinite) must be positive and the delays non-negative.")
                .ValidateOnStart();
            return services;
        }

        /// <summary>
        /// Registers one named stream as a keyed singleton <see cref="SseEventHub"/>; inject it with
        /// <c>[FromKeyedServices(name)]</c>. Call <see cref="AddServerSentEvents"/> as well.
        /// </summary>
        /// <param name="name">The stream name, also the <c>sse.stream</c> metric tag, for example <c>orders</c>.</param>
        /// <param name="configure">An optional change to the default hub options.</param>
        /// <returns>The same service collection, for chaining.</returns>
        public IServiceCollection AddSseEventHub(string name, Action<SseEventHubOptions>? configure = null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(name);
            services.AddOptions<SseEventHubOptions>(name)
                .Configure(options => configure?.Invoke(options))
                .Validate(
                    options => options.ReplayCapacity > 0 && options.SubscriberBufferCapacity > 0,
                    "SseEventHubOptions: the replay and subscriber buffer capacities must be positive.")
                .ValidateOnStart();
            services.AddKeyedSingleton(name, static (provider, key) =>
            {
                string streamName = (string)key!;
                SseEventHub hub = new(provider.GetRequiredService<IOptionsMonitor<SseEventHubOptions>>().Get(streamName));
                provider.GetRequiredService<SseMetrics>().Track(streamName, hub);
                return hub;
            });
            return services;
        }
    }
}
