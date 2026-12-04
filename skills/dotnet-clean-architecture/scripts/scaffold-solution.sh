#!/usr/bin/env bash
# Creates a modular monolith with the Clean Architecture layout of the skill (the tree in references/solution-structure.md):
# root files, SharedKernel, the three BuildingBlocks, the Host, the shared test project and the architecture tests, all
# in an .slnx solution. Modules are added afterwards with add-module.sh.
#
# Usage:
#   scaffold-solution.sh <destination-folder> <Prefix>
#
#   <Prefix>   The root name of every project and namespace, for example EnterprisePlatform or Contoso.Platform.
#
# Requires the sibling skills csharp-coding-standards (.editorconfig, Directory.Build.props/targets),
# csharp-result-pattern (Result and Error in the SharedKernel) and dotnet-testing (test kit in tests/Testing), installed
# next to this skill. The destination must not exist or must be empty; nothing is overwritten.
#
# Example:
#   scaffold-solution.sh ~/src/contoso-platform Contoso.Platform
set -euo pipefail

if [[ $# -ne 2 ]]; then
  sed -n '2,17p' "$0" | sed 's/^# \{0,1\}//'
  exit 2
fi

DEST="$1"; PREFIX="$2"
if [[ ! "$PREFIX" =~ ^[A-Z][A-Za-z0-9]*(\.[A-Z][A-Za-z0-9]*)*$ ]]; then
  echo "Invalid prefix: $PREFIX (PascalCase segments separated by dots)" >&2; exit 2
fi
if [[ -e "$DEST" && -n "$(ls -A "$DEST" 2>/dev/null)" ]]; then
  echo "$DEST exists and is not empty. Nothing was created." >&2; exit 1
fi

SKILL_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
SKILLS="$(dirname "$SKILL_DIR")"
for sibling in csharp-coding-standards/scripts/install-standards.sh csharp-result-pattern/scripts/install-result-pattern.sh dotnet-testing/scripts/install-testing-kit.sh; do
  if [[ ! -f "$SKILLS/$sibling" ]]; then
    echo "Missing sibling skill script: $SKILLS/$sibling" >&2; exit 1
  fi
done
command -v dotnet >/dev/null || { echo "The .NET 10 SDK is required (dotnet)." >&2; exit 1; }

mkdir -p "$DEST"
DEST="$(cd "$DEST" && pwd)"
cp -R "$SKILL_DIR/assets/template/." "$DEST/"
SNAKE="$(python3 -I -c 'import re,sys; print(re.sub(r"(?<=[a-z0-9])(?=[A-Z])|(?<=[A-Z])(?=[A-Z][a-z])", "_", sys.argv[1].replace(".", "")).lower())' "$PREFIX")"
python3 -I "$SKILL_DIR/scripts/rename_tokens.py" "$DEST" "EnterprisePlatform=$PREFIX" "enterprise_platform=$SNAKE" "enterprise-platform=${SNAKE//_/-}"

# Coding standards at the root (analyzers, warnings as errors, documentation).
bash "$SKILLS/csharp-coding-standards/scripts/install-standards.sh" "$DEST" >/dev/null

# Result and Error in the SharedKernel: Error and ErrorType in Errors/, Result and its extensions in Results/. All four keep
# one namespace (<Prefix>.SharedKernel.Results): every kit of the sibling skills takes a single results namespace.
KERNEL="$DEST/src/SharedKernel/$PREFIX.SharedKernel"
TMP="$(mktemp -d)"; trap 'rm -rf "$TMP"' EXIT
bash "$SKILLS/csharp-result-pattern/scripts/install-result-pattern.sh" "$TMP/core" "$PREFIX.SharedKernel.Results" --core >/dev/null
mkdir -p "$KERNEL/Errors" "$KERNEL/Results"
cp "$TMP/core/Error.cs" "$TMP/core/ErrorType.cs" "$KERNEL/Errors/"
cp "$TMP/core/Result.cs" "$TMP/core/ResultExtensions.cs" "$KERNEL/Results/"

# HTTP translation of results (Problem Details) in the presentation building block.
bash "$SKILLS/csharp-result-pattern/scripts/install-result-pattern.sh" \
  "$DEST/src/BuildingBlocks/$PREFIX.BuildingBlocks.Presentation/Http/ProblemDetails" \
  "$PREFIX.BuildingBlocks.Presentation.Http.Problems" --http >/dev/null
# Its namespace is not the results namespace: import Result and Error explicitly.
HTTP_RESULTS="$DEST/src/BuildingBlocks/$PREFIX.BuildingBlocks.Presentation/Http/ProblemDetails/ResultHttpExtensions.cs"
{ echo "using $PREFIX.SharedKernel.Results;"; cat "$HTTP_RESULTS"; } > "$TMP/ResultHttpExtensions.cs" && mv "$TMP/ResultHttpExtensions.cs" "$HTTP_RESULTS"

# Test kit of dotnet-testing in tests/Testing: Web -> Factories, Databases -> TestContainers, Http -> Fixtures.
TESTING="$DEST/tests/Testing"
bash "$SKILLS/dotnet-testing/scripts/install-testing-kit.sh" "$TMP/testing" "$PREFIX.Testing" --web --postgres >/dev/null
cp "$TMP/testing/Eventually.cs" "$TESTING/"
cp "$TMP/testing/Web/"*.cs "$TESTING/Factories/"
cp "$TMP/testing/Databases/"*.cs "$TESTING/TestContainers/"
cp "$TMP/testing/Http/"*.cs "$TESTING/Fixtures/"
python3 -I - "$TESTING" "$PREFIX" <<'PY'
import pathlib, sys
root, prefix = pathlib.Path(sys.argv[1]), sys.argv[2]
for path in root.rglob("*.cs"):
    text = path.read_text(encoding="utf-8")
    for old, new in ((".Testing.Web", ".Testing.Factories"), (".Testing.Databases", ".Testing.TestContainers"), (".Testing.Http", ".Testing.Fixtures")):
        text = text.replace(prefix + old, prefix + new)
    path.write_text(text, encoding="utf-8")
PY

# The solution (.slnx is the default format of the .NET 10 SDK).
cd "$DEST"
dotnet new sln --format slnx -n "$PREFIX" >/dev/null
find src tests -name '*.csproj' | sort | while read -r project; do
  dotnet sln "$PREFIX.slnx" add "$project" >/dev/null
done

cat <<NEXT
Created $DEST ($PREFIX).

Next steps:
  - Add modules: bash $SKILL_DIR/scripts/add-module.sh $DEST Orders
  - Build and run the architecture tests: dotnet build && dotnet test --project tests/Architecture
  - Set ConnectionStrings:Database and Authentication:Schemes:Bearer (Authority, ValidAudiences) through user secrets
    or environment variables, never in appsettings.json.
  - Optional kits of the sibling skills, each in its building block (references/building-blocks.md): resilience,
    observability and Valkey (BuildingBlocks.Infrastructure), Problem Details handlers and security baseline
    (BuildingBlocks.Presentation).
NEXT
