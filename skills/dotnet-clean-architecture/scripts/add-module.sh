#!/usr/bin/env bash
# Adds a business module to a solution created by scaffold-solution.sh: the six projects (Domain, Application,
# Infrastructure, Presentation, Contracts, Module) under src/Modules/<Module>, registered in the solution, in the host
# (Module project and ModuleRegistration) and in the architecture tests.
#
# Usage:
#   add-module.sh <repository-root> <Module>
#
#   <Module>   PascalCase name of the bounded context, for example Orders or Inventory. Its schema is snake_case
#              (orders), its permissions and routes kebab-case (purchase-orders).
#
# Example:
#   add-module.sh ~/src/contoso-platform Orders
set -euo pipefail

if [[ $# -ne 2 ]]; then
  sed -n '2,14p' "$0" | sed 's/^# \{0,1\}//'
  exit 2
fi

ROOT="$(cd "$1" && pwd)"; MODULE="$2"
if [[ ! "$MODULE" =~ ^[A-Z][A-Za-z0-9]*$ ]]; then
  echo "Invalid module name: $MODULE (PascalCase, letters and digits)" >&2; exit 2
fi

HOST_PROJECT="$(find "$ROOT/src/Host" -maxdepth 2 -name '*.Host.csproj' | head -n 1)"
if [[ -z "$HOST_PROJECT" ]]; then
  echo "No src/Host/*.Host project under $ROOT: run scaffold-solution.sh first." >&2; exit 1
fi
PREFIX="$(basename "$HOST_PROJECT" .Host.csproj)"
TARGET="$ROOT/src/Modules/$MODULE"
if [[ -e "$TARGET" ]]; then
  echo "$TARGET already exists. Nothing was created." >&2; exit 1
fi

case "$MODULE" in
  Shared|Module|Modules|Host|SharedKernel|BuildingBlocks|Common|Contracts|Testing)
    echo "Reserved module name: $MODULE (it collides with a folder, a layer or a reserved word)" >&2; exit 2 ;;
esac

REGISTRATION="$(dirname "$HOST_PROJECT")/Bootstrap/ModuleRegistration.cs"
ARCHITECTURE="$ROOT/tests/Architecture/Architecture.Tests.csproj"
# Check every marker before changing anything, so a failure leaves the solution as it was.
for pair in "$HOST_PROJECT|<!-- modules:end -->" "$REGISTRATION|// modules:end" "$ARCHITECTURE|<!-- modules:end -->"; do
  file="${pair%%|*}"; marker="${pair#*|}"
  if ! grep -qF -- "$marker" "$file" 2>/dev/null; then
    echo "Marker '$marker' not found in $file. Nothing was created." >&2; exit 1
  fi
done

SKILL_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
# PascalCase to snake_case, keeping acronyms together (HRModule -> hr_module).
SNAKE="$(python3 -I -c 'import re,sys; print(re.sub(r"(?<=[a-z0-9])(?=[A-Z])|(?<=[A-Z])(?=[A-Z][a-z])", "_", sys.argv[1]).lower())' "$MODULE")"
CAMEL="$(tr '[:upper:]' '[:lower:]' <<< "${MODULE:0:1}")${MODULE:1}"
TMP="$(mktemp -d)"; trap 'rm -rf "$TMP"' EXIT
cp -R "$SKILL_DIR/assets/module-template/." "$TMP/"
python3 -I "$SKILL_DIR/scripts/rename_tokens.py" "$TMP" \
  "EnterprisePlatform=$PREFIX" "ModuleTemplate=$MODULE" "moduleTemplate=$CAMEL" "module_template=$SNAKE" "module-template=${SNAKE//_/-}"
mkdir -p "$ROOT/src/Modules"
cp -R "$TMP/src/Modules/$MODULE" "$ROOT/src/Modules/"

# Host: the Module project and the registration.
python3 -I - "$HOST_PROJECT" "$REGISTRATION" "$ARCHITECTURE" "$PREFIX" "$MODULE" <<'PY'
import pathlib, sys
host, registration, architecture, prefix, module = sys.argv[1:]
base = f"{prefix}.Modules.{module}"

def insert(path, marker, line):
    file = pathlib.Path(path)
    text = file.read_text(encoding="utf-8")
    if marker not in text:
        sys.exit(f"Marker '{marker}' not found in {path}")
    index = text.index(marker)
    indent = text[text.rfind("\n", 0, index) + 1:index]
    file.write_text(text[:index] + line + "\n" + indent + text[index:], encoding="utf-8")

insert(host, "<!-- modules:end -->", f'<ProjectReference Include="..\\..\\Modules\\{module}\\{base}.Module\\{base}.Module.csproj" />')
insert(registration, "// modules:end", f"new {base}.{module}Module(),")
for layer in ("Domain", "Application", "Infrastructure", "Presentation", "Contracts", "Module"):
    insert(architecture, "<!-- modules:end -->", f'<ProjectReference Include="..\\..\\src\\Modules\\{module}\\{base}.{layer}\\{base}.{layer}.csproj" />')
PY

cd "$ROOT"
SOLUTION="$(find . -maxdepth 1 -name '*.slnx' | head -n 1)"
find "src/Modules/$MODULE" -name '*.csproj' | sort | while read -r project; do
  dotnet sln "$SOLUTION" add "$project" >/dev/null
done

cat <<NEXT
Added module $MODULE (schema $SNAKE).

Next steps:
  - Model the domain in $PREFIX.Modules.$MODULE.Domain; one folder per aggregate.
  - One folder per use case under Application/Features/<Aggregate>/Commands|Queries.
  - Endpoints under Presentation/Http/Endpoints/V1/<Shared|Web|Mobile>/<Aggregate>/<UseCase>.
  - First migration: dotnet ef migrations add Initial --project src/Modules/$MODULE/$PREFIX.Modules.$MODULE.Infrastructure \\
      --startup-project src/Host/$PREFIX.Host --output-dir Persistence/Migrations
  - Tests under tests/Modules/$MODULE when the first behavior exists (references/testing-and-enforcement.md).
NEXT
