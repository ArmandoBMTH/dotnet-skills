namespace MyApp.Sales.Application;

/// <summary>
/// Provides the discount policies configured for the shop.
/// </summary>
public interface IDiscountPolicyProvider
{
    /// <summary>
    /// Gets the policies that are currently enabled.
    /// </summary>
    /// <returns>The enabled policies; empty when none is configured.</returns>
    IReadOnlyCollection<DiscountPolicy> GetActivePolicies();
}
