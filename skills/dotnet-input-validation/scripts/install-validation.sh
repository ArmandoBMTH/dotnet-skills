#!/usr/bin/env bash
# Copies the reusable validation code into a project, using the given namespaces. Never
# overwrites existing files unless --force is given.
#
# Usage:
#   install-validation.sh <destination-folder> <root.namespace> <results.namespace> [--core] [--http] [--messaging] [--caching] [--blazor] [--tests] [--force]
#
#   <results.namespace>  Namespace of the Result pattern code (Error, Result) installed with the
#                        install-result-pattern.sh script of the csharp-result-pattern skill.
#   --core       TextRules, InputFormats, PropertyPath, FluentValidationResultExtensions, RuleBuilderExtensions
#                (default when no group is given; requires FluentValidation).
#   --http       Http/ValidationEndpointFilter*.cs (Minimal APIs; Microsoft.NET.Sdk.Web; ResultHttpExtensions);
#                adds --core.
#   --messaging  Messaging/*.cs (inbound message validator); adds --core.
#   --caching    Caching/CacheKeyBuilder.cs (no dependencies).
#   --blazor     Blazor/*.cs (FluentValidation for EditForm; Microsoft.AspNetCore.Components.Forms).
#   --tests      Example xUnit v3 tests (namespace <ns>.Tests) for every group; the project they reference
#                must contain all the groups, or delete the tests of the groups you did not install.
#
# Examples:
#   install-validation.sh src/MyApp.Application MyApp.Application.Validation MyApp.Core.Results --core --messaging --caching
#   install-validation.sh src/MyApp.Api MyApp.Application.Validation MyApp.Core.Results --http
set -euo pipefail

SKILL_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
SRC="$SKILL_DIR/assets/code"
TESTS="$SKILL_DIR/assets/tests"

if [[ $# -lt 3 ]]; then
  sed -n '2,22p' "$0" | sed 's/^# \{0,1\}//'
  exit 2
fi

DEST="$1"; NS="$2"; RESULTS_NS="$3"; shift 3
NS_RE='^[A-Za-z_][A-Za-z0-9_]*(\.[A-Za-z_][A-Za-z0-9_]*)*$'
for value in "$NS" "$RESULTS_NS"; do
  if [[ ! "$value" =~ $NS_RE ]]; then
    echo "Invalid namespace: $value" >&2; exit 2
  fi
done

core=(TextRules.cs InputFormats.cs PropertyPath.cs FluentValidationResultExtensions.cs RuleBuilderExtensions.cs)
files=(); force=0; needs_core=0; has_core=0
for arg in "$@"; do
  case "$arg" in
    --core)      files+=("${core[@]}"); has_core=1 ;;
    --http)      files+=(Http/ValidationEndpointFilter.cs Http/ValidationEndpointFilterExtensions.cs); needs_core=1 ;;
    --messaging) files+=(Messaging/MessageEnvelope.cs Messaging/MessageContract.cs Messaging/MessageSerialization.cs Messaging/MessageErrors.cs Messaging/InboundMessageValidator.cs); needs_core=1 ;;
    --caching)   files+=(Caching/CacheKeyBuilder.cs) ;;
    --blazor)    files+=(Blazor/FieldPathResolver.cs Blazor/EditContextValidation.cs Blazor/FluentValidationValidator.cs) ;;
    --tests)     for f in "$TESTS"/*.cs; do files+=("tests/$(basename "$f")"); done ;;
    --force)     force=1 ;;
    *) echo "Unknown option: $arg" >&2; exit 2 ;;
  esac
done
[[ ${#files[@]} -eq 0 ]] && files=("${core[@]}") && has_core=1

# --http and --messaging use TextRules and the Result adapter of --core.
if [[ $needs_core -eq 1 && $has_core -eq 0 ]]; then
  echo "Adding --core: --http and --messaging depend on it." >&2
  files+=("${core[@]}")
fi

source_of() {
  if [[ "$1" == tests/* ]]; then echo "$TESTS/${1#tests/}"; else echo "$SRC/$1"; fi
}

# Test files go directly into the destination folder; the other groups keep their subfolders.
target_of() {
  echo "$DEST/${1#tests/}"
}

# Check everything before writing anything.
for f in "${files[@]}"; do
  if [[ -e "$(target_of "$f")" && $force -eq 0 ]]; then
    echo "$(target_of "$f") already exists (use --force to overwrite). Nothing was copied." >&2
    exit 1
  fi
done

for f in "${files[@]}"; do
  target="$(target_of "$f")"
  mkdir -p "$(dirname "$target")"
  sed -e "s/^namespace MyApp\.Validation/namespace $NS/" \
      -e "s/^using MyApp\.Validation/using $NS/" \
      -e "s/^using MyApp\.Results;/using $RESULTS_NS;/" \
      "$(source_of "$f")" > "$target"
  echo "Copied: $target"
done

cat <<NEXT

Next steps:
  - The project targets <TargetFramework>net10.0</TargetFramework>.
  - Add FluentValidation and FluentValidation.DependencyInjectionExtensions 12.x (Apache-2.0) and check
    their licenses with the check-licenses.sh script of the csharp-design-patterns skill.
  - --http needs ResultHttpExtensions (install-result-pattern.sh --http) in a referenced project.
  - Register validators: services.AddValidatorsFromAssemblyContaining<YourValidator>();
  - --messaging: services.AddSingleton(TimeProvider.System); services.AddSingleton<InboundMessageValidator>();
NEXT
