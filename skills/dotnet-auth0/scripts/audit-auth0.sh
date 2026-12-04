#!/usr/bin/env bash
# Audits API authentication and authorization code (C#, appsettings*.json, .env files, Auth0 Actions and Next.js
# files) for the risks described by the skill.
#
# Usage:
#   audit-auth0.sh <path>... [--strict]
#
#   --strict   Exit with code 1 when there are errors or warnings (otherwise the exit code is 0, as in the other audits).
#
# Rules: AUTH001 disabled token validation, AUTH002 tokens read without validation, AUTH003 authorization from scope,
# AUTH004 plain "roles" claim, AUTH005 access tokens in URLs, AUTH006 clock skew over 1 minute, AUTH007 hard-coded
# secrets or tokens, AUTH008 Management API calls while handling requests, AUTH009 http authority, AUTH010 role checks
# in code, AUTH011 access token exposed to the browser by the Next.js app, AUTH012 inbound claim mapping on.
# Suppress one finding with a comment "audit-auth0: ignore AUTHnnn" on the same line or the line above.
set -euo pipefail

if [[ $# -lt 1 || "$1" == "-h" || "$1" == "--help" ]]; then
  sed -n '2,14p' "$0" | sed 's/^# \{0,1\}//'
  exit 2
fi

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
exec python3 -I "$SCRIPT_DIR/audit_auth0.py" "$@"
