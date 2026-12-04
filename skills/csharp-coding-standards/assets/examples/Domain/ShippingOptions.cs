namespace MyApp.Sales.Domain;

/// <summary>
/// Optional services that can be combined for a shipment.
/// </summary>
[Flags]
public enum ShippingOptions
{
    /// <summary>No optional service is requested.</summary>
    None = 0,

    /// <summary>The carrier must collect a signature on delivery.</summary>
    SignatureRequired = 1,

    /// <summary>The shipment is insured for its declared value.</summary>
    Insured = 2,

    /// <summary>The shipment is delivered on the next business day.</summary>
    Express = 4,
}
