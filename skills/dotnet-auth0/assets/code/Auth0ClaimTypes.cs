namespace MyApp.Identity;

/// <summary>
/// Claim names of Auth0 access tokens, as they appear in the token (inbound claim mapping is turned off).
/// </summary>
public static class Auth0ClaimTypes
{
    /// <summary>
    /// The user identifier (<c>auth0|…</c>, <c>google-oauth2|…</c>), or <c>{client_id}@clients</c> for machine tokens.
    /// </summary>
    public const string Subject = "sub";

    /// <summary>
    /// The client identifier in the Auth0 token profile (dialects <c>access_token</c>, <c>access_token_authz</c>).
    /// </summary>
    public const string AuthorizedParty = "azp";

    /// <summary>
    /// The client identifier in the RFC 9068 token profile (dialects <c>rfc9068_profile</c>, <c>rfc9068_profile_authz</c>).
    /// </summary>
    public const string ClientId = "client_id";

    /// <summary>
    /// The grant type in the Auth0 token profile; <c>client-credentials</c> for machine tokens.
    /// </summary>
    public const string GrantType = "gty";

    /// <summary>
    /// The permissions of the user for this API, present when RBAC and "Add Permissions in the Access Token" are enabled.
    /// </summary>
    public const string Permissions = "permissions";

    /// <summary>
    /// The space-separated scopes granted to the client.
    /// </summary>
    public const string Scope = "scope";

    /// <summary>
    /// The Auth0 Organization the user signed in through, when Organizations are used.
    /// </summary>
    public const string OrganizationId = "org_id";

    /// <summary>
    /// The grant type value of machine-to-machine tokens.
    /// </summary>
    public const string ClientCredentialsGrant = "client-credentials";
}
