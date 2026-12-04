#!/usr/bin/env bash
# Audits logging, tracing and metrics code (C# and project files) for the risks described by the skill.
#
# Usage:
#   audit-observability.sh <path>... [--strict]
#
#   --strict   Exit with code 1 when there are warnings (for CI).
#
# Rules: OBS001 interpolated log messages, OBS002 concatenated log messages, OBS003 direct console output,
# OBS004 ActivitySource or Meter created outside a static field, OBS005 custom correlation ids,
# OBS006 sensitive placeholders in log templates, OBS007 AlwaysOnSampler or synchronous export processors,
# OBS008 OpenTelemetry 1.21+ packages (net10.0 rule), OBS009 trace-based log sampling,
# OBS010 HttpContext.TraceIdentifier as a correlation id, OBS011 activities started without 'using',
# OBS012 OTLP exporter added without an endpoint check.
# Suppress one finding with a comment "audit-observability: ignore OBSnnn" on the same line or the line above.
set -euo pipefail

if [[ $# -lt 1 || "$1" == "-h" || "$1" == "--help" ]]; then
  sed -n '2,15p' "$0" | sed 's/^# \{0,1\}//'
  exit 2
fi

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
exec python3 -I "$SCRIPT_DIR/audit_observability.py" "$@"
