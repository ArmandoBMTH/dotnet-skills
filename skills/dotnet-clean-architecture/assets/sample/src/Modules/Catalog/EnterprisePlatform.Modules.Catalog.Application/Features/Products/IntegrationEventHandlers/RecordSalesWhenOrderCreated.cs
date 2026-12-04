using EnterprisePlatform.BuildingBlocks.Application.Abstractions.Events;
using EnterprisePlatform.Modules.Catalog.Application.Abstractions.Persistence;
using EnterprisePlatform.Modules.Catalog.Domain.Products;
using EnterprisePlatform.Modules.Catalog.Domain.Products.Repositories;
using EnterprisePlatform.Modules.Orders.Contracts.IntegrationEvents.V1;

namespace EnterprisePlatform.Modules.Catalog.Application.Features.Products.IntegrationEventHandlers;

/// <summary>
/// Adds the units of a new order to each product's sales. The orders module publishes the event; the catalog reacts
/// without the orders module knowing it. Registered behind the catalog's inbox, so a redelivery changes nothing.
/// </summary>
/// <param name="products">The repository.</param>
/// <param name="unitOfWork">The catalog's unit of work.</param>
internal sealed class RecordSalesWhenOrderCreated(IProductRepository products, ICatalogUnitOfWork unitOfWork) : IEventHandler<OrderCreatedIntegrationEvent>
{
    /// <inheritdoc />
    public async Task HandleAsync(OrderCreatedIntegrationEvent integrationEvent, CancellationToken cancellationToken = default)
    {
        foreach (OrderCreatedLine line in integrationEvent.Lines)
        {
            // A product removed since the order was placed has no sales to record.
            if (await products.FindAsync(new ProductId(line.ProductId), cancellationToken) is { } product)
            {
                product.RecordSale(line.Quantity);
            }
        }

        Result saved = await unitOfWork.SaveChangesAsync(cancellationToken);
        if (saved.IsFailure)
        {
            // Another instance changed one of the products (concurrency token): the outbox retries the event later, and
            // the retry reads the new values.
            throw new InvalidOperationException($"Recording the sales of order {integrationEvent.OrderId} failed with {saved.Error.Code}.");
        }
    }
}
