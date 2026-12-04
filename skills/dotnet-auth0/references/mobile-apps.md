# Mobile: iOS and Android apps

## Contents
- [The shape](#the-shape)
- [Auth0 applications](#auth0-applications)
- [iOS with Auth0.swift](#ios-with-auth0swift)
- [Android with Auth0.Android](#android-with-auth0android)
- [DPoP](#dpop)
- [What the .NET API sees and does](#what-the-net-api-sees-and-does)
- [Checklist](#checklist)

## The shape

```text
App ──(system browser: Universal Login, Authorization Code + PKCE)──▶ Auth0
App ──(Authorization: Bearer <access token>, or DPoP)──▶ .NET API
```

- Native apps are **public clients** (RFC 8252): they cannot keep a secret, so they use Authorization Code with PKCE
  in the system browser (ASWebAuthenticationSession on iOS, Custom Tabs on Android), never an embedded web view and
  never the implicit or password grants.
- Tokens are stored by the SDK's credentials manager in the Keychain (iOS) or encrypted with the Android Keystore.
- The app calls the API directly with the access token; the API identifies it by `azp` (or `client_id`) as `MobileApp`.

## Auth0 applications

- One Native application per platform (separate client identifiers), both listed as `MobileApp` in the API's
  configuration.
- Callbacks with Universal Links / App Links (`https://` callbacks tied to your domain) rather than custom schemes, which
  other apps can claim.
- Refresh Token grant on, rotation on, and an absolute and inactivity lifetime that matches the product (for example
  days to weeks).

## iOS with Auth0.swift

Auth0.swift 3.x (MIT), Swift Package Manager. Every configuration method returns a new `WebAuth`: chain the calls
(`audience` on a discarded copy has no effect).

```swift
let credentialsManager = CredentialsManager(authentication: Auth0.authentication())

// Login: tokens for the API audience, stored by the credentials manager
let credentials = try await Auth0
    .webAuth()
    .useHTTPS()                                     // Universal Link callback
    .audience("https://api.example.com")
    .scope("openid profile email offline_access read:orders create:orders")
    .useCredentialsManager(credentialsManager)
    .start()

// Every API call: a valid access token, renewed with the refresh token when needed
let current = try await credentialsManager.credentials()
var request = URLRequest(url: URL(string: "https://api.example.com/api/orders")!)
request.setValue("Bearer \(current.accessToken)", forHTTPHeaderField: "Authorization")

// Logout: clears the session and the stored credentials
try await Auth0.webAuth().useHTTPS().useCredentialsManager(credentialsManager).logout()
```

- Optional biometric protection of stored credentials (`credentialsManager.enableBiometrics(...)`).
- Never write tokens to `UserDefaults`, files or logs.

## Android with Auth0.Android

Auth0.Android 4.x (MIT), Kotlin with coroutines:

```kotlin
val account = Auth0.getInstance(BuildConfig.AUTH0_CLIENT_ID, BuildConfig.AUTH0_DOMAIN)
val apiClient = AuthenticationAPIClient(account)
val credentialsManager = SecureCredentialsManager(apiClient, context, SharedPreferencesStorage(context))

// Login: tokens for the API audience
val credentials = WebAuthProvider.login(account)
    .withScheme("https")                            // App Link callback
    .withAudience("https://api.example.com")
    .withScope("openid profile email offline_access read:orders create:orders")
    .await(context)
credentialsManager.saveCredentials(credentials)

// Every API call: a valid access token, renewed with the refresh token when needed
val current = credentialsManager.awaitCredentials()
val request = Request.Builder()
    .url("https://api.example.com/api/orders")
    .header("Authorization", "Bearer ${current.accessToken}")
    .build()

// Logout
WebAuthProvider.logout(account).withScheme("https").await(context)
credentialsManager.clearCredentials()
```

- `SecureCredentialsManager` encrypts with the Android Keystore and can require the device lock screen.
- Client identifier and domain are not secrets (they are in every authorization request); a client secret never ships
  in an app.

## DPoP

DPoP (RFC 9449) binds tokens to a key pair kept in the Keychain or Keystore: a token copied from the device does not
work elsewhere. Auth0 supports it for public clients and requires a server nonce for them.

| Step | iOS | Android |
|---|---|---|
| Login | `.useDPoP()` on `webAuth()` | `.useDPoP(context)` on `login(...)`; the `AuthenticationAPIClient` of the credentials manager also `.useDPoP(context)` |
| API call headers | `try DPoP.addHeaders(to: &request, accessToken:, tokenType:)` | `DPoP.getHeaderData(method, url, accessToken, tokenType)` → `Authorization` and `DPoP` headers |
| Nonce required | `DPoP.isNonceRequired(by:)`, retry with the `DPoP-Nonce` value (only for APIs that issue nonces; this API does not, and Auth0's token endpoint nonce is handled by the SDK) | `DPoP.isNonceRequiredError(response)`, same |
| Logout | `DPoP.clearKeypair()` | `DPoP.clearKeyPair()` |

- DPoP applies to sessions created after it is enabled: plan a re-login when introducing it.
- The API accepts DPoP with `Auth0:DPoP:Mode` (`AddAuth0Api(section, dpop => ...)`), first `Allowed`, `Required` only
  if every client of the API sends DPoP (machine clients and the Next.js server included). A proof for another request or a missing token answers 400, a proof signed by
  another key 401 ([token-validation.md](token-validation.md#dpop)).

## What the .NET API sees and does

| Aspect | Value |
|---|---|
| `azp` / `client_id` | The iOS or Android client identifier → `MobileApp` |
| Origin of the call | The device, over the internet: rate limits per user and per IP apply (`dotnet-owasp-security`) |
| CORS | Not needed: apps are not browsers |
| Old app versions | Keep the API backward compatible or answer with a Problem Details type the app understands for "update required" |
| Mobile-only endpoints | `RequireClient(ApiClientKind.MobileApp)` (device registration, push tokens) |

A user can extract the token from their own device and call the API with any tool: the client kind separates the apps,
permissions and ownership checks protect the data.

## Checklist

- [ ] One Native application per platform, PKCE, system browser, https callbacks.
- [ ] `audience` and `offline_access` requested; credentials manager for storage and renewal.
- [ ] No client secret, no tokens in logs, `UserDefaults` or plain shared preferences.
- [ ] Refresh token rotation; logout clears the credentials (and the DPoP key pair).
- [ ] Both client identifiers mapped to `MobileApp` in the API's configuration.
