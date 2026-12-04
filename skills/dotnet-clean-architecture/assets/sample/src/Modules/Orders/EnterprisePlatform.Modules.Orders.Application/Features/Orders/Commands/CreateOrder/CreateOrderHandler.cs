using EnterprisePlatform.Modules.Catalog.Contracts.PublicApi;
using EnterprisePlatform.Modules.Catalog.Contracts.PublicApi.Models;
using EnterprisePlatform.Modules.Orders.Application.Abstractions.Persistence;
using EnterprisePlatform.Modules.Orders.Domain.Orders;
using EnterprisePlatform.Modules.Orders.Domain.Orders.Repositories;
using EnterprisePlatform.Modules.Orders.Domain.Orders.ValueObjects;

namespace EnterprisePlatform.Modules.Orders.Application.Features.Orders.Commands.CreateOrder;

/// <summary>
/// Prices the lines through the catalog's public API, places the order and saves it. The domain event handler adds the
/// integration event to the outbox in the same transaction.
/// </summary>
/// <param name="catalog">The catalog module's public API.</param>
/// <param name="orders">The repository.</param>
/// <param name="unitOfWork">The orders unit of work.</param>
/// <param name="currentUser">The customer.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class CreateOrderHandler(
    ICatalogApi catalog,
    IOrderRepository orders,
    IOrdersUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    TimeProvider timeProvider) : ICommandHandler<CreateOrderCommand, CreateOrderResult>
{
    /// <inheritdoc />
    public async Task<Result<CreateOrderResult>> HandleAsync(CreateOrderCommand command, CancellationToken cancellationToken = default)
    {
        Result<ShippingAddress> address = ShippingAddress.Create(command.Street, command.City, command.PostalCode, command.CountryCode);
        if (address.IsFailure)
        {
            return address.Error;
        }

        // One call to the other module for every line (a batch), not one call per line.
        IReadOnlyList<ProductSummary> products = await catalog.GetProductSummariesAsync([.. command.Lines.Select(line => line.ProductId).Distinct()], cancellationToken);
        Dictionary<Guid, ProductSummary> byId = products.ToDictionary(product => product.ProductId);
        List<(Guid ProductId, string ProductName, decimal UnitPrice, int Quantity)> lines = [];
        foreach (CreateOrderLine line in command.Lines)
        {
            if (!byId.TryGetValue(line.ProductId, out ProductSummary? product))
            {
                return OrderErrors.UnknownProduct;
            }

            lines.Add((product.ProductId, product.Name, product.Price, line.Quantity));
        }

        Result<Order> created = Order.Create(currentUser.Id!, address.Value, lines, timeProvider.GetUtcNow());
        if (created.IsFailure)
        {
            return Result<CreateOrderResult>.Failure(created.Errors);
        }

        Order order = created.Value;
        orders.Add(order);
        Result saved = await unitOfWork.SaveChangesAsync(cancellationToken);
        return saved.IsFailure ? saved.Error : new CreateOrderResult(order.Id.Value, order.Total);
    }
}
