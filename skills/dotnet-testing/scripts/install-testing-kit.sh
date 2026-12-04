#!/usr/bin/env bash
# Copies the reusable test infrastructure into a test-support or test project, using the given
# namespace. Never overwrites existing files unless --force is given.
#
# Usage:
#   install-testing-kit.sh <destination-folder> <root.namespace> [--web] [--postgres] [--sqlserver] [--tests] [--force]
#
#   --web        Eventually, Http/StubHttpMessageHandler and Web/ (TestApplicationFactory, TestAuthHandler,
#                TestUser, extensions). Default when no group is given. Requires FrameworkReference
#                Microsoft.AspNetCore.App, Microsoft.AspNetCore.Mvc.Testing 10.0.x and
#                Microsoft.Extensions.TimeProvider.Testing 10.x.
#   --postgres   Databases/DatabaseContainerFixture and PostgreSqlContainerFixture. Requires
#                Testcontainers.PostgreSql, Respawn and Npgsql 10.x.
#   --sqlserver  Databases/DatabaseContainerFixture and SqlServerContainerFixture. Requires
#                Testcontainers.MsSql, Respawn and Microsoft.Data.SqlClient 6.1.x.
#   --tests      xUnit v3 tests of the kit (namespace <ns>.Tests) for a test project; they need --web.
#   Every group needs xunit.v3 (test project) or xunit.v3.extensibility.core (shared support project).
#
# Examples:
#   install-testing-kit.sh tests/MyApp.Tests.Support MyApp.Tests.Support --web --postgres
#   install-testing-kit.sh tests/MyApp.Tests.Unit MyApp.Tests.Support --tests
set -euo pipefail

SKILL_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
SRC="$SKILL_DIR/assets/code"
TESTS="$SKILL_DIR/assets/tests/Kit"

if [[ $# -lt 2 ]]; then
  sed -n '2,21p' "$0" | sed 's/^# \{0,1\}//'
  exit 2
fi

DEST="$1"; NS="$2"; shift 2
if [[ ! "$NS" =~ ^[A-Za-z_][A-Za-z0-9_]*(\.[A-Za-z_][A-Za-z0-9_]*)*$ ]]; then
  echo "Invalid namespace: $NS" >&2; exit 2
fi

web=(Eventually.cs Http/RecordedRequest.cs Http/StubHttpMessageHandler.cs Web/TestApplicationFactory.cs Web/TestAuthHandler.cs
     Web/TestAuthentication.cs Web/TestUser.cs Web/TestUserHttpClientExtensions.cs)
files=(); force=0
for arg in "$@"; do
  case "$arg" in
    --web)       files+=("${web[@]}") ;;
    --postgres)  files+=(Databases/DatabaseContainerFixture.cs Databases/PostgreSqlContainerFixture.cs) ;;
    --sqlserver) files+=(Databases/DatabaseContainerFixture.cs Databases/SqlServerContainerFixture.cs) ;;
    --tests)     for f in "$TESTS"/*.cs; do files+=("tests/$(basename "$f")"); done ;;
    --force)     force=1 ;;
    *) echo "Unknown option: $arg" >&2; exit 2 ;;
  esac
done
[[ ${#files[@]} -eq 0 ]] && files=("${web[@]}")

# Remove duplicates (DatabaseContainerFixture with both engines), keeping the order.
unique=()
for f in "${files[@]}"; do
  [[ " ${unique[*]-} " == *" $f "* ]] || unique+=("$f")
done

source_of() {
  if [[ "$1" == tests/* ]]; then echo "$TESTS/${1#tests/}"; else echo "$SRC/$1"; fi
}

# Test files go directly into the destination folder; the other groups keep their subfolders.
target_of() {
  echo "$DEST/${1#tests/}"
}

# Check everything before writing anything.
for f in "${unique[@]}"; do
  if [[ -e "$(target_of "$f")" && $force -eq 0 ]]; then
    echo "$(target_of "$f") already exists (use --force to overwrite). Nothing was copied." >&2
    exit 1
  fi
done

for f in "${unique[@]}"; do
  target="$(target_of "$f")"
  mkdir -p "$(dirname "$target")"
  sed -e "s/^namespace MyApp\.Testing/namespace $NS/" \
      -e "s/^using MyApp\.Testing/using $NS/" \
      "$(source_of "$f")" > "$target"
  echo "Copied: $target"
done

cat <<NEXT

Next steps:
  - The project targets <TargetFramework>net10.0</TargetFramework> and has <Using Include="Xunit" />.
  - Pin the packages listed in references/libraries.md (10.x Microsoft packages only) and check them with the
    check-licenses.sh script of the csharp-design-patterns skill.
  - Subclass TestApplicationFactory<Program> per application and the database fixture with CreateSchemaAsync
    applying your migrations; see assets/tests/Integration for a complete example.
  - Integration and E2E tests need Docker; run tests with 'dotnet test' and the MTP opt-in in global.json.
  - Run 'dotnet format' once: the new namespaces can change the order of the using directives.
NEXT
