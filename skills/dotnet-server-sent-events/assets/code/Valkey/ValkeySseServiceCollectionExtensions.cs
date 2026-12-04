using StackExchange.Redis;

namespace MyApp.ServerSentEvents.Valkey;

/// <summary>
/// Registers a Valkey backplane for a named stream.
/// </summary>
public static class ValkeySseServiceCollectionExtensions
{
    extension(IServiceCollection services)
    {
        /// <summary>
        /// Registers a keyed <see cref="ValkeySseBackplane"/> for the stream registered with <c>AddSseEventHub(name)</c>, and
        /// runs it as a hosted service. Publishers inject it with <c>[FromKeyedServices(name)]</c>. Requires a registered
        /// <see cref="IConnectionMultiplexer"/>. It also sets <see cref="SseEventHubOptions.IsAfter"/> of that hub to the
        /// order of stream identifiers.
        /// </summary>
        /// <remarks>
        /// The backplane is also an <c>IHealthCheck</c>: register it as a readiness check, so an instance receives streams
        /// only after its first read of Valkey.
        /// </remarks>
        /// <param name="name">The stream name used with <c>AddSseEventHub</c>.</param>
        /// <param name="configure">Sets the stream key, the notification channel and the limits.</param>
        /// <returns>The same service collection, for chaining.</returns>
        public IServiceCollection AddValkeySseBackplane(string name, Action<ValkeySseBackplaneOptions> configure)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(name);
            ArgumentNullException.ThrowIfNull(configure);
            ValkeySseBackplaneOptions options = new();
            configure(options);
            ArgumentException.ThrowIfNullOrWhiteSpace(options.StreamKey, nameof(configure));
            ArgumentException.ThrowIfNullOrWhiteSpace(options.NotificationChannel, nameof(configure));
            ArgumentOutOfRangeException.ThrowIfLessThan(options.MaxStreamLength, 1, nameof(configure));
            ArgumentOutOfRangeException.ThrowIfLessThan(options.ReadBatchSize, 1, nameof(configure));
            ArgumentOutOfRangeException.ThrowIfLessThan(options.MaxEventBytes, 1, nameof(configure));
            ArgumentOutOfRangeException.ThrowIfLessThan(options.BackfillCount, 0, nameof(configure));
            ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(options.PollInterval, TimeSpan.Zero, nameof(configure));

            // Stream identifiers are ordered: a client ahead of this instance skips what it has instead of resetting.
            services.Configure<SseEventHubOptions>(name, hubOptions => hubOptions.IsAfter ??= ValkeyStreamId.IsAfter);
            services.AddKeyedSingleton(name, (provider, key) => new ValkeySseBackplane(
                provider.GetRequiredService<IConnectionMultiplexer>(),
                provider.GetRequiredKeyedService<SseEventHub>(key),
                options,
                provider.GetRequiredService<TimeProvider>(),
                provider.GetRequiredService<ILogger<ValkeySseBackplane>>()));
            services.AddSingleton<IHostedService>(provider => provider.GetRequiredKeyedService<ValkeySseBackplane>(name));
            return services;
        }
    }
}
