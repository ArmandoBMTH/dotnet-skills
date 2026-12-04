namespace EnterprisePlatform.SharedKernel.Primitives;

/// <summary>
/// An object defined by its identity: two entities are equal when they have the same type and identifier.
/// </summary>
/// <typeparam name="TId">The identifier, usually a strongly typed <c>readonly record struct</c> such as <c>OrderId</c>.</typeparam>
public abstract class Entity<TId> : IEquatable<Entity<TId>>
    where TId : notnull
{
    /// <summary>
    /// Initializes a new instance of the <see cref="Entity{TId}"/> class.
    /// </summary>
    /// <param name="id">The identifier, assigned by the domain (never by the database).</param>
    protected Entity(TId id) => Id = id;

    /// <summary>
    /// Initializes a new instance of the <see cref="Entity{TId}"/> class for EF Core materialization.
    /// </summary>
    protected Entity() => Id = default!;

    /// <summary>
    /// Gets the identifier.
    /// </summary>
    public TId Id { get; private init; }

    /// <summary>
    /// Compares two entities by type and identifier.
    /// </summary>
    /// <param name="left">The first entity.</param>
    /// <param name="right">The second entity.</param>
    /// <returns><see langword="true"/> when both are the same entity.</returns>
    public static bool operator ==(Entity<TId>? left, Entity<TId>? right) => Equals(left, right);

    /// <summary>
    /// Compares two entities by type and identifier.
    /// </summary>
    /// <param name="left">The first entity.</param>
    /// <param name="right">The second entity.</param>
    /// <returns><see langword="true"/> when they are different entities.</returns>
    public static bool operator !=(Entity<TId>? left, Entity<TId>? right) => !Equals(left, right);

    /// <inheritdoc />
    public bool Equals(Entity<TId>? other) =>
        other is not null && (ReferenceEquals(this, other) || (other.GetType() == GetType() && EqualityComparer<TId>.Default.Equals(Id, other.Id)));

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is Entity<TId> other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(GetType(), Id);
}
