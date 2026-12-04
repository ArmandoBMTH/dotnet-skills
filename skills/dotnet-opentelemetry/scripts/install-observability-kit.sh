#!/usr/bin/env bash
# Copies the observability kit into a project, using the given namespace. Never overwrites existing files unless
# --force is given.
#
# Usage:
#   install-observability-kit.sh <destination-folder> <root.namespace> [--tests] [--force]
#
#   (default)  AddObservability and ObservabilityOptions, Sampling/ (ObservabilitySampler, RandomRatioSampler),
#              Diagnostics/ (OpenTelemetryDiagnosticsLogger, DiagnosticsThrottle), Messaging/MessageTraceContext and
#              Http/ (UseServerTimingTraceparent). Written for a
#              Microsoft.NET.Sdk.Web project (its implicit usings). Requires OpenTelemetry.Extensions.Hosting 1.20.1,
#              OpenTelemetry.Exporter.OpenTelemetryProtocol 1.20.1, OpenTelemetry.Instrumentation.AspNetCore 1.20.2 and
#              OpenTelemetry.Instrumentation.Http 1.20.2 (not 1.21+ on net10.0).
#   --tests    Only the xUnit v3 tests that need no sample (namespace <ns>.Tests): MessageTraceContextTests,
#              DiagnosticsThrottleTests and ObservabilitySamplerTests. The test project needs xunit.v3 4.0.3,
#              Microsoft.Extensions.TimeProvider.Testing 10.x and a reference to the project with the kit.
#
# Examples:
#   install-observability-kit.sh src/MyApp.Api/Observability MyApp.Api.Observability
#   install-observability-kit.sh tests/MyApp.Api.Tests/Observability MyApp.Api.Observability --tests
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
  files=(MessageTraceContextTests.cs DiagnosticsThrottleTests.cs ObservabilitySamplerTests.cs)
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
  sed -e "s/^namespace MyApp\.Observability/namespace $NS/" \
      -e "s/^using MyApp\.Observability/using $NS/" \
      -e "s/\"MyApp\.Observability\.OpenTelemetrySdk\"/\"$NS.OpenTelemetrySdk\"/" \
      "$ROOT/$f" > "$DEST/$f"
  echo "Copied: $DEST/$f"
done

cat <<NEXT

Next steps:
  - builder.AddObservability(options => { options.ActivitySources.Add("..."); options.Meters.Add("..."); });
  - Set OTEL_SERVICE_NAME, and OTEL_EXPORTER_OTLP_ENDPOINT only where a collector runs; OTEL_EXPORTER_OTLP_TIMEOUT=2000.
  - Internet-facing services: "Observability": { "TrustRemoteSampling": false, "TrustRemoteBaggage": false, "SampleRatio": 0.1 }.
  - Pin the OpenTelemetry packages to 1.20.x and check with 'dotnet list package --include-transitive' that no 11.x
    package appears; check licenses with check-licenses.sh of csharp-design-patterns.
  - Outside Microsoft.NET.Sdk.Web, add the usings that the Web SDK provides implicitly.
  - Run 'dotnet format' once: the new namespaces can change the order of the using directives.
  - Test project: add <Using Include="Xunit" />.
NEXT
