#!/usr/bin/env bash
# Copies the reference implementation of the Result pattern into a project, using the given
# namespace. Never overwrites existing files unless --force is given.
#
# Usage:
#   install-result-pattern.sh <destination-folder> <root.namespace> [--core] [--http] [--mvc] [--tests] [--force]
#
#   --core   ErrorType.cs, Error.cs, Result.cs, ResultExtensions.cs (default when no option is given).
#            They must stay in the SAME project: ResultExtensions uses internal members.
#   --http   ResultHttpExtensions.cs (Minimal APIs; requires Microsoft.NET.Sdk.Web).
#   --mvc    ResultActionResultExtensions.cs (MVC controllers; uses ToStatusCode from --http).
#   --tests  ResultAssertionException.cs, ResultAssertions.cs (test project; namespace <ns>.Testing).
#
# Examples:
#   install-result-pattern.sh src/MyApp.Core MyApp.Core.Results
#   install-result-pattern.sh src/MyApp.Api MyApp.Core.Results --http --mvc
#   install-result-pattern.sh tests/MyApp.Tests MyApp.Core.Results --tests
set -euo pipefail

SKILL_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
SRC="$SKILL_DIR/assets/code"

if [[ $# -lt 2 ]]; then
  sed -n '2,17p' "$0" | sed 's/^# \{0,1\}//'
  exit 2
fi

DEST="$1"; NS="$2"; shift 2
if [[ ! "$NS" =~ ^[A-Za-z_][A-Za-z0-9_]*(\.[A-Za-z_][A-Za-z0-9_]*)*$ ]]; then
  echo "Invalid namespace: $NS" >&2; exit 2
fi

files=(); force=0
for arg in "$@"; do
  case "$arg" in
    --core)  files+=(ErrorType.cs Error.cs Result.cs ResultExtensions.cs) ;;
    --http)  files+=(ResultHttpExtensions.cs) ;;
    --mvc)   files+=(ResultActionResultExtensions.cs) ;;
    --tests) files+=(ResultAssertionException.cs ResultAssertions.cs) ;;
    --force) force=1 ;;
    *) echo "Unknown option: $arg" >&2; exit 2 ;;
  esac
done
[[ ${#files[@]} -eq 0 ]] && files=(ErrorType.cs Error.cs Result.cs ResultExtensions.cs)

mkdir -p "$DEST"

# Check everything before writing anything.
for f in "${files[@]}"; do
  if [[ -e "$DEST/$f" && $force -eq 0 ]]; then
    echo "$DEST/$f already exists (use --force to overwrite). Nothing was copied." >&2
    exit 1
  fi
done

for f in "${files[@]}"; do
  sed -e "s/^namespace MyApp\.Results\.Testing;/namespace $NS.Testing;/" \
      -e "s/^namespace MyApp\.Results;/namespace $NS;/" \
      "$SRC/$f" > "$DEST/$f"
  echo "Copied: $DEST/$f"
done

cat <<EOF

Next steps:
  - The destination project targets <TargetFramework>net10.0</TargetFramework> (C# 14 extension members).
  - Add 'using $NS;' (or a global using) where Result is used.
  - --http/--mvc require the web SDK and a reference to the core project.
EOF
