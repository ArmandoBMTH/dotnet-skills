using System.Text;
using System.Text.Json;

namespace MyApp.Validation;

/// <summary>
/// Converts the property paths reported by validators into the paths a JSON client recognizes.
/// </summary>
/// <remarks>
/// Validators report CLR paths such as <c>Lines[0].UnitPrice</c>; clients send and display JSON paths such as
/// <c>lines[0].unitPrice</c>. Error codes must not contain collection indexes, so <see cref="WithoutIndexes"/>
/// removes them.
/// </remarks>
public static class PropertyPath
{
    /// <summary>
    /// Converts a CLR property path into a camel-case JSON path, keeping collection indexes.
    /// </summary>
    /// <param name="clrPath">The path reported by the validator, for example <c>Lines[0].UnitPrice</c>.</param>
    /// <returns>The JSON path, for example <c>lines[0].unitPrice</c>; an empty string for an empty path.</returns>
    public static string ToJsonPath(string? clrPath) => ToJsonPath(clrPath, JsonNamingPolicy.CamelCase);

    /// <summary>
    /// Converts a CLR property path into a JSON path with the given naming policy, keeping collection indexes.
    /// </summary>
    /// <remarks>
    /// Each member name is converted with the same policy System.Text.Json uses, so <c>ID</c> becomes <c>id</c> and
    /// <c>IOStream</c> becomes <c>ioStream</c> with camel case. Names set with <c>[JsonPropertyName]</c> are not visible
    /// here: give those members the JSON name with <c>OverridePropertyName</c> in the validator.
    /// </remarks>
    /// <param name="clrPath">The path reported by the validator, for example <c>Lines[0].UnitPrice</c>.</param>
    /// <param name="namingPolicy">The naming policy of the JSON contract; <see langword="null"/> keeps the CLR names.</param>
    /// <returns>The JSON path; an empty string for an empty path.</returns>
    public static string ToJsonPath(string? clrPath, JsonNamingPolicy? namingPolicy)
    {
        if (string.IsNullOrEmpty(clrPath))
        {
            return string.Empty;
        }

        if (namingPolicy is null)
        {
            return clrPath;
        }

        string[] segments = clrPath.Split('.');
        for (int index = 0; index < segments.Length; index++)
        {
            string segment = segments[index];
            int bracket = segment.IndexOf('[', StringComparison.Ordinal);
            string name = bracket < 0 ? segment : segment[..bracket];
            string indexes = bracket < 0 ? string.Empty : segment[bracket..];
            segments[index] = (name.Length == 0 ? name : namingPolicy.ConvertName(name)) + indexes;
        }

        return string.Join('.', segments);
    }

    /// <summary>
    /// Removes the collection indexes of a path so that it can be part of a stable error code.
    /// </summary>
    /// <param name="path">A CLR or JSON path, for example <c>Lines[0].UnitPrice</c>.</param>
    /// <returns>The path without indexes, for example <c>Lines.UnitPrice</c>.</returns>
    public static string WithoutIndexes(string? path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return string.Empty;
        }

        StringBuilder builder = new(path.Length);
        bool insideIndex = false;
        foreach (char character in path)
        {
            if (character == '[')
            {
                insideIndex = true;
            }
            else if (character == ']')
            {
                insideIndex = false;
            }
            else if (!insideIndex)
            {
                builder.Append(character);
            }
        }

        return builder.ToString();
    }
}
