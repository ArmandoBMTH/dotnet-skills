#!/usr/bin/env bash
# Copies the reusable Redis code into a project, using the given namespaces. Never overwrites
# existing files unless --force is given.
#
# Usage:
#   install-redis-patterns.sh <destination-folder> <root.namespace> <results.namespace> [--tests] [--force]
#
#   <results.namespace>  Namespace of the Result pattern code (Error, Result) installed with the
#                        install-result-pattern.sh script of the csharp-result-pattern skill.
#   (default)  RedisKeyspace, RedisServiceCollectionExtensions and the Caching, Locking, Claims and
#              Idempotency folders. Requires Microsoft.NET.Sdk.Web (or FrameworkReference Microsoft.AspNetCore.App),
#              StackExchange.Redis 3.x, Microsoft.Extensions.Caching.StackExchangeRedis 10.0.x and
#              Microsoft.Extensions.Caching.Hybrid 10.x.
#   --tests    Only the xUnit v3 integration tests (namespace <ns>.Tests) with the Valkey container fixture;
#              the test project needs Testcontainers.Redis 4.17.0, Docker and a reference to the project with the code.
#
# Examples:
#   install-redis-patterns.sh src/MyApp.Infrastructure MyApp.Infrastructure.Redis MyApp.Core.Results
#   install-redis-patterns.sh tests/MyApp.Infrastructure.Tests MyApp.Infrastructure.Redis MyApp.Core.Results --tests
set -euo pipefail

SKILL_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
SRC="$SKILL_DIR/assets/code"
TESTS="$SKILL_DIR/assets/tests"

if [[ $# -lt 3 ]]; then
  sed -n '2,19p' "$0" | sed 's/^# \{0,1\}//'
  exit 2
fi

DEST="$1"; NS="$2"; RESULTS_NS="$3"; shift 3
NS_RE='^[A-Za-z_][A-Za-z0-9_]*(\.[A-Za-z_][A-Za-z0-9_]*)*$'
for value in "$NS" "$RESULTS_NS"; do
  if [[ ! "$value" =~ $NS_RE ]]; then
    echo "Invalid namespace: $value" >&2; exit 2
  fi
done

tests=0; force=0
for arg in "$@"; do
  case "$arg" in
    --tests) tests=1 ;;
    --force) force=1 ;;
    *) echo "Unknown option: $arg" >&2; exit 2 ;;
  esac
done

if [[ $tests -eq 1 ]]; then
  ROOT="$TESTS"
else
  ROOT="$SRC"
fi

files=()
while IFS= read -r file; do
  files+=("${file#"$ROOT"/}")
done < <(find "$ROOT" -name '*.cs' | sort)

# Check everything before writing anything.
for f in "${files[@]}"; do
  if [[ -e "$DEST/$f" && $force -eq 0 ]]; then
    echo "$DEST/$f already exists (use --force to overwrite). Nothing was copied." >&2
    exit 1
  fi
done

for f in "${files[@]}"; do
  mkdir -p "$(dirname "$DEST/$f")"
  sed -e "s/^namespace MyApp\.Redis/namespace $NS/" \
      -e "s/^using MyApp\.Redis/using $NS/" \
      -e "s/^using MyApp\.Results;/using $RESULTS_NS;/" \
      "$ROOT/$f" > "$DEST/$f"
  echo "Copied: $DEST/$f"
done

cat <<NEXT

Next steps:
  - builder.Services.AddRedisPatterns(builder.Configuration.GetConnectionString("Redis")!, keyPrefix: "my-app");
  - Pin StackExchange.Redis 3.x, Microsoft.Extensions.Caching.StackExchangeRedis 10.0.x and Microsoft.Extensions.Caching.Hybrid 10.x
    (MIT); check them with the check-licenses.sh script of the csharp-design-patterns skill.
  - Use Valkey as the server, self-hosted or managed (see references/server-and-licensing.md).
  - Tests: Docker must be running; the fixture starts valkey/valkey:9.2.1 with Testcontainers.
  - Run 'dotnet format' once: the new namespaces can change the order of the using directives.
  - Test project: add <Using Include="Xunit" /> (the tests rely on a global using).
NEXT
