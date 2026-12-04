namespace MyApp.Legacy.Data.Entities;

/// <summary>
/// Represents a customer of the legacy database.
/// </summary>
/// <remarks>
/// Extends the generated entity: scaffolding overwrites <c>Customer.cs</c>, not this file. Add
/// computed properties, methods or interfaces here; never columns, which come from the database.
/// </remarks>
public partial class Customer
{
    /// <summary>
    /// Gets the name to show in lists, with the email address when the customer has one.
    /// </summary>
    public string DisplayName => string.IsNullOrWhiteSpace(Email) ? Name : $"{Name} <{Email}>";
}
