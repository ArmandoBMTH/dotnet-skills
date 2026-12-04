using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using EnterprisePlatform.BuildingBlocks.Application.Abstractions.Events;

namespace EnterprisePlatform.BuildingBlocks.Infrastructure.Messaging.Outbox;

/// <summary>
/// An integration event stored in the publishing module's schema, in the same transaction as the change that produced it.
/// </summary>
public sealed class OutboxMessage
{
    /// <summary>
    /// The maximum length of <see cref="Type"/>.
    /// </summary>
    public const int TypeMaxLength = 300;

    /// <summary>
    /// The maximum length of <see cref="Error"/>.
    /// </summary>
    public const int ErrorMaxLength = 2000;

    /// <summary>
    /// The length of a W3C <c>traceparent</c>.
    /// </summary>
    public const int TraceParentMaxLength = 55;

    private static readonly ConcurrentDictionary<string, Type?> s_types = new(StringComparer.Ordinal);

    // The message format of dotnet-input-validation (messaging): camelCase, bounded depth, and a tolerant reader (unknown
    // members ignored), so a consumer reads events of a newer V1 that added optional members.
    private static readonly JsonSerializerOptions s_json = new(JsonSerializerDefaults.Web) { MaxDepth = 32 };

    /// <summary>
    /// Gets the event identifier (the outbox message has the same identifier).
    /// </summary>
    public Guid Id { get; init; }

    /// <summary>
    /// Gets the event type's full name. It survives moving the type to another assembly (a module extracted to a service);
    /// renaming the namespace of a published version needs pending rows to drain first.
    /// </summary>
    public required string Type { get; init; }

    /// <summary>
    /// Gets the event serialized as JSON.
    /// </summary>
    public required string Content { get; init; }

    /// <summary>
    /// Gets when the event happened.
    /// </summary>
    public DateTimeOffset OccurredAt { get; init; }

    /// <summary>
    /// Gets the W3C <c>traceparent</c> of the request that produced the event, to link its delivery to that trace
    /// (<c>dotnet-opentelemetry</c>).
    /// </summary>
    public string? TraceParent { get; init; }

    /// <summary>
    /// Gets when the event was published, or <see langword="null"/> while pending.
    /// </summary>
    public DateTimeOffset? ProcessedAt { get; init; }

    /// <summary>
    /// Gets until when an instance holds the message; another instance takes it after that.
    /// </summary>
    public DateTimeOffset? LockedUntil { get; init; }

    /// <summary>
    /// Gets the number of failed publications. At the maximum the message is dead-lettered: it waits for an operator.
    /// </summary>
    public int Attempts { get; init; }

    /// <summary>
    /// Gets when the next attempt may run after a failure (exponential backoff with jitter).
    /// </summary>
    public DateTimeOffset? NextAttemptAt { get; init; }

    /// <summary>
    /// Gets the last failure (exception type and message, truncated).
    /// </summary>
    public string? Error { get; init; }

    /// <summary>
    /// Creates the message of an event.
    /// </summary>
    /// <param name="integrationEvent">The event.</param>
    /// <returns>The pending message.</returns>
    public static OutboxMessage From(IIntegrationEvent integrationEvent)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        Type type = integrationEvent.GetType();
        return new OutboxMessage
        {
            Id = integrationEvent.Id,
            Type = type.FullName!,
            Content = JsonSerializer.Serialize(integrationEvent, type, s_json),
            OccurredAt = integrationEvent.OccurredAt,
            TraceParent = Activity.Current is { IdFormat: ActivityIdFormat.W3C } activity ? activity.Id : null,
        };
    }

    /// <summary>
    /// Restores the event. Only types that implement <see cref="IIntegrationEvent"/> are accepted, so stored content can
    /// never instantiate another type.
    /// </summary>
    /// <returns>The event.</returns>
    /// <exception cref="InvalidOperationException">The type is unknown or not an integration event.</exception>
    public IIntegrationEvent ToEvent()
    {
        Type? type = s_types.GetOrAdd(Type, FindEventType);
        if (type is null)
        {
            throw new InvalidOperationException($"Outbox message {Id} has an unknown event type '{Type}'.");
        }

        // The type check above is what keeps stored content from choosing what to instantiate.
        return (IIntegrationEvent)(JsonSerializer.Deserialize(Content, type, s_json)
            ?? throw new InvalidOperationException($"Outbox message {Id} has empty content."));
    }

    // Allow-list: only loaded types that implement IIntegrationEvent, found by full name; stored content never chooses
    // an arbitrary type to instantiate.
    private static Type? FindEventType(string fullName) => AppDomain.CurrentDomain.GetAssemblies()
        .Where(assembly => !assembly.IsDynamic)
        .Select(assembly => assembly.GetType(fullName, throwOnError: false))
        .FirstOrDefault(type => type is not null && typeof(IIntegrationEvent).IsAssignableFrom(type) && !type.IsAbstract);
}
