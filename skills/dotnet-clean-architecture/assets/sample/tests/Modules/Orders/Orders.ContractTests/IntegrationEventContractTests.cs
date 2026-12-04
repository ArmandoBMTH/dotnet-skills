using System.Text.Json;
using EnterprisePlatform.BuildingBlocks.Infrastructure.Messaging.Outbox;
using EnterprisePlatform.Modules.Orders.Contracts.IntegrationEvents.V1;

namespace EnterprisePlatform.Modules.Orders.ContractTests;

// Other modules (and, once extracted, other services) read these events from the outbox. A renamed or removed member
// breaks them silently, so the stored shape of V1 is pinned here; a breaking change belongs in a V2 type.
public sealed class IntegrationEventContractTests
{
    [Fact]
    public void OrderCreatedV1_StoredInTheOutbox_KeepsItsShape()
    {
        OrderCreatedIntegrationEvent created = new(
            Guid.Parse("0196a2f0-0000-7000-8000-000000000001"),
            new DateTimeOffset(2030, 1, 7, 9, 0, 0, TimeSpan.Zero),
            Guid.Parse("0196a2f0-0000-7000-8000-000000000002"),
            [new OrderCreatedLine(Guid.Parse("0196a2f0-0000-7000-8000-000000000003"), 2)]);

        OutboxMessage message = OutboxMessage.From(created);

        Assert.Equal(
            """{"id":"0196a2f0-0000-7000-8000-000000000001","occurredAt":"2030-01-07T09:00:00+00:00","orderId":"0196a2f0-0000-7000-8000-000000000002","lines":[{"productId":"0196a2f0-0000-7000-8000-000000000003","quantity":2}]}""",
            message.Content);
        OrderCreatedIntegrationEvent restored = Assert.IsType<OrderCreatedIntegrationEvent>(message.ToEvent());
        Assert.Equal(created.Lines, restored.Lines);
        Assert.Equal(created with { Lines = restored.Lines }, restored);
    }

    [Fact]
    public void OrderCancelledV1_StoredInTheOutbox_KeepsItsShape()
    {
        OrderCancelledIntegrationEvent cancelled = new(Guid.Empty, DateTimeOffset.UnixEpoch, Guid.Empty);

        using JsonDocument stored = JsonDocument.Parse(OutboxMessage.From(cancelled).Content);

        Assert.Equal(["id", "occurredAt", "orderId"], stored.RootElement.EnumerateObject().Select(member => member.Name));
    }
}
