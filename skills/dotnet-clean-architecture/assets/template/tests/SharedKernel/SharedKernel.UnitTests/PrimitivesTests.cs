using EnterprisePlatform.SharedKernel.Abstractions;

namespace EnterprisePlatform.SharedKernel.UnitTests;

// The equality and lookup rules every module relies on: a mistake here breaks EF Core change tracking and dictionaries.
public sealed class PrimitivesTests
{
    [Fact]
    public void Entity_SameTypeAndId_AreEqual()
    {
        Guid id = Guid.NewGuid();

        Assert.Equal(new Customer(id), new Customer(id));
        Assert.Equal(new Customer(id).GetHashCode(), new Customer(id).GetHashCode());
    }

    [Fact]
    public void Entity_DifferentTypesWithTheSameId_AreNotEqual()
    {
        Guid id = Guid.NewGuid();

        Assert.False(new Customer(id).Equals(new Supplier(id)));
    }

    [Fact]
    public void ValueObject_SameComponentsWithDifferentCase_AreEqual()
    {
        Assert.Equal(new EmailAddress("Ana@Example.com"), new EmailAddress("ana@example.com"));
        Assert.NotEqual(new EmailAddress("ana@example.com"), new EmailAddress("bob@example.com"));
    }

    [Fact]
    public void Enumeration_TryFromId_FindsDeclaredValuesOnly()
    {
        Assert.True(Enumeration.TryFromId(2, out Priority? high));
        Assert.Same(Priority.High, high);
        Assert.False(Enumeration.TryFromId<Priority>(99, out _));
        Assert.Equal([Priority.Low, Priority.High], Enumeration.List<Priority>());
    }

    [Fact]
    public void AggregateRoot_BrokenRule_ReturnsTheViolationAndRaisesNothing()
    {
        Customer customer = new(Guid.NewGuid());

        Result blocked = customer.Block(alreadyBlocked: true);
        Result first = customer.Block(alreadyBlocked: false);

        Assert.Equal("Customer.AlreadyBlocked", blocked.Error.Code);
        Assert.True(first.IsSuccess);
        Assert.Single(customer.DomainEvents);
        customer.ClearDomainEvents();
        Assert.Empty(customer.DomainEvents);
    }

    private sealed class Customer(Guid id) : AggregateRoot<Guid>(id)
    {
        public Result Block(bool alreadyBlocked)
        {
            Result allowed = Check(new NotBlockedRule(alreadyBlocked));
            if (allowed.IsSuccess)
            {
                Raise(new CustomerBlocked(DateTimeOffset.UnixEpoch));
            }

            return allowed;
        }
    }

    private sealed class Supplier(Guid id) : Entity<Guid>(id);

    private sealed record CustomerBlocked(DateTimeOffset OccurredAt) : DomainEvent(OccurredAt);

    private sealed class NotBlockedRule(bool alreadyBlocked) : IBusinessRule
    {
        public Error Violation => Error.Conflict("Customer.AlreadyBlocked", "The customer is already blocked.");

        public bool IsBroken() => alreadyBlocked;
    }

    private sealed class EmailAddress(string value) : ValueObject
    {
        protected override IEnumerable<object?> GetEqualityComponents()
        {
            yield return value.ToUpperInvariant();
        }
    }

    private sealed class Priority : Enumeration<Priority>
    {
        public static readonly Priority Low = new(1, nameof(Low));
        public static readonly Priority High = new(2, nameof(High));

        private Priority(int id, string name)
            : base(id, name)
        {
        }
    }
}
