#!/usr/bin/env bash
# Runs the heuristic coding-standards audit over C# sources.
# Usage: audit-standards.sh <path> [<path> ...] [--strict] [--include-generated]
set -euo pipefail
SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
exec python3 -I "$SCRIPT_DIR/audit_standards.py" "$@"
