#!/usr/bin/env bash
# scaffold.sh - Reproducible Database First: always runs `dotnet ef dbcontext scaffold` with
# the same parameters, stored in an ef-scaffold.json file versioned next to the project.
#
# Usage:
#   scaffold.sh --init [path/ef-scaffold.json]            Creates a sample ef-scaffold.json (SQL Server)
#   scaffold.sh --init-postgresql [path/ef-scaffold.json] Creates a sample ef-scaffold.json (PostgreSQL)
#   scaffold.sh [path/ef-scaffold.json] [--dry-run]        Regenerates the model from the database
#
# Always adds --no-onconfiguring (no connection string in code) and --force
# (overwrites only generated files; customizations live in separate partial files).
set -euo pipefail

script_dir="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
config="ef-scaffold.json"
dry_run=""
init=""
for arg in "$@"; do
  case "$arg" in
    --init) init="ef-scaffold.json" ;;
    --init-postgresql) init="ef-scaffold.postgresql.json" ;;
    --dry-run) dry_run="1" ;;
    -h|--help) sed -n '2,11p' "$0" | sed 's/^# \{0,1\}//'; exit 0 ;;
    *) config="$arg" ;;
  esac
done

if [ -n "$init" ]; then
  if [ -e "$config" ]; then echo "$config already exists; it is not overwritten." >&2; exit 1; fi
  cp "$script_dir/../assets/database-first/$init" "$config"
  echo "Created $config. Edit it and run: bash $0 $config --dry-run"
  exit 0
fi

[ -f "$config" ] || { echo "$config does not exist (use --init to create it)." >&2; exit 2; }
command -v dotnet >/dev/null || { echo "'dotnet' was not found." >&2; exit 2; }

config_dir="$(cd "$(dirname "$config")" && pwd)"

# Builds the arguments from the JSON (paths relative to the configuration file).
args=()
while IFS= read -r -d '' item; do args+=("$item"); done < <(python3 -I - "$config" <<'EOF'
import json, sys
cfg = json.load(open(sys.argv[1], encoding="utf-8"))
def need(key):
    if not cfg.get(key):
        sys.exit(f"Missing '{key}' in {sys.argv[1]}")
    return cfg[key]
out = ["ef", "dbcontext", "scaffold", need("connection"), need("provider"),
       "--project", need("project"), "--no-onconfiguring", "--force"]
for key, flag in [("startupProject", "--startup-project"), ("context", "--context"),
                  ("contextDir", "--context-dir"), ("outputDir", "--output-dir"),
                  ("namespace", "--namespace"), ("contextNamespace", "--context-namespace"),
                  ("framework", "--framework")]:
    if cfg.get(key):
        out += [flag, cfg[key]]
for key, flag in [("dataAnnotations", "--data-annotations"), ("noPluralize", "--no-pluralize"),
                  ("useDatabaseNames", "--use-database-names")]:
    if cfg.get(key):
        out.append(flag)
for schema in cfg.get("schemas", []):
    out += ["--schema", schema]
for table in cfg.get("tables", []):
    out += ["--table", table]
sys.stdout.write("\0".join(out) + "\0")
EOF
)

[ ${#args[@]} -gt 0 ] || { echo "Incomplete configuration in $config." >&2; exit 2; }
echo "dotnet ${args[*]}"
[ -n "$dry_run" ] && exit 0

cd "$config_dir"
dotnet "${args[@]}"
echo "Scaffold finished. Review the diff: changes must come only from the database schema."
