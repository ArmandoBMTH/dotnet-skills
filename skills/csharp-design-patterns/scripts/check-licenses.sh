#!/usr/bin/env bash
# check-licenses.sh: checks the license of every NuGet package (direct and transitive)
# of a .NET project or solution against the permissive license policy.
#
# Usage:
#   check-licenses.sh <path/to/project.csproj | solution.sln | directory>
#
# Output: table with package, version, license and verdict (ALLOWED / FORBIDDEN / REVIEW).
# Exit code: 0 = everything allowed, 1 = forbidden packages or packages to review, 2 = error.
set -euo pipefail

if [ $# -ne 1 ]; then
  sed -n '2,9p' "$0" | sed 's/^# \{0,1\}//'
  exit 2
fi

target="$1"
script_dir="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
command -v dotnet >/dev/null || { echo "'dotnet' was not found in PATH." >&2; exit 2; }
command -v curl >/dev/null || { echo "'curl' was not found in PATH." >&2; exit 2; }

tmp="$(mktemp -d)"
trap 'rm -rf "$tmp"' EXIT

dotnet restore "$target" >/dev/null || { echo "'dotnet restore $target' failed." >&2; exit 2; }
dotnet list "$target" package --include-transitive --format json > "$tmp/packages.json" \
  || { echo "'dotnet list package' failed." >&2; exit 2; }

python3 -I "$script_dir/license_report.py" "$tmp/packages.json"
