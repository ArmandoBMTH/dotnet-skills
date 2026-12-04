"""Detects how a repository uses Entity Framework Core: Code First (migrations),
Database First (scaffolding) or neither yet.

Usage:
    python3 -I detect_ef_approach.py <repository-root> [--json]

Reads only .csproj, .props, .cs and .json files; it does not run or build code.
"""
import json
import os
import re
import sys
from collections import defaultdict

SKIP_DIRS = {"bin", "obj", ".git", "node_modules", ".vs", ".idea", "packages", "TestResults"}

PACKAGE_RE = re.compile(r'<PackageReference\s+Include="([^"]+)"(?:\s+Version="([^"]+)")?', re.IGNORECASE)
PACKAGE_VERSION_RE = re.compile(r'<PackageVersion\s+Include="([^"]+)"\s+Version="([^"]+)"', re.IGNORECASE)
TFM_RE = re.compile(r"<TargetFrameworks?>([^<]+)</TargetFrameworks?>", re.IGNORECASE)
CONTEXT_RE = re.compile(
    r"\bclass\s+(\w+)\s*(?:\([^)]*\))?\s*:\s*(?:[\w.]*\.)?(DbContext|IdentityDbContext|IdentityUserContext|ApiAuthorizationDbContext)\b")
MIGRATION_RE = re.compile(r'\[Migration\("([^"]+)"\)\]')
DBCONTEXT_ATTR_RE = re.compile(r"\[DbContext\(typeof\(([\w.]+)\)\)\]")
SNAPSHOT_RE = re.compile(r"\bclass\s+(\w+)\s*:\s*ModelSnapshot\b")

EF_PROVIDERS = {
    "Microsoft.EntityFrameworkCore.SqlServer": "SQL Server",
    "Microsoft.EntityFrameworkCore.Sqlite": "SQLite",
    "Npgsql.EntityFrameworkCore.PostgreSQL": "PostgreSQL",
    "Pomelo.EntityFrameworkCore.MySql": "MySQL (Pomelo)",
    "Microting.EntityFrameworkCore.MySql": "MySQL (Microting)",
    "MySql.EntityFrameworkCore": "MySQL (Oracle, GPL)",
    "Oracle.EntityFrameworkCore": "Oracle",
    "Microsoft.EntityFrameworkCore.Cosmos": "Cosmos DB",
    "Microsoft.EntityFrameworkCore.InMemory": "InMemory (tests only)",
}


def walk(root):
    for current, dirs, files in os.walk(root):
        dirs[:] = [d for d in dirs if d not in SKIP_DIRS and not d.startswith(".") or d in (".config",)]
        for name in files:
            yield os.path.join(current, name)


def read(path):
    try:
        with open(path, encoding="utf-8-sig", errors="replace") as handle:
            return handle.read()
    except OSError:
        return ""


def rel(root, path):
    return os.path.relpath(path, root)


