using System.Reflection;

namespace EnterprisePlatform.SharedKernel.Primitives;

/// <summary>
/// A closed set of named values with behavior (a "smart enum"), stored by <see cref="Id"/>. Use a plain C# enum when the
/// values carry no behavior.
/// </summary>
/// <typeparam name="TEnumeration">The derived type, which declares its values as <c>public static readonly</c> fields.</typeparam>
public abstract class Enumeration<TEnumeration> : IEquatable<Enumeration<TEnumeration>>
    where TEnumeration : Enumeration<TEnumeration>
{
    private static readonly Lazy<Dictionary<int, TEnumeration>> s_values = new(() => typeof(TEnumeration)
        .GetFields(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly)
        .Where(field => field.FieldType == typeof(TEnumeration))
        .Select(field => (TEnumeration)field.GetValue(null)!)
        .ToDictionary(value => value.Id));

    /// <summary>
    /// Initializes a new instance of the <see cref="Enumeration{TEnumeration}"/> class.
    /// </summary>
    /// <param name="id">The stored value; never reuse or renumber it.</param>
    /// <param name="name">The name shown in logs and contracts.</param>
    protected Enumeration(int id, string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Id = id;
        Name = name;
    }

    /// <summary>
    /// Gets the stored value.
    /// </summary>
    public int Id { get; }

    /// <summary>
    /// Gets the name.
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// Compares two values.
    /// </summary>
    /// <param name="left">The first value.</param>
    /// <param name="right">The second value.</param>
    /// <returns><see langword="true"/> when they are the same value.</returns>
    public static bool operator ==(Enumeration<TEnumeration>? left, Enumeration<TEnumeration>? right) => Equals(left, right);

    /// <summary>
    /// Compares two values.
    /// </summary>
    /// <param name="left">The first value.</param>
    /// <param name="right">The second value.</param>
    /// <returns><see langword="true"/> when they differ.</returns>
    public static bool operator !=(Enumeration<TEnumeration>? left, Enumeration<TEnumeration>? right) => !Equals(left, right);

    /// <summary>
    /// Gets every declared value by identifier; read through <see cref="Enumeration"/>.
    /// </summary>
    internal static IReadOnlyDictionary<int, TEnumeration> Values => s_values.Value;

    /// <inheritdoc />
    public bool Equals(Enumeration<TEnumeration>? other) => other is not null && other.Id == Id;

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is Enumeration<TEnumeration> other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => Id;

    /// <inheritdoc />
    public override string ToString() => Name;
}

/// <summary>
/// Lookups of <see cref="Enumeration{TEnumeration}"/> values.
/// </summary>
public static class Enumeration
{
    /// <summary>
    /// Finds a value by its stored identifier.
    /// </summary>
    /// <typeparam name="TEnumeration">The enumeration.</typeparam>
    /// <param name="id">The stored value.</param>
    /// <param name="value">The value, when it exists.</param>
    /// <returns><see langword="true"/> when the identifier is known.</returns>
    public static bool TryFromId<TEnumeration>(int id, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out TEnumeration? value)
        where TEnumeration : Enumeration<TEnumeration> =>
        Enumeration<TEnumeration>.Values.TryGetValue(id, out value);

    /// <summary>
    /// Returns every declared value.
    /// </summary>
    /// <typeparam name="TEnumeration">The enumeration.</typeparam>
    /// <returns>The values, by identifier.</returns>
    public static IReadOnlyCollection<TEnumeration> List<TEnumeration>()
        where TEnumeration : Enumeration<TEnumeration> =>
        [.. Enumeration<TEnumeration>.Values.Values.OrderBy(value => value.Id)];
}
