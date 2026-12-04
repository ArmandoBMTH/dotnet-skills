#!/usr/bin/env bash
# detect-ef-approach.sh - Tells whether the repository uses EF Core Code First (migrations),
# Database First (scaffolding) or does not use EF Core yet.
#
# Usage:
#   detect-ef-approach.sh [repository-root] [--json]
#
# Analyzes the current directory by default. It does not build or run project code.
set -euo pipefail

script_dir="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
root="."
json=""
for arg in "$@"; do
  case "$arg" in
    --json) json="--json" ;;
    -h|--help) sed -n '2,8p' "$0" | sed 's/^# \{0,1\}//'; exit 0 ;;
    *) root="$arg" ;;
  esac
done

command -v python3 >/dev/null || { echo "python3 is required." >&2; exit 2; }
python3 -I "$script_dir/detect_ef_approach.py" "$root" ${json:+"$json"}
