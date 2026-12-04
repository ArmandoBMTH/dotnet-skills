#!/usr/bin/env bash
# Audits server-sent event code (C#, JavaScript, TypeScript) for the risks described by the skill.
#
# Usage:
#   audit-sse.sh <path>... [--strict]
#
#   --strict   Exit with code 1 when there are warnings (for CI).
#
# Rules: SSE001 hand-written streams, SSE002 unbounded or dropping buffers, SSE003 buffered HTTP reads,
# SSE004 endpoints without stream conventions, SSE005 unvalidated Last-Event-ID, SSE006 DbContext held by a stream,
# SSE007 credentials in URLs or innerHTML, SSE008 browser clients that never recover from CLOSED,
# SSE009 polling loops per connection, SSE010 async iterators without [EnumeratorCancellation].
# Suppress one finding with a comment "audit-sse: ignore SSEnnn" on the same line or the line above.
set -euo pipefail

if [[ $# -lt 1 || "$1" == "-h" || "$1" == "--help" ]]; then
  sed -n '2,13p' "$0" | sed 's/^# \{0,1\}//'
  exit 2
fi

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
exec python3 -I "$SCRIPT_DIR/audit_sse.py" "$@"
