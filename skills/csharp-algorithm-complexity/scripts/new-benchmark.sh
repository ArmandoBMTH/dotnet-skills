#!/usr/bin/env bash
# new-benchmark.sh: creates a BenchmarkDotNet project (net10.0) from the skill template.
#
# Usage:
#   new-benchmark.sh <destination-directory> <ProjectName>
#
# Example:
#   new-benchmark.sh ./benchmarks/Orders.Benchmarks Orders.Benchmarks
#
# Then:
#   dotnet add <destination-directory> reference <path/to/Project.csproj>
#   dotnet run -c Release --project <destination-directory> -- --filter '*'
set -euo pipefail

if [ $# -ne 2 ]; then
  sed -n '2,12p' "$0" | sed 's/^# \{0,1\}//'
  exit 2
fi

dest="$1"
name="$2"
script_dir="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
template="$script_dir/../assets/benchmark-template"

case "$name" in
  *[!A-Za-z0-9._-]*|"") echo "Invalid name: use letters, digits, '.', '_' or '-'." >&2; exit 2 ;;
esac

if [ -e "$dest" ] && [ -n "$(ls -A "$dest" 2>/dev/null)" ]; then
  echo "The directory '$dest' already exists and is not empty; it will not be overwritten." >&2
  exit 1
fi

command -v dotnet >/dev/null || { echo "'dotnet' was not found in PATH." >&2; exit 1; }
if ! dotnet --list-sdks | grep -q '^10\.'; then
  echo "Warning: no .NET 10 SDK was detected; the template targets net10.0." >&2
fi

mkdir -p "$dest"
cp "$template/Program.cs" "$template/AlgorithmBenchmarks.cs" "$dest/"
cp "$template/Benchmarks.csproj" "$dest/$name.csproj"

echo "Project created at $dest/$name.csproj"
echo "Next: dotnet run -c Release --project \"$dest\" -- --filter '*' --job dry"