def analyze(root):
    projects, central_versions, tools = [], {}, {}
    contexts = {}
    migrations = defaultdict(list)
    snapshots = {}
    markers = defaultdict(list)
    runtime = defaultdict(list)
    scaffold_configs = []

    for path in walk(root):
        name = os.path.basename(path)
        lower = name.lower()

        if lower.endswith(".csproj"):
            text = read(path)
            packages = {pkg: ver for pkg, ver in PACKAGE_RE.findall(text)}
            ef = {p: v for p, v in packages.items()
                  if "entityframeworkcore" in p.lower() or p.lower().startswith("efcore.") or p in EF_PROVIDERS}
            tfm = TFM_RE.search(text)
            projects.append({
                "project": rel(root, path),
                "targetFrameworks": tfm.group(1).strip() if tfm else None,
                "efPackages": ef,
                "hasDesignPackage": any(p.lower() == "microsoft.entityframeworkcore.design" for p in packages),
                "providers": sorted({EF_PROVIDERS[p] for p in packages if p in EF_PROVIDERS}),
            })
        elif lower == "directory.packages.props":
            central_versions.update(dict(PACKAGE_VERSION_RE.findall(read(path))))
        elif lower == "dotnet-tools.json":
            try:
                data = json.loads(read(path))
                for tool, info in data.get("tools", {}).items():
                    tools[tool] = {"version": info.get("version"), "manifest": rel(root, path)}
            except json.JSONDecodeError:
                pass
        elif lower in ("efpt.config.json", "efpt.renaming.json"):
            markers["efcore-power-tools"].append(rel(root, path))
        elif lower == "ef-scaffold.json":
            scaffold_configs.append(rel(root, path))
        elif lower.endswith(".t4") and "codetemplates" in path.lower().replace("\\", "/"):
            markers["t4-templates"].append(rel(root, path))
        elif lower.endswith(".cs"):
            text = read(path)
            if "EntityFrameworkCore" not in text and "DbContext" not in text and "ModelSnapshot" not in text:
                continue
            for match in CONTEXT_RE.finditer(text):
                contexts[match.group(1)] = rel(root, path)
                if "partial void OnModelCreatingPartial(ModelBuilder" in text:
                    markers[f"scaffolded-context:{match.group(1)}"].append(rel(root, path))
                if "To protect potentially sensitive information in your connection string" in text:
                    markers[f"connection-string-in-code:{match.group(1)}"].append(rel(root, path))
            snapshot = SNAPSHOT_RE.search(text)
            attr = DBCONTEXT_ATTR_RE.search(text)
            if snapshot and attr:
                snapshots[attr.group(1).split(".")[-1]] = rel(root, path)
            elif attr and MIGRATION_RE.search(text):
                migrations[attr.group(1).split(".")[-1]].append(
                    (MIGRATION_RE.search(text).group(1), rel(root, path)))
            if re.search(r"\.EnsureCreated(Async)?\(", text):
                runtime["EnsureCreated"].append(rel(root, path))
            if re.search(r"\.Database\.Migrate(Async)?\(", text):
                runtime["Migrate"].append(rel(root, path))
            if re.search(r"\.Use(Async)?Seeding\(", text):
                runtime["UseSeeding"].append(rel(root, path))
            if ".HasData(" in text:
                runtime["HasData"].append(rel(root, path))

    for project in projects:
        for pkg in project["efPackages"]:
            if not project["efPackages"][pkg] and pkg in central_versions:
                project["efPackages"][pkg] = central_versions[pkg] + " (central)"

    results = []
    for context, file in sorted(contexts.items()):
        context_migrations = sorted(set(migrations.get(context, [])))
        scaffolded = bool(markers.get(f"scaffolded-context:{context}"))
        if context_migrations or context in snapshots:
            approach = "CODE_FIRST"
            reason = f"{len(context_migrations)} migration(s) and a model snapshot"
            if scaffolded:
                approach = "CODE_FIRST (from scaffolding)"
                reason += "; the context was generated by scaffolding and migrations were adopted later"
        elif scaffolded or markers.get("efcore-power-tools") or scaffold_configs:
            approach = "DATABASE_FIRST"
            reason = "context generated by scaffolding (OnModelCreatingPartial / scaffold configuration) and no migrations"
        else:
            approach = "UNDEFINED"
            reason = "there is a DbContext but no migrations or scaffolding markers"
        results.append({
            "context": context,
            "file": file,
            "approach": approach,
            "reason": reason,
            "migrations": len(context_migrations),
            "lastMigration": context_migrations[-1][0] if context_migrations else None,
            "migrationsFolder": os.path.dirname(context_migrations[-1][1]) if context_migrations else None,
            "snapshot": snapshots.get(context),
        })

    return {
        "root": os.path.abspath(root),
        "projects": [p for p in projects if p["efPackages"]],
        "dotnetEfTool": tools.get("dotnet-ef"),
        "contexts": results,
        "markers": {k: v for k, v in markers.items()},
        "scaffoldConfigs": scaffold_configs,
        "runtime": dict(runtime),
    }


def print_report(report):
    print(f"Repository: {report['root']}\n")
    if not report["projects"]:
        print("No projects with Entity Framework Core packages were found.")
        print("Verdict: NEW PROJECT → choose an approach with references/choosing-approach.md")
        return
    print("Projects with EF Core:")
    for p in report["projects"]:
        pkgs = ", ".join(f"{k} {v or '(no version)'}" for k, v in sorted(p["efPackages"].items()))
        print(f"  - {p['project']} [{p['targetFrameworks']}] provider(s): {', '.join(p['providers']) or 'none'}")
        print(f"      packages: {pkgs}")
        print(f"      Microsoft.EntityFrameworkCore.Design: {'yes' if p['hasDesignPackage'] else 'no'}")
    tool = report["dotnetEfTool"]
    print(f"\nLocal dotnet-ef tool: {tool['version'] + ' (' + tool['manifest'] + ')' if tool else 'not declared in a manifest'}")
    print("\nDbContext types found:")
    if not report["contexts"]:
        print("  (none)")
    for c in report["contexts"]:
        print(f"  - {c['context']} ({c['file']})")
        print(f"      Approach: {c['approach']} — {c['reason']}")
        if c["migrations"]:
            print(f"      Migrations: {c['migrations']}, latest: {c['lastMigration']}, folder: {c['migrationsFolder']}")
    if report["markers"]:
        print("\nMarkers found:")
        for key, files in sorted(report["markers"].items()):
            print(f"  - {key}: {', '.join(files[:3])}{' …' if len(files) > 3 else ''}")
    if report["scaffoldConfigs"]:
        print(f"\nReproducible scaffold configuration: {', '.join(report['scaffoldConfigs'])}")
    if report["runtime"]:
        print("\nRuntime usage:")
        for key, files in sorted(report["runtime"].items()):
            print(f"  - {key}: {', '.join(files[:3])}{' …' if len(files) > 3 else ''}")
    if "EnsureCreated" in report["runtime"] and any(c["migrations"] for c in report["contexts"]):
        print("\n⚠ EnsureCreated together with migrations: EnsureCreated skips the migrations history. Review it.")


def main():
    args = [a for a in sys.argv[1:] if a != "--json"]
    if len(args) != 1 or not os.path.isdir(args[0]):
        print(__doc__)
        return 2
    report = analyze(args[0])
    if "--json" in sys.argv:
        print(json.dumps(report, ensure_ascii=False, indent=2))
    else:
        print_report(report)
    return 0


if __name__ == "__main__":
    sys.exit(main())
