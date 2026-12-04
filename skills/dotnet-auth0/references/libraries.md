# Libraries

Versions verified on 2026-12-02. All permissive; nothing requires a paid license or royalties.

## .NET (API)

| Package | Version | License | Use |
|---|---|---|---|
| `Auth0.AspNetCore.Authentication.Api` | 1.0.2 | Apache-2.0 | Auth0's SDK for APIs: JwtBearer configured for the tenant, DPoP, multiple custom domains |
| `Microsoft.AspNetCore.Authentication.JwtBearer` | 10.0.15 | MIT | Referenced directly so the token libraries are current |
| `Microsoft.IdentityModel.*`, `System.IdentityModel.Tokens.Jwt` | 8.19.2 (transitive) | MIT | Token validation |
| `Microsoft.Bcl.Cryptography` | 10.0.2 (transitive) | MIT | Cryptography helpers |

- The SDK alone resolves JwtBearer 10.0.3 and IdentityModel 8.0.1; the direct JwtBearer 10.0.15 reference raises them to
  the current patch versions. `dotnet list package --vulnerable --include-transitive` reports nothing for either set.
- No package of the 11.x line, directly or transitively.
- `Microsoft.Identity.Web` is for Microsoft Entra ID, not Auth0; plain JwtBearer works too, but the SDK adds Auth0
  specifics (DPoP, custom domains) at no cost.

```xml
<PackageReference Include="Auth0.AspNetCore.Authentication.Api" Version="1.0.2" />
<PackageReference Include="Microsoft.AspNetCore.Authentication.JwtBearer" Version="10.0.15" />
```

## Tests

| Package | Version | License |
|---|---|---|
| `xunit.v3` | 4.0.3 | Apache-2.0 |
| `Microsoft.AspNetCore.Mvc.Testing` | 10.0.15 | MIT |

The local signing key uses `Microsoft.IdentityModel.JsonWebTokens` (already a transitive dependency).

## Clients

| Package | Version | License | Platform |
|---|---|---|---|
| `@auth0/nextjs-auth0` | 4.33.0 | MIT | Next.js backend for frontend (App Router; the package supports Next.js 14.2.35+, 15 and 16; the snippets use 15 and 16) |
| Auth0.swift | 3.3.1 | MIT | iOS (Swift Package Manager) |
| Auth0.Android (`com.auth0.android:auth0`) | 4.3.1 | MIT | Android (Gradle) |

Check the latest patch versions before installing (`dotnet list package --outdated`, `npm outdated`) and keep the
license check of `csharp-design-patterns` (`check-licenses.sh`) in the pipeline.
