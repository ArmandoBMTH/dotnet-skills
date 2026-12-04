#!/usr/bin/env bash
# Copies the reusable Problem Details code into a project, using the given namespace. Never
# overwrites existing files unless --force is given.
#
# Usage:
#   install-problem-details.sh <destination-folder> <root.namespace> [--server] [--client] [--tests] [--force]
#
#   --server  ProblemType, ProblemTypeCatalog, ProblemDetailsConventions, ProblemDetailsServiceCollectionExtensions,
#             ProblemExceptionHandler and RateLimiterProblemDetails (default when no group is given;
#             requires Microsoft.NET.Sdk.Web).
#   --client  Client/ProblemResponse and Client/ProblemResponseReader (namespace <ns>.Client; no ASP.NET Core
#             dependency, usable from any project that calls other APIs).
#   --tests   Example xUnit v3 tests (namespace <ns>.Tests) for both groups; the project they reference must
#             contain both groups. Test project: Microsoft.NET.Sdk + FrameworkReference Microsoft.AspNetCore.App.
#
# Examples:
#   install-problem-details.sh src/MyApp.Api MyApp.Api.Problems --server
#   install-problem-details.sh src/MyApp.Infrastructure MyApp.Infrastructure.Problems --client
set -euo pipefail

SKILL_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
SRC="$SKILL_DIR/assets/code"
TESTS="$SKILL_DIR/assets/tests"

if [[ $# -lt 2 ]]; then
  sed -n '2,18p' "$0" | sed 's/^# \{0,1\}//'
  exit 2
fi

DEST="$1"; NS="$2"; shift 2
if [[ ! "$NS" =~ ^[A-Za-z_][A-Za-z0-9_]*(\.[A-Za-z_][A-Za-z0-9_]*)*$ ]]; then
  echo "Invalid namespace: $NS" >&2; exit 2
fi

server=(ProblemType.cs ProblemTypeCatalog.cs ProblemDetailsConventions.cs ProblemDetailsServiceCollectionExtensions.cs ProblemExceptionHandler.cs RateLimiterProblemDetails.cs)
files=(); force=0
for arg in "$@"; do
  case "$arg" in
    --server) files+=("${server[@]}") ;;
    --client) files+=(Client/ProblemResponse.cs Client/ProblemResponseReader.cs) ;;
    --tests)  for f in "$TESTS"/*.cs; do files+=("tests/$(basename "$f")"); done ;;
    --force)  force=1 ;;
    *) echo "Unknown option: $arg" >&2; exit 2 ;;
  esac
done
[[ ${#files[@]} -eq 0 ]] && files=("${server[@]}")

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
  sed -e "s/^namespace MyApp\.Problems/namespace $NS/" \
      -e "s/^using MyApp\.Problems/using $NS/" \
      "$(source_of "$f")" > "$target"
  echo "Copied: $target"
done

cat <<NEXT

Next steps:
  - The project targets <TargetFramework>net10.0</TargetFramework>.
  - Server: builder.Services.AddStandardProblemDetails(catalog); then app.UseExceptionHandler() and
    app.UseStatusCodePages() first in the pipeline; RateLimiterOptions.OnRejected = RateLimiterProblemDetails.OnRejectedAsync.
  - Client: response.ReadProblemAsync(cancellationToken: cancellationToken) and map Status/Type/ErrorCodes to your own errors.
NEXT
