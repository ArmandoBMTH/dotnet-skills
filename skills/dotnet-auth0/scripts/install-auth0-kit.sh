#!/usr/bin/env bash
# Copies the Auth0 kit into a project, using the given namespace. Never overwrites existing files unless --force is
# given.
#
# Usage:
#   install-auth0-kit.sh <destination-folder> <root.namespace> [--tests] [--force]
#
#   Options go after the two positional arguments.
#
#   (default)  AddAuth0Api, Auth0AuthorizationOptions, CurrentUser, ApiClientKind, Auth0ClaimTypes and Authorization/
#              (permission, client kind and machine scope requirements, RequirePermission, RequireAnyRole,
#              RequireClient, RequireMachineScope). Written for a Microsoft.NET.Sdk.Web project (its implicit usings).
#              Requires Auth0.AspNetCore.Authentication.Api 1.0.2 and Microsoft.AspNetCore.Authentication.JwtBearer
#              10.0.x.
#   --tests    Only the xUnit v3 tests that need no sample (namespace <ns>.Tests): CurrentUserTests, plus
#              Auth0TestTokens, the token builder for your own HTTP tests. The test project needs xunit.v3 4.0.3,
#              <FrameworkReference Include="Microsoft.AspNetCore.App" /> and a reference to the project with the kit.
#
# Examples:
#   install-auth0-kit.sh src/MyApp.Api/Identity MyApp.Api.Identity
#   install-auth0-kit.sh tests/MyApp.Api.Tests/Identity MyApp.Api.Identity --tests
set -euo pipefail

SKILL_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
SRC="$SKILL_DIR/assets/code"
TESTS="$SKILL_DIR/assets/tests"

if [[ $# -lt 2 ]]; then
  sed -n '2,21p' "$0" | sed 's/^# \{0,1\}//'
  exit 2
fi

DEST="$1"; NS="$2"; shift 2
NS_RE='^[A-Za-z_][A-Za-z0-9_]*(\.[A-Za-z_][A-Za-z0-9_]*)*$'
if [[ ! "$NS" =~ $NS_RE ]]; then
  echo "Invalid namespace: $NS" >&2; exit 2
fi

tests=0; force=0
for arg in "$@"; do
  case "$arg" in
    --tests) tests=1 ;;
    --force) force=1 ;;
    *) echo "Unknown option: $arg" >&2; exit 2 ;;
  esac
done

files=()
if [[ $tests -eq 1 ]]; then
  ROOT="$TESTS"
  files=(CurrentUserTests.cs Auth0TestTokens.cs)
else
  ROOT="$SRC"
  while IFS= read -r file; do
    files+=("${file#"$ROOT"/}")
  done < <(find "$ROOT" -name '*.cs' | sort)
fi

# Check everything before writing anything.
for f in "${files[@]}"; do
  if [[ -e "$DEST/$f" && $force -eq 0 ]]; then
    echo "$DEST/$f already exists (use --force to overwrite). Nothing was copied." >&2
    exit 1
  fi
done

for f in "${files[@]}"; do
  mkdir -p "$(dirname "$DEST/$f")"
  sed -e "s/^namespace MyApp\.Identity/namespace $NS/" \
      -e "s/^using MyApp\.Identity/using $NS/" \
      "$ROOT/$f" > "$DEST/$f"
  echo "Copied: $DEST/$f"
done

if [[ $tests -eq 1 ]]; then
  cat <<NEXT

Next steps:
  - Test project: <Using Include="Xunit" /> and <FrameworkReference Include="Microsoft.AspNetCore.App" />.
  - Adjust Auth0TestTokens (domain, audience, namespace, client identifiers) to your test configuration.
  - HTTP tests: copy the PostConfigure<JwtBearerOptions>("Auth0", ...) block of assets/tests/Auth0ApiFactory.cs into
    your WebApplicationFactory (references/testing.md).
NEXT
else
  cat <<NEXT

Next steps:
  - dotnet add package Auth0.AspNetCore.Authentication.Api --version 1.0.2
    dotnet add package Microsoft.AspNetCore.Authentication.JwtBearer --version 10.0.15
  - appsettings.json: "Auth0": { "Domain", "Audience", "Authorization": { "ClaimsNamespace", "Clients", "RolePermissions" } }.
  - builder.Services.AddAuth0Api(builder.Configuration.GetSection("Auth0"));
    app.UseAuthentication(); app.UseAuthorization();
  - Endpoints: RequireClient(...), RequirePermission("verb:resource"), AllowAnonymous() for public ones.
  - Auth0: the post-login Action in $SKILL_DIR/assets/auth0/post-login-action.js with the same namespace and API identifier.
  - Check 'dotnet list package --include-transitive' (no 11.x package) and licenses with check-licenses.sh of
    csharp-design-patterns; run 'bash $SKILL_DIR/scripts/audit-auth0.sh <project>'.
  - Outside Microsoft.NET.Sdk.Web, add the usings that the Web SDK provides implicitly.
  - Run 'dotnet format' once: the new namespaces can change the order of the using directives.
NEXT
fi
