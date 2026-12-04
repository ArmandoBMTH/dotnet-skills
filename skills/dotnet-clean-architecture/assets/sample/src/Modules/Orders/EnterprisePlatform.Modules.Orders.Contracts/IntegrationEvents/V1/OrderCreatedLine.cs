namespace EnterprisePlatform.Modules.Orders.Contracts.IntegrationEvents.V1;

/// <summary>
/// A line of <see cref="OrderCreatedIntegrationEvent"/>.
/// </summary>
/// <param name="ProductId">The catalog product.</param>
/// <param name="Quantity">The units ordered.</param>
public sealed record OrderCreatedLine(Guid ProductId, int Quantity);
