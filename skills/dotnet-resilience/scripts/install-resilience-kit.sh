#!/usr/bin/env bash
# Copies the resilience kit into a project, using the given namespace. Never overwrites existing files unless --force
# is given.
#
# Usage:
#   install-resilience-kit.sh <destination-folder> <root.namespace> [--tests] [--force]
#
#   (default)  Http/ (AddResilientHttpClient, ResilientHttpClientOptions, IdempotentRequests), Pipelines/
#              (AddDependencyResiliencePipeline, TransientFailures), Workers/ (ResilientBackgroundService,
#              AddResilientWorker) and Data/ (SaveChangesOnceAsync, ProcessedOperation). Written for a
#              Microsoft.NET.Sdk.Web project (its implicit usings and health checks). Requires
#              Microsoft.Extensions.Http.Resilience 10.11.1, Polly.Core, Polly.Extensions and Polly.RateLimiting 8.9.1,
#              and Microsoft.EntityFrameworkCore.Relational 10.0.15 (delete Data/ if the project has no EF Core).
#   --tests    Only the xUnit v3 tests that need no sample (namespace <ns>.Tests): ResilientHttpClientTests,
#              DependencyPipelineTests, ResilientBackgroundServiceTests, SaveChangesOnceTests and StubHttpHandler.
#              The test project needs xunit.v3 4.0.3, Microsoft.Extensions.TimeProvider.Testing 10.11.1,
#              Microsoft.EntityFrameworkCore.Sqlite 10.0.15, a FrameworkReference to Microsoft.AspNetCore.App and a
#              reference to the project with the kit.
#
# Examples:
#   install-resilience-kit.sh src/MyApp.Api/Resilience MyApp.Api.Resilience
#   install-resilience-kit.sh tests/MyApp.Api.Tests/Resilience MyApp.Api.Resilience --tests
set -euo pipefail

SKILL_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
SRC="$SKILL_DIR/assets/code"
TESTS="$SKILL_DIR/assets/tests"

if [[ $# -lt 2 ]]; then
  sed -n '2,22p' "$0" | sed 's/^# \{0,1\}//'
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
  files=(ResilientHttpClientTests.cs DependencyPipelineTests.cs ResilientBackgroundServiceTests.cs SaveChangesOnceTests.cs StubHttpHandler.cs)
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
  sed -e "s/^namespace MyApp\.Resilience/namespace $NS/" \
      -e "s/^using MyApp\.Resilience/using $NS/" \
      "$ROOT/$f" > "$DEST/$f"
  echo "Copied: $DEST/$f"
done

cat <<NEXT

Next steps:
  - Pin Polly.Core, Polly.Extensions and Polly.RateLimiting to 8.9.1 (Microsoft.Extensions.Resilience brings 8.4.2) and
    check with 'dotnet list package --include-transitive' that no 11.x Microsoft package appears; check licenses with
    check-licenses.sh of csharp-design-patterns.
  - HTTP: services.AddResilientHttpClient<IClient, Client>(configuration.GetSection("Dependencies:Name"));
    WithIdempotencyKey(operationId) on POST/PATCH that the server deduplicates.
  - Other dependencies: services.AddDependencyResiliencePipeline("name", section, TransientFailures.IsNetworkFailure).
  - Workers: derive from ResilientBackgroundService; services.AddResilientWorker<TWorker>(); map the "workers" health
    checks to their own endpoint.
  - EF Core: modelBuilder.AddProcessedOperations() in OnModelCreating, then add a migration; EnableRetryOnFailure with
    a bounded maxRetryCount and maxRetryDelay.
  - Outside Microsoft.NET.Sdk.Web, add the usings that the Web SDK provides implicitly.
  - Run 'dotnet format' once: the new namespaces can change the order of the using directives.
  - Test project: add <Using Include="Xunit" />.
NEXT
