#!/usr/bin/env bash
# Audits .NET test code for low-value and fragile tests with heuristics (TS001-TS014).
# Usage: audit-tests.sh [path ...] [--strict]
#   Without paths, analyzes the current directory. Skips bin/, obj/ and TestResults/.
#   Only files that contain test attributes or live under a folder whose name contains "test" are checked,
#   plus project files (license policy, EF Core InMemory).
#   --strict  returns exit code 1 when there are findings (useful in CI).
set -euo pipefail
SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
exec python3 -I "$SCRIPT_DIR/audit_tests.py" "$@"
