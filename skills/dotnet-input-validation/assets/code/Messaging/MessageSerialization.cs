using System.Text.Json;
using System.Text.Json.Serialization;

namespace MyApp.Validation.Messaging;

/// <summary>
/// Provides the JSON serializer options for message payloads.
/// </summary>
/// <remarks>
/// Both option sets use camel case with strict numbers, required constructor parameters, nullable annotations, no
/// duplicate properties and a bounded depth. <see cref="Strict"/> also matches member names case-sensitively and
/// rejects unknown members; <see cref="Tolerant"/> keeps the case-insensitive matching of the web defaults and
/// ignores unknown members.
/// <see cref="JsonSerializerOptions.Strict"/> is not used because it expects PascalCase property names.
/// </remarks>
public static class MessageSerialization
{
    /// <summary>
    /// Gets the options for payloads from producers you do not control (partners, webhooks, public endpoints):
    /// unknown members are rejected.
    /// </summary>
    public static JsonSerializerOptions Strict { get; } = Create(JsonUnmappedMemberHandling.Disallow, caseInsensitive: false);

    /// <summary>
    /// Gets the options for internal events whose producers deploy independently (tolerant reader): unknown members
    /// are ignored so that producers can add fields, while required members, types and nullability are still enforced.
    /// </summary>
    public static JsonSerializerOptions Tolerant { get; } = Create(JsonUnmappedMemberHandling.Skip, caseInsensitive: true);

    private static JsonSerializerOptions Create(JsonUnmappedMemberHandling unmappedMemberHandling, bool caseInsensitive)
    {
        JsonSerializerOptions options = new(JsonSerializerDefaults.Web)
        {
            PropertyNameCaseInsensitive = caseInsensitive,
            NumberHandling = JsonNumberHandling.Strict,
            UnmappedMemberHandling = unmappedMemberHandling,
            AllowDuplicateProperties = false,
            RespectNullableAnnotations = true,
            RespectRequiredConstructorParameters = true,
            MaxDepth = 32,
        };
        options.MakeReadOnly(populateMissingResolver: true);
        return options;
    }
}
