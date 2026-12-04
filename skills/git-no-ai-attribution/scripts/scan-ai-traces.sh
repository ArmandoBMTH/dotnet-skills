#!/usr/bin/env bash
# scan-ai-traces.sh: detects AI attribution traces (Claude, Anthropic, etc.).
#
# Usage:
#   scan-ai-traces.sh --staged             Added lines in the staging area (git diff --cached)
#   scan-ai-traces.sh --worktree           Added lines not yet staged (git diff)
#   scan-ai-traces.sh --range <range>      Commit messages, authors and committers (e.g. @{upstream}..HEAD)
#   scan-ai-traces.sh --text <file|->      Free text (PR body, commit message)
#   scan-ai-traces.sh --files <path>...    Whole files
#
# Exit code: 0 = clean, 1 = traces found, 2 = usage error.
set -uo pipefail
export LC_ALL=C

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
PATTERNS="$SCRIPT_DIR/patterns-scan.txt"

usage() { sed -n '2,11p' "$0" | sed 's/^# \{0,1\}//'; exit 2; }
[ $# -ge 1 ] || usage
[ -r "$PATTERNS" ] || { echo "Cannot find $PATTERNS" >&2; exit 2; }

# Prefixes "file:line:" to every added line of a unified diff.
added_lines() {
  awk '
    /^\+\+\+ / { f = substr($0, 5); sub(/^b\//, "", f); next }
    /^@@ /     { split($3, a, ","); n = substr(a[1], 2) + 0; next }
    /^\+/      { print f ":" n ": " substr($0, 2); n++; next }
    /^ /       { n++ }
  '
}

match_patterns() { grep -i -E -f "$PATTERNS"; }

mode="$1"; shift
case "$mode" in
  --staged)   out="$(git diff --cached -U0 --no-color --no-ext-diff | added_lines | match_patterns)" ;;
  --worktree) out="$(git diff -U0 --no-color --no-ext-diff | added_lines | match_patterns)" ;;
  --range)
    [ $# -eq 1 ] || usage
    # An invalid range must not be reported as clean.
    git rev-list --quiet "$1" -- 2>/dev/null || { echo "Invalid range: $1" >&2; exit 2; }
    # A unit-separator marker carries the short hash; every following line is prefixed with "hash: ".
    out="$(git log --no-color --format=$'\x1f%h%n%an <%ae>%n%cn <%ce>%n%B' "$1" \
      | awk '/^\x1f/ { h = substr($0, 2); next } { print h ": " $0 }' | match_patterns)"
    ;;
  --text)
    [ $# -eq 1 ] || usage
    if [ "$1" = "-" ]; then out="$(match_patterns)"; else out="$(match_patterns < "$1")"; fi
    ;;
  --files)
    [ $# -ge 1 ] || usage
    out="$(grep -n -H -i -E -f "$PATTERNS" -- "$@")"
    ;;
  -h|--help) usage ;;
  *) usage ;;
esac

if [ -n "$out" ]; then
  echo "AI attribution traces found ($mode):"
  printf '%s\n' "$out"
  echo
  echo "Review each match: remove the attribution, keep functional references (SDK, models, CLAUDE.md)."
  exit 1
fi
echo "No AI attribution traces ($mode)."
exit 0
