#!/usr/bin/env bash
# Audits input validation in C# files and project files with heuristics (IV001-IV012).
# Usage: audit-validation.sh [path ...] [--strict]
#   Without paths, analyzes the current directory. Skips bin/ and obj/.
#   --strict  returns exit code 1 when there are findings (useful in CI).
set -euo pipefail
SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
exec python3 -I "$SCRIPT_DIR/audit_validation.py" "$@"
