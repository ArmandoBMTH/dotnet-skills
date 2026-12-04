#!/usr/bin/env bash
# extract-xsd-limits.sh - Turns the restrictions of an official XSD (lengths, digits,
# decimals, code lists) into a table of suggested SQL types for HasMaxLength/HasPrecision.
#
# Usage:
#   extract-xsd-limits.sh <schema.xsd> [--types-only]
#
# Useful when the domain follows an official XML specification
# (payments, foreign trade, healthcare, regulatory reports). Download the XSD from the official source
# and analyze it locally; the script does not download or run anything.
set -euo pipefail
script_dir="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
[ $# -ge 1 ] || { sed -n '2,10p' "$0" | sed 's/^# \{0,1\}//'; exit 2; }
command -v python3 >/dev/null || { echo "python3 is required." >&2; exit 2; }
python3 -I "$script_dir/extract_xsd_limits.py" "$@"
