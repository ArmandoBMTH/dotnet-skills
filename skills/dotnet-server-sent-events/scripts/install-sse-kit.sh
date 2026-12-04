#!/usr/bin/env bash
# Copies the server-sent event kit into a project, using the given namespace. Never overwrites existing files unless
# --force is given.
#
# Usage:
#   install-sse-kit.sh <destination-folder> <root.namespace> [--valkey] [--tests] [--force]
#
#   (default)  SseEvent, SseEventHub, SseSubscription, SseConnectionPolicy, LastEventId, WithServerSentEvents(),
#              SseMetrics, the registration and Client/ (SseClient, EventSizeGuardStream). Written for a
#              Microsoft.NET.Sdk.Web project (its implicit usings); no package is needed on net10.0.
#   --valkey   Also Valkey/ (ValkeySseBackplane and its registration). Requires StackExchange.Redis 3.5.0.
#   --tests    Only the xUnit v3 tests of the kit (namespace <ns>.Tests); with --valkey also the Valkey tests.
#              The test project needs xunit.v3 4.0.3, Microsoft.Extensions.TimeProvider.Testing 10.x,
#              Microsoft.AspNetCore.Mvc.Testing 10.0.x (for TestHost), a FrameworkReference to Microsoft.AspNetCore.App,
#              a reference to the project with the kit, and for --valkey Testcontainers.Redis 4.17.0 and Docker.
#
# Examples:
#   install-sse-kit.sh src/MyApp.Api/ServerSentEvents MyApp.Api.ServerSentEvents --valkey
#   install-sse-kit.sh tests/MyApp.Api.Tests/ServerSentEvents MyApp.Api.ServerSentEvents --valkey --tests
set -euo pipefail

SKILL_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
SRC="$SKILL_DIR/assets/code"
TESTS="$SKILL_DIR/assets/tests"

if [[ $# -lt 2 ]]; then
  sed -n '2,20p' "$0" | sed 's/^# \{0,1\}//'
  exit 2
fi

DEST="$1"; NS="$2"; shift 2
NS_RE='^[A-Za-z_][A-Za-z0-9_]*(\.[A-Za-z_][A-Za-z0-9_]*)*$'
if [[ ! "$NS" =~ $NS_RE ]]; then
  echo "Invalid namespace: $NS" >&2; exit 2
fi

valkey=0; tests=0; force=0
for arg in "$@"; do
  case "$arg" in
    --valkey) valkey=1 ;;
    --tests) tests=1 ;;
    --force) force=1 ;;
    *) echo "Unknown option: $arg" >&2; exit 2 ;;
  esac
done

files=()
if [[ $tests -eq 1 ]]; then
  ROOT="$TESTS"
  files=(SseEventHubTests.cs SseConnectionPolicyTests.cs LastEventIdTests.cs EventSizeGuardStreamTests.cs SseClientTests.cs)
  if [[ $valkey -eq 1 ]]; then
    files+=(ValkeyStreamIdTests.cs ValkeyContainerFixture.cs ValkeySseBackplaneTests.cs)
  fi
else
  ROOT="$SRC"
  while IFS= read -r file; do
    files+=("${file#"$ROOT"/}")
  done < <(find "$ROOT" -name '*.cs' -not -path "*/Valkey/*" | sort)
  if [[ $valkey -eq 1 ]]; then
    while IFS= read -r file; do
      files+=("${file#"$ROOT"/}")
    done < <(find "$ROOT/Valkey" -name '*.cs' | sort)
  fi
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
  sed -e "s/^namespace MyApp\.ServerSentEvents/namespace $NS/" \
      -e "s/^using MyApp\.ServerSentEvents/using $NS/" \
      -e "s/\"MyApp\.ServerSentEvents\"/\"$NS\"/" \
      "$ROOT/$f" > "$DEST/$f"
  echo "Copied: $DEST/$f"
done

cat <<NEXT

Next steps:
  - builder.Services.AddServerSentEvents(); builder.Services.AddSseEventHub("orders");
    then map the stream as in SKILL.md (LastEventId.TryRead, SseConnectionPolicy.Apply, WithServerSentEvents()).
  - Add a concurrency rate limiter per user for the stream endpoint (references/connections-and-lifetime.md).
  - --valkey: register one IConnectionMultiplexer (see dotnet-redis-patterns) and AddValkeySseBackplane("orders", ...);
    pin StackExchange.Redis 3.5.0 (MIT) and check licenses with check-licenses.sh of csharp-design-patterns.
  - Outside Microsoft.NET.Sdk.Web, add the usings that the Web SDK provides implicitly.
  - The meter is named after your namespace; rename the myapp.sse.* metric names in SseMetrics to your convention.
  - Run 'dotnet format' once: the new namespaces can change the order of the using directives.
  - Test project: add <Using Include="Xunit" />; the Valkey tests need Docker.
NEXT
