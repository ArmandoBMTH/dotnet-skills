using EnterprisePlatform.Modules.Orders.Domain.Orders.Enumerations;

namespace EnterprisePlatform.Modules.Orders.Domain.Orders.Rules;

/// <summary>
/// Only a pending order can change its status.
/// </summary>
/// <param name="status">The current status.</param>
internal sealed class OrderMustBePendingRule(OrderStatus status) : IBusinessRule
{
    /// <inheritdoc />
    public Error Violation => OrderErrors.NotPending;

    /// <inheritdoc />
    public bool IsBroken() => !status.IsPending;
}
