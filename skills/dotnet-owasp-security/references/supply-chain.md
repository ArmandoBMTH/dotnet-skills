# Software supply chain (OWASP A03:2025)

A new category in 2025 (broadens "Vulnerable and Outdated Components"): dependencies, build
tools, CI/CD, images and artifacts.

## Contents
- [NuGet vulnerability auditing](#nuget-vulnerability-auditing)
- [Reproducible restore](#reproducible-restore)
- [Package sources](#package-sources)
- [Licenses](#licenses)
- [SBOM](#sbom)
- [CI/CD pipeline](#cicd-pipeline)
- [Containers](#containers)

## NuGet vulnerability auditing

| Property | Default value | Recommended |
|---|---|---|
| `NuGetAudit` | `true` | `true` |
| `NuGetAuditMode` | **`all` in `net10.0` projects** (direct and transitive); `direct` in earlier ones | `all` |
| `NuGetAuditLevel` | `low` | `low` (and fail the build on `high`/`critical`) |

Warnings: NU1901 (low), NU1902 (moderate), NU1903 (high), NU1904 (critical), NU1905
(the source has no vulnerability database). The baseline
[../assets/Directory.Build.props](../assets/Directory.Build.props) turns NU1903 and NU1904 into errors.

```bash
dotnet list package --vulnerable --include-transitive   # Inventory of vulnerable packages.
dotnet package update --vulnerable                       # .NET 10 SDK: updates the vulnerable packages.
dotnet nuget why <project> <Package>                     # Who brings in a transitive dependency.
```

- Suppressing an advisory (`<NuGetAuditSuppress Include="https://github.com/advisories/..." />`) is
  the last resort and must document the reason.
- .NET 10 prunes references that the framework already provides (*package pruning*), reducing scanner false
  positives.

## Reproducible restore

- `RestorePackagesWithLockFile=true` generates `packages.lock.json` with hashes; version it.
- In CI, `RestoreLockedMode=true` (or `dotnet restore --locked-mode`) fails if the dependencies
  changed without updating the lock file.
- *Central Package Management* (`Directory.Packages.props`) for a single version per package.
- Exact versions; no wildcards (`*`) or open ranges.

## Package sources

Package source mapping to prevent *dependency confusion* (an internal package impersonated on nuget.org):

```xml
<!-- nuget.config -->
<configuration>
  <packageSources>
    <clear />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
    <add key="internal" value="https://pkgs.example.com/nuget/v3/index.json" />
  </packageSources>
  <packageSourceMapping>
    <packageSource key="nuget.org"><package pattern="*" /></packageSource>
    <packageSource key="internal"><package pattern="MyCompany.*" /></packageSource>
  </packageSourceMapping>
</configuration>
```

- Verify signatures: `dotnet nuget verify --all <package.nupkg>`; with `trustedSigners` in
  `nuget.config` you can accept only trusted authors/repositories.
- A reserved prefix (ID prefix reservation) on nuget.org for your own published packages.

## Licenses

Only free, permissively licensed dependencies (MIT, Apache-2.0, BSD or another license in the
permissive allow-list). The policy, the full allow-list and the
checker are in the **csharp-design-patterns** skill (`references/licensing.md` and
`scripts/check-licenses.sh`). A license that changes in a minor update is also a
supply chain risk.

## SBOM

Component inventory (Software Bill of Materials) in CycloneDX format with the
`CycloneDX` tool (Apache-2.0):

```bash
dotnet tool install --global CycloneDX --version 6.3.2
dotnet CycloneDX <solution.sln or project.csproj> --output artifacts/sbom
```

Publish the SBOM with every release: it lets you respond quickly when a vulnerability is announced.

## CI/CD pipeline

| Control | How |
|---|---|
| Build with security analyzers | `AnalysisModeSecurity=All` (in `Directory.Build.props`) |
| Vulnerabilities | NuGetAudit + `dotnet list package --vulnerable --include-transitive` |
| Insecure patterns and secrets | This skill's `scripts/security-scan.sh`; a secrets scanner such as Gitleaks (MIT) |
| Licenses | `check-licenses.sh` (csharp-design-patterns skill) |
| Pipeline permissions | Least-privilege tokens, secrets in the platform's vault, third-party actions pinned by commit *hash* |
| Protected branches | Mandatory review, no direct *push* to the main branch |
| Artifacts | Deterministic build, SBOM, signing of artifacts/images |

## Containers

- Official, minimal base images (`mcr.microsoft.com/dotnet/aspnet:10.0`, *chiseled*
  variants), pinned by *digest*.
- Run as a non-root user (the .NET images include the `app` user).
- Scan the image (for example, Trivy, Apache-2.0) and rebuild regularly to
  pick up base system patches.
- No secrets in image layers or in variables defined in the Dockerfile.
