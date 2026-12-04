using System.Security.Cryptography;
using System.Text.Json;
using EnterprisePlatform.BuildingBlocks.Application.Abstractions.Idempotency;
using EnterprisePlatform.BuildingBlocks.Application.Abstractions.Identity;
using EnterprisePlatform.BuildingBlocks.Application.Abstractions.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace EnterprisePlatform.BuildingBlocks.Application.Behaviors;

/// <summary>
/// Runs an <see cref="IIdempotentCommand"/> once per idempotency key and caller, and returns the first successful response
/// to repeated requests. Keys are scoped per command type, tenant and caller, so two callers never share a record; an
/// invalid key is <see cref="IdempotencyErrors.KeyRequired"/>. Failures release the key, so the client can retry.
/// Requests without the marker pass through, and the store is resolved only for them. The store is not transactional
/// with the database: when a duplicate must also be impossible in the data, add a unique key to the write (or the
/// verified commits of <c>dotnet-resilience</c>).
/// </summary>
/// <typeparam name="TRequest">The command or query.</typeparam>
/// <typeparam name="TResponse">The value returned on success; it must serialize with System.Text.Json.</typeparam>
/// <param name="services">The request's services, to resolve the store only when needed.</param>
/// <param name="options">The timeouts.</param>
/// <param name="logger">The logger.</param>
public sealed class IdempotencyBehavior<TRequest, TResponse>(
    IServiceProvider services,
    IOptions<IdempotencyBehaviorOptions> options,
    ILogger<IdempotencyBehavior<TRequest, TResponse>> logger) : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
{
    /// <inheritdoc />
    public async Task<Result<TResponse>> HandleAsync(TRequest request, RequestPipelineStep<TResponse> nextStep, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(nextStep);
        if (request is not IIdempotentCommand idempotent)
        {
            return await nextStep(cancellationToken).ConfigureAwait(false);
        }

        if (!IsValidKey(idempotent.IdempotencyKey))
        {
            return IdempotencyErrors.KeyRequired;
        }

        IIdempotencyStore store = services.GetService<IIdempotencyStore>()
            ?? throw new InvalidOperationException($"{typeof(TRequest).Name} is idempotent but no IIdempotencyStore is registered.");

        // Segments of [A-Za-z0-9._-] only (the Valkey keyspace of dotnet-redis-patterns): the type name plus a hash of its
        // full name, and the client's key plus a hash of the tenant and caller.
        string scope = $"{typeof(TRequest).Name}.{Hash(typeof(TRequest).FullName!, 16)}";
        string caller = $"{services.GetService<ITenantContext>()?.TenantId}\n{services.GetService<ICurrentUser>()?.Id}";
        string key = $"{idempotent.IdempotencyKey}.{Hash(caller, 32)}";
        string fingerprint = Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(request)));
        IdempotencyCheck check = await store
            .BeginAsync(scope, key, fingerprint, options.Value.ProcessingTimeout, cancellationToken)
            .ConfigureAwait(false);

        switch (check.Status)
        {
            case IdempotencyStatus.Completed:
                // Stored by this behavior: anything else in the record is an error (strict options of .NET 10).
                return JsonSerializer.Deserialize<TResponse>(check.StoredResponse!, JsonSerializerOptions.Strict)!;
            case IdempotencyStatus.InProgress:
                return IdempotencyErrors.InProgress;
            case IdempotencyStatus.KeyReused:
                return IdempotencyErrors.KeyReused;
        }

        string attempt = check.AttemptToken!;
        Result<TResponse> result;
        try
        {
            result = await nextStep(cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            await store.AbandonAsync(scope, key, fingerprint, attempt).ConfigureAwait(false);
            throw;
        }

        if (result.IsFailure)
        {
            await store.AbandonAsync(scope, key, fingerprint, attempt).ConfigureAwait(false);
            return result;
        }

        bool completed = await store
            .CompleteAsync(scope, key, fingerprint, attempt, JsonSerializer.Serialize(result.Value), options.Value.Retention)
            .ConfigureAwait(false);
        if (!completed)
        {
            BehaviorLog.IdempotencyRecordExpired(logger, scope);
        }

        return result;
    }

    // The format of dotnet-resilience and dotnet-input-validation: 16 to 64 characters of [A-Za-z0-9_-].
    private static bool IsValidKey(string? key) =>
        key is { Length: >= 16 and <= 64 } && key.All(character => char.IsAsciiLetterOrDigit(character) || character is '_' or '-');

    private static string Hash(string value, int length) =>
        Convert.ToHexStringLower(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(value)))[..length];
}
