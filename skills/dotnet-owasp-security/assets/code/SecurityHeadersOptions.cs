namespace MyApp.Security;

/// <summary>
/// Represents the configurable HTTP security headers, following the OWASP HTTP Headers Cheat Sheet.
/// </summary>
/// <remarks>
/// Keep a single owner per policy: if the reverse proxy already adds these headers, do not duplicate them here.
/// </remarks>
public sealed class SecurityHeadersOptions
{
    /// <summary>
    /// Gets or sets the <c>Content-Security-Policy</c> header value.
    /// </summary>
    /// <remarks>
    /// The default suits a JSON API, where nothing runs in the browser. Web applications must define their own policy.
    /// </remarks>
    public string ContentSecurityPolicy { get; set; } = "default-src 'none'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'";

    /// <summary>
    /// Gets or sets the <c>Referrer-Policy</c> header value.
    /// </summary>
    public string ReferrerPolicy { get; set; } = "strict-origin-when-cross-origin";

    /// <summary>
    /// Gets or sets the <c>Permissions-Policy</c> header value.
    /// </summary>
    public string PermissionsPolicy { get; set; } = "geolocation=(), camera=(), microphone=(), payment=()";

    /// <summary>
    /// Gets or sets a value indicating whether responses to authenticated users are marked <c>no-store</c>.
    /// </summary>
    public bool NoStoreForAuthenticatedResponses { get; set; } = true;
}
