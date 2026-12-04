#!/usr/bin/env bash
# security-scan.sh: security review of a .NET repository or project in three stages:
#   1. Insecure patterns (OWASP Top 10:2025 + CWE) in code, Razor and configuration
#   2. Build with the Roslyn security analyzers (AnalysisModeSecurity=All)
#   3. Vulnerable NuGet packages, direct and transitive
#
# Usage:
#   security-scan.sh <repo-path|project.csproj|solution.sln> [--patterns-only]
#                    [--min-severity low|medium|high|critical] [--exclude folder ...]
#
# Exit code: 0 with no high/critical findings, 1 if there are any, 2 on incorrect usage.
set -uo pipefail

script_dir="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
[ $# -ge 1 ] || { sed -n '2,11p' "$0" | sed 's/^# \{0,1\}//'; exit 2; }

target="$1"; shift
patterns_only=""
pattern_args=()
while [ $# -gt 0 ]; do
  case "$1" in
    --patterns-only) patterns_only="1"; shift ;;
    --min-severity) pattern_args+=("$1" "$2"); shift 2 ;;
    --exclude) pattern_args+=("--exclude"); shift; while [ $# -gt 0 ] && [[ "$1" != --* ]]; do pattern_args+=("$1"); shift; done ;;
    *) echo "Unknown option: $1" >&2; exit 2 ;;
  esac
done

scan_root="$target"; [ -f "$target" ] && scan_root="$(dirname "$target")"
status=0

echo "═══ 1/3 Insecure patterns ═══"
python3 -I "$script_dir/security_scan.py" "$scan_root" ${pattern_args[@]+"${pattern_args[@]}"} || status=1
[ -n "$patterns_only" ] && exit $status

# Project or solution for the build stages.
build_target="$target"
if [ -d "$target" ]; then
  build_target="$(find "$target" -maxdepth 2 \( -name '*.slnx' -o -name '*.sln' \) | head -1)"
  [ -z "$build_target" ] && build_target="$(find "$target" -maxdepth 3 -name '*.csproj' -not -path '*/bin/*' -not -path '*/obj/*' | head -1)"
fi
if [ -z "$build_target" ]; then
  echo "No solution or project found to build; skipping stages 2 and 3."
  exit $status
fi

echo; echo "═══ 2/3 Security analyzers (build) ═══"
build_log="$(mktemp)"; trap 'rm -f "$build_log"' EXIT
dotnet build "$build_target" -p:AnalysisModeSecurity=All -p:AnalysisLevel=latest --no-incremental > "$build_log" 2>&1
grep -oE "(warning|error) (CA2[0-9]{3}|CA3[0-9]{3}|CA5[0-9]{3}|EF100[0-9]|SYSLIB00(11|14|60)|NU190[1-5]): [^[]+" "$build_log" | sort -u
security_count=$(grep -cE "(warning|error) (CA2(1|3)[0-9]{2}|CA3[0-9]{3}|CA5[0-9]{3}|EF1003|SYSLIB0011|NU190[34])" "$build_log" || true)
if grep -q "error" "$build_log" && ! grep -q "Build succeeded" "$build_log"; then
  echo "The build failed (review the errors, some may be security-related)."; status=1
fi
[ "${security_count:-0}" -gt 0 ] && status=1
echo "Compiler security warnings: ${security_count:-0}"

echo; echo "═══ 3/3 Vulnerable packages ═══"
vulnerable="$(dotnet list "$build_target" package --vulnerable --include-transitive 2>&1)"
echo "$vulnerable" | grep -E ">|has the following vulnerable|no vulnerable" | head -40
if echo "$vulnerable" | grep -qiE "High|Critical"; then status=1; fi

exit $status
