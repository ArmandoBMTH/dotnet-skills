#!/usr/bin/env bash
# Audits timeouts, retries and failure handling (C# and project files) for the risks described by the skill.
#
# Usage:
#   audit-resilience.sh <path>... [--strict]
#
#   --strict   Exit with code 1 when there are warnings (otherwise the exit code is 0, as in the other audits).
#
# Rules: RSL001 HttpClient without the factory or a deadline, RSL002 standard handler retrying unsafe methods,
# RSL003 stacked resilience handlers, RSL004 hand-written retry loops, RSL005 Thread.Sleep, RSL006 explicit transaction
# outside the execution strategy, RSL007 Polly v7 or Microsoft.Extensions.Http.Polly, RSL008 exponential backoff
# without jitter, RSL009 excessive retries, RSL010 pipeline cancellation token discarded, RSL011 liveness probe running
# every health check, RSL012 resilience packages of the wrong line or old Polly 8.x.
# Suppress one finding with a comment "audit-resilience: ignore RSLnnn" on the same line or the line above.
# Not detected: handlers stacked across separate statements, or ConfigureHttpClientDefaults plus a per-client handler.
set -euo pipefail

if [[ $# -lt 1 || "$1" == "-h" || "$1" == "--help" ]]; then
  sed -n '2,15p' "$0" | sed 's/^# \{0,1\}//'
  exit 2
fi

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
exec python3 -I "$SCRIPT_DIR/audit_resilience.py" "$@"
