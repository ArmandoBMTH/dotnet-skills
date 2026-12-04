#!/usr/bin/env bash
# Copies the coding-standards configuration (.editorconfig, Directory.Build.props,
# Directory.Build.targets) to the root of a repository or solution.
# Usage: install-standards.sh <repository-root> [--force] [--editorconfig-only]
# Existing files are never overwritten unless --force is given.
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
CONFIG_DIR="$SCRIPT_DIR/../assets/config"

if [[ $# -lt 1 ]]; then
  echo "Usage: $0 <repository-root> [--force] [--editorconfig-only]" >&2
  exit 2
fi

DEST="$1"
shift
FORCE=false
FILES=(.editorconfig Directory.Build.props Directory.Build.targets)
for arg in "$@"; do
  case "$arg" in
    --force) FORCE=true ;;
    --editorconfig-only) FILES=(.editorconfig) ;;
    *) echo "Unknown option: $arg" >&2; exit 2 ;;
  esac
done

if [[ ! -d "$DEST" ]]; then
  echo "Directory not found: $DEST" >&2
  exit 1
fi

status=0
for file in "${FILES[@]}"; do
  target="$DEST/$file"
  if [[ -e "$target" && "$FORCE" != true ]]; then
    echo "SKIP  $target already exists: merge the properties by hand (diff \"$target\" \"$CONFIG_DIR/$file\")"
    status=3
    continue
  fi
  cp "$CONFIG_DIR/$file" "$target"
  echo "OK    $target"
done

cat <<'NEXT'

Next steps:
  1. Remove from each .csproj the properties now set in Directory.Build.props (TargetFramework, Nullable...).
  2. dotnet build                          # IDE/CA rules run as warnings (errors with TreatWarningsAsErrors)
  3. dotnet format --verify-no-changes     # also catches IDE0049 and IDE0003, which the build skips
  4. In an existing code base, raise severities gradually instead of fixing everything at once.
NEXT
exit $status
