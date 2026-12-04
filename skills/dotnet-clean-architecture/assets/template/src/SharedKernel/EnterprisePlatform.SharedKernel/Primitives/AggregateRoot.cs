namespace EnterprisePlatform.SharedKernel.Primitives;

/// <summary>
/// The entry point of a consistency boundary: it is loaded and saved as a whole, keeps its rules, and raises domain
/// events. Other aggregates are referenced by identifier only.
/// </summary>
/// <typeparam name="TId">The identifier type.</typeparam>
public abstract class AggregateRoot<TId> : Entity<TId>, IAggregateRoot
    where TId : notnull
{
    private readonly List<IDomainEvent> _domainEvents = [];

    /// <summary>
    /// Initializes a new instance of the <see cref="AggregateRoot{TId}"/> class.
    /// </summary>
    /// <param name="id">The identifier.</param>
    protected AggregateRoot(TId id)
        : base(id)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="AggregateRoot{TId}"/> class for EF Core materialization.
    /// </summary>
    protected AggregateRoot()
    {
    }

    /// <inheritdoc />
    public IReadOnlyCollection<IDomainEvent> DomainEvents => _domainEvents.AsReadOnly();

    /// <inheritdoc />
    public void ClearDomainEvents() => _domainEvents.Clear();

    /// <summary>
    /// Evaluates a business rule.
    /// </summary>
    /// <param name="rule">The rule.</param>
    /// <returns>Success, or the rule's error when it is broken.</returns>
    protected static Result Check(IBusinessRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);
        return rule.IsBroken() ? rule.Violation : Result.Success();
    }

    /// <summary>
    /// Records a domain event, dispatched in the same transaction when the module saves its changes.
    /// </summary>
    /// <param name="domainEvent">The event.</param>
    protected void Raise(IDomainEvent domainEvent) => _domainEvents.Add(domainEvent);
}
