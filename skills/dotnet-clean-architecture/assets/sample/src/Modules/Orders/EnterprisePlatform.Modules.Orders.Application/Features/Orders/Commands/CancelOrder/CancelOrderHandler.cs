using EnterprisePlatform.Modules.Orders.Application.Abstractions.Persistence;
using EnterprisePlatform.Modules.Orders.Domain.Orders;
using EnterprisePlatform.Modules.Orders.Domain.Orders.Repositories;

namespace EnterprisePlatform.Modules.Orders.Application.Features.Orders.Commands.CancelOrder;

/// <summary>
/// Loads the customer's order, cancels it and saves.
/// </summary>
/// <param name="orders">The repository.</param>
/// <param name="unitOfWork">The orders unit of work.</param>
/// <param name="currentUser">The customer.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class CancelOrderHandler(IOrderRepository orders, IOrdersUnitOfWork unitOfWork, ICurrentUser currentUser, TimeProvider timeProvider)
    : ICommandHandler<CancelOrderCommand, CancelOrderResult>
{
    /// <inheritdoc />
    public async Task<Result<CancelOrderResult>> HandleAsync(CancelOrderCommand command, CancellationToken cancellationToken = default)
    {
        // Another customer's order is "not found", not "forbidden": its existence is not revealed.
        Order? order = await orders.FindAsync(new OrderId(command.OrderId), currentUser.Id!, cancellationToken);
        if (order is null)
        {
            return OrderErrors.NotFound;
        }

        Result cancelled = order.Cancel(timeProvider.GetUtcNow());
        if (cancelled.IsFailure)
        {
            return cancelled.Error;
        }

        // Two concurrent cancellations: the second one gets Persistence.Concurrency (409), not a second event.
        Result saved = await unitOfWork.SaveChangesAsync(cancellationToken);
        return saved.IsFailure ? saved.Error : new CancelOrderResult(command.OrderId);
    }
}
