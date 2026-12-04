using EnterprisePlatform.BuildingBlocks.Infrastructure.Messaging.Outbox;
using Microsoft.Extensions.DependencyInjection;

namespace EnterprisePlatform.Testing.Factories;

/// <summary>
/// The whole host in memory on the platform database, authenticated through <c>TestAuthHandler</c>. Permissions travel
/// as the test user's roles (<c>Authorization:PermissionClaimType = roles</c>), so
/// <c>TestUser.Create("alice", "write:orders")</c> holds that permission. The outbox processors do not run in the
/// background: <see cref="PublishOutboxesAsync"/> publishes on demand.
/// </summary>
/// <typeparam name="TEntryPoint">A type of the host assembly, usually <c>Program</c>.</typeparam>
public class PlatformApplicationFactory<TEntryPoint> : TestApplicationFactory<TEntryPoint>
    where TEntryPoint : class
{
    /// <summary>
    /// Initializes a new instance of the <see cref="PlatformApplicationFactory{TEntryPoint}"/> class.
    /// </summary>
    /// <param name="connectionString">The connection string of the platform database fixture.</param>
    public PlatformApplicationFactory(string connectionString)
    {
        WithSetting("ConnectionStrings:Database", connectionString);
        WithSetting("Authorization:PermissionClaimType", "roles");
    }

    /// <inheritdoc />
    protected override void ConfigureTestServices(IServiceCollection services)
    {
        // The background processors stay off: tests publish on demand, so no pass races the assertions.
        services.PostConfigureAll<OutboxOptions>(outbox => outbox.Enabled = false);
    }

    /// <summary>
    /// Publishes every module's pending outbox messages until none is left, as the background processors would.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The number of messages published.</returns>
    public async Task<int> PublishOutboxesAsync(CancellationToken cancellationToken = default)
    {
        int total = 0;
        int published;
        do
        {
            published = 0;
            foreach (IOutboxProcessor processor in Services.GetServices<IOutboxProcessor>())
            {
                published += await processor.ProcessBatchAsync(cancellationToken);
            }

            total += published;
        }
        while (published > 0);
        return total;
    }
}
