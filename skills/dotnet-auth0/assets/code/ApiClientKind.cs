namespace MyApp.Identity;

/// <summary>
/// The kind of application that obtained an access token, identified by its Auth0 client identifier.
/// </summary>
public enum ApiClientKind
{
    /// <summary>
    /// A regular web application whose server (for example a Next.js backend for frontend) calls the API with the user's
    /// access token; the browser never holds the token.
    /// </summary>
    WebBackendForFrontend,

    /// <summary>
    /// A native iOS or Android application that signs the user in with Authorization Code + PKCE and calls the API
    /// directly.
    /// </summary>
    MobileApp,

    /// <summary>
    /// A service that calls the API with the Client Credentials grant: there is no user.
    /// </summary>
    MachineToMachine,
}
