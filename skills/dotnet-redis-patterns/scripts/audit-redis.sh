#!/usr/bin/env bash
# Audits Redis usage in C# and configuration files with heuristics (RD001-RD010).
# Usage: audit-redis.sh [path ...] [--strict]
#   Without paths, analyzes the current directory. Skips bin/ and obj/.
#   --strict  returns exit code 1 when there are findings (useful in CI).
set -euo pipefail
SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
exec python3 -I "$SCRIPT_DIR/audit_redis.py" "$@"
