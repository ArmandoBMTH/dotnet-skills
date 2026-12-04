using MyApp.Sales.Domain;

namespace MyApp.Sales.Application;

/// <summary>
/// Calculates the discount that applies to an order.
/// </summary>
/// <param name="policyProvider">Provides the active discount policies.</param>
/// <param name="timeProvider">The clock used to evaluate policy validity.</param>
public sealed class DiscountCalculator(IDiscountPolicyProvider policyProvider, TimeProvider timeProvider)
{
    private const decimal MaxDiscountRate = 0.30m;

    // Primary constructor parameters can be reassigned; readonly fields cannot.
    private readonly IDiscountPolicyProvider _policyProvider = policyProvider;
    private readonly TimeProvider _timeProvider = timeProvider;

    /// <summary>
    /// Calculates the discount amount for the order.
    /// </summary>
    /// <param name="order">The order to evaluate.</param>
    /// <returns>The discount amount, never greater than 30% of the order total.</returns>
    public decimal Calculate(Order order)
    {
        ArgumentNullException.ThrowIfNull(order);

        DateTimeOffset now = _timeProvider.GetUtcNow();
        decimal bestRate = 0m;

        foreach (DiscountPolicy policy in _policyProvider.GetActivePolicies())
        {
            // Policies are evaluated in the shop's time zone because their validity
            // windows are published to customers as local dates.
            DateTime localNow = TimeZoneInfo.ConvertTime(now, policy.TimeZone).DateTime;
            if (localNow < policy.ValidFrom || localNow >= policy.ValidUntil)
            {
                continue;
            }

            // Discounts do not stack: customers get the single best rate, which keeps the
            // result independent of the order in which policies are returned.
            bestRate = Math.Max(bestRate, policy.RateFor(order));
        }

        // Rounded to cents with banker's rounding to match the totals shown on receipts.
        decimal cappedRate = Math.Min(bestRate, MaxDiscountRate);
        return Math.Round(order.Total * cappedRate, 2, MidpointRounding.ToEven);
    }
}
