#!/usr/bin/env bash
# strip-ai-trailers.sh: removes AI attribution trailers and footers from a message.
#
# Usage:
#   strip-ai-trailers.sh <file>      Cleans the file in place (commit message or PR body)
#   strip-ai-trailers.sh -           Reads from stdin and writes to stdout
#
# Only removes whole attribution lines (AI Co-Authored-By, "Generated with Claude Code",
# Claude-Session, session links) and the leftover trailing blank lines.
set -euo pipefail
export LC_ALL=C

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
PATTERNS="$SCRIPT_DIR/patterns-strip.txt"
[ -r "$PATTERNS" ] || { echo "Cannot find $PATTERNS" >&2; exit 2; }
[ $# -eq 1 ] || { sed -n '2,9p' "$0" | sed 's/^# \{0,1\}//'; exit 2; }

clean() {
  { grep -v -i -E -f "$PATTERNS" || true; } |
  awk '
    /^[[:space:]]*$/ { blank++; next }
    { while (blank > 0) { print ""; blank-- } print }
  '
}

if [ "$1" = "-" ]; then
  clean
else
  tmp="$(mktemp)"
  trap 'rm -f "$tmp"' EXIT
  clean < "$1" > "$tmp"
  cat "$tmp" > "$1"
fi
