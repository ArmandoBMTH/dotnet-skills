#!/usr/bin/env bash
# check-migrations.sh - Migration checks for CI or before opening a pull request.
#   1. Fails if the model has changes without a migration (has-pending-model-changes).
#   2. Generates the idempotent SQL script of all migrations for review.
#
# Usage:
#   check-migrations.sh --project <path.csproj> [--startup-project <path.csproj>]
#                       [--context <Name>] [--framework <tfm>] [--output <file.sql>]
#
# Requires dotnet-ef (a local tool manifest is recommended: dotnet tool restore).
set -euo pipefail

common=()
output="artifacts/migrations.sql"
while [ $# -gt 0 ]; do
  case "$1" in
    --project|--startup-project|--context|--framework) common+=("$1" "$2"); shift 2 ;;
    --output) output="$2"; shift 2 ;;
    -h|--help) sed -n '2,10p' "$0" | sed 's/^# \{0,1\}//'; exit 0 ;;
    *) echo "Unknown option: $1" >&2; exit 2 ;;
  esac
done
[ ${#common[@]} -gt 0 ] || { sed -n '2,10p' "$0" | sed 's/^# \{0,1\}//'; exit 2; }

dotnet tool restore >/dev/null 2>&1 || true

echo "→ Building once"
dotnet ef dbcontext list "${common[@]}" >/dev/null

echo "→ Looking for model changes without a migration"
if ! dotnet ef migrations has-pending-model-changes "${common[@]}" --no-build; then
  echo "✗ The model has changes without a migration. Run: dotnet ef migrations add <Name> ${common[*]}" >&2
  exit 1
fi

echo "→ Generating the idempotent script at $output"
mkdir -p "$(dirname "$output")"
if dotnet ef migrations script --idempotent --output "$output" "${common[@]}" --no-build 2>/dev/null; then
  echo "✓ Script ready for review: $output"
else
  # SQLite does not support idempotent scripts, so the full script is generated.
  dotnet ef migrations script --output "$output" "${common[@]}" --no-build
  echo "✓ Script (not idempotent; the provider does not support it) ready for review: $output"
fi
