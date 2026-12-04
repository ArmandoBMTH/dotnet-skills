#!/usr/bin/env bash
# Creates the sample solution: scaffold-solution.sh, the Orders and Catalog modules with add-module.sh, then the sample
# code (assets/sample) on top, with its tests registered in the solution.
#
# Usage:
#   create-sample.sh <destination-folder>
set -euo pipefail

if [[ $# -ne 1 ]]; then
  sed -n '2,6p' "$0" | sed 's/^# \{0,1\}//'
  exit 2
fi

SKILL_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
DEST="$1"
bash "$SKILL_DIR/scripts/scaffold-solution.sh" "$DEST" EnterprisePlatform >/dev/null
bash "$SKILL_DIR/scripts/add-module.sh" "$DEST" Orders >/dev/null
bash "$SKILL_DIR/scripts/add-module.sh" "$DEST" Catalog >/dev/null
cp -R "$SKILL_DIR/assets/sample/." "$DEST/"
cd "$DEST"
# Only the sample's test projects are new; the others are already in the solution.
find tests -name '*.csproj' | sort | while read -r project; do
  if ! grep -qF "$project" EnterprisePlatform.slnx; then
    dotnet sln EnterprisePlatform.slnx add "$project" >/dev/null
  fi
done
echo "Created the sample in $DEST: dotnet build && dotnet test (functional and integration tests need Docker)."
