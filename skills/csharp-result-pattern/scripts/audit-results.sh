#!/usr/bin/env bash
# Audits the use of the Result pattern in C# files with heuristics (RES001-RES008).
# Usage: audit-results.sh [path ...] [--strict]
#   Without paths, analyzes the current directory. Skips bin/ and obj/.
#   --strict  returns exit code 1 when there are findings (useful in CI).
set -euo pipefail
SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
exec python3 -I "$SCRIPT_DIR/audit_results.py" "$@"
