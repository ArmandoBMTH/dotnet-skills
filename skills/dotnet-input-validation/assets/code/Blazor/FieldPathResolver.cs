using System.Collections;
using System.Globalization;
using System.Reflection;
using Microsoft.AspNetCore.Components.Forms;

namespace MyApp.Validation.Blazor;

/// <summary>
/// Resolves a property path such as <c>lines[0].quantity</c> or <c>Lines[0].Quantity</c> to the
/// <see cref="FieldIdentifier"/> of the object that owns the field, so that the message appears next to it.
/// </summary>
/// <remarks>
/// Property names are matched case-insensitively, so the same resolver accepts the CLR paths of FluentValidation
/// and the JSON paths of a <c>ValidationProblemDetails</c> response. A path that cannot be resolved returns the
/// form-level identifier (the model with an empty field name), which a <c>ValidationSummary</c> still shows.
/// </remarks>
public static class FieldPathResolver
{
    /// <summary>
    /// Resolves a path relative to the model of the form.
    /// </summary>
    /// <param name="model">The model of the <see cref="EditContext"/>.</param>
    /// <param name="path">The property path, with optional collection indexes.</param>
    /// <returns>The identifier of the field, or the form-level identifier when the path cannot be resolved.</returns>
    public static FieldIdentifier Resolve(object model, string? path)
    {
        ArgumentNullException.ThrowIfNull(model);
        FieldIdentifier formLevel = new(model, string.Empty);
        if (string.IsNullOrWhiteSpace(path))
        {
            return formLevel;
        }

        object owner = model;
        string[] segments = path.Split('.');
        for (int index = 0; index < segments.Length; index++)
        {
            (string propertyName, int? itemIndex) = ParseSegment(segments[index]);
            PropertyInfo? property = FindProperty(owner.GetType(), propertyName);
            if (property is null)
            {
                return formLevel;
            }

            // A path that ends in a collection item (lines[0]) is shown next to the collection field.
            if (index == segments.Length - 1)
            {
                return new FieldIdentifier(owner, property.Name);
            }

            object? value = property.GetValue(owner);
            if (itemIndex is int position)
            {
                value = value is IList list && position >= 0 && position < list.Count ? list[position] : null;
            }

            if (value is null)
            {
                return formLevel;
            }

            owner = value;
        }

        return formLevel;
    }

    // Indexers are skipped; an exact-case match wins over a case-insensitive one; a property hidden with "new" in a
    // derived type wins over the base one; an ambiguous name (two properties that differ only by case) is not resolved.
    private static PropertyInfo? FindProperty(Type type, string name)
    {
        PropertyInfo? exact = null;
        PropertyInfo? ignoreCase = null;
        bool ambiguousIgnoreCase = false;
        foreach (PropertyInfo property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (property.GetIndexParameters().Length > 0)
            {
                continue;
            }

            if (string.Equals(property.Name, name, StringComparison.Ordinal))
            {
                exact = MostDerived(exact, property);
            }
            else if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                ambiguousIgnoreCase |= ignoreCase is not null && !string.Equals(ignoreCase.Name, property.Name, StringComparison.Ordinal);
                ignoreCase = MostDerived(ignoreCase, property);
            }
        }

        return exact ?? (ambiguousIgnoreCase ? null : ignoreCase);
    }

    private static PropertyInfo MostDerived(PropertyInfo? current, PropertyInfo candidate) =>
        current is null || (candidate.DeclaringType is not null && current.DeclaringType is not null && candidate.DeclaringType.IsSubclassOf(current.DeclaringType))
            ? candidate
            : current;

    private static (string PropertyName, int? ItemIndex) ParseSegment(string segment)
    {
        int open = segment.IndexOf('[', StringComparison.Ordinal);
        if (open < 0 || !segment.EndsWith(']'))
        {
            return (segment, null);
        }

        string indexText = segment[(open + 1)..^1];
        return int.TryParse(indexText, NumberStyles.None, CultureInfo.InvariantCulture, out int itemIndex)
            ? (segment[..open], itemIndex)
            : (segment[..open], null);
    }
}
