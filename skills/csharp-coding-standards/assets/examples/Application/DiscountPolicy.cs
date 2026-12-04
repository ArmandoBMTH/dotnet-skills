using MyApp.Sales.Domain;

namespace MyApp.Sales.Application;

/// <summary>
/// A discount rule with a validity window.
/// </summary>
public sealed class DiscountPolicy
{
    /// <summary>
    /// Gets the first local date and time when the policy applies.
    /// </summary>
    public required DateTime ValidFrom { get; init; }

    /// <summary>
    /// Gets the local date and time when the policy stops applying (exclusive).
    /// </summary>
    public required DateTime ValidUntil { get; init; }

    /// <summary>
    /// Gets the time zone in which <see cref="ValidFrom"/> and <see cref="ValidUntil"/> are expressed.
    /// </summary>
    public required TimeZoneInfo TimeZone { get; init; }

    /// <summary>
    /// Gets the minimum order total that qualifies for the discount.
    /// </summary>
    public decimal MinimumTotal { get; init; }

    /// <summary>
    /// Gets the discount rate, from 0 to 1.
    /// </summary>
    public required decimal Rate { get; init; }

    /// <summary>
    /// Gets the rate that applies to the order.
    /// </summary>
    /// <param name="order">The order to evaluate.</param>
    /// <returns><see cref="Rate"/> when the order qualifies; otherwise, zero.</returns>
    public decimal RateFor(Order order) => order.Total >= MinimumTotal ? Rate : 0m;
}
