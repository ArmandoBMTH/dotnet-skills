"""Classifies the licenses of the packages listed by `dotnet list package --format json`.

For each resolved version it queries the public nuget.org API (registration + catalog):
1. If it declares an SPDX expression, evaluates it against the list of allowed licenses.
2. If it declares the license in a file or URL, downloads that text and classifies it.
3. Known commercial libraries are marked FORBIDDEN starting at the version that changed, and
   known problematic exact versions are always FORBIDDEN.
"""
import io
import json
import re
import subprocess
import sys
import zipfile
from concurrent.futures import ThreadPoolExecutor

ALLOWED = {
    "MIT", "APACHE-2.0", "BSD-2-CLAUSE", "BSD-3-CLAUSE", "ISC", "ZLIB", "POSTGRESQL",
    "MS-PL", "BSL-1.0", "UNLICENSE", "0BSD",
}
FORBIDDEN_PREFIXES = ("GPL", "AGPL", "SSPL", "RPL", "POLYFORM", "LGPL", "MPL", "EPL")

# Package → first version with a commercial or restrictive license (verified on NuGet, Dec. 2026).
KNOWN_RESTRICTED = {
    "mediatr": "13.0.0",
    "automapper": "15.0.0",
    "masstransit": "9.0.0",
    "fluentassertions": "8.0.0",
    "sixlabors.imagesharp": "3.0.0",
    "questpdf": "2023.4.0",
    "pdfsharp": "6.5.0",
    "pdfsharp-migradoc": "6.5.0",
    "epplus": "5.0.0",
    "itext": "0",
    "itext7": "0",
    "duende.identityserver": "0",
    "hangfire.core": "0",
    "nservicebus": "0",
    # Free of charge but under Microsoft's proprietary library license, not a permissive one.
    "microsoft.testing.extensions.codecoverage": "0",
}

# Exact versions that are forbidden even though the package license is permissive.
KNOWN_FORBIDDEN_VERSIONS = {
    # Shipped SponsorLink, which read developers' e-mail addresses at build time.
    ("moq", "4.20.0"),
}

# Native Microsoft components under a FREE proprietary license, royalty-free and with
# redistribution rights ("Distributable Code"); they are mandatory dependencies of the official
# SQL Server provider (Microsoft.Data.SqlClient). Text reviewed in Dec. 2026.
KNOWN_FREE_REDISTRIBUTABLE = {
    "microsoft.data.sqlclient.sni.runtime",
    "microsoft.data.sqlclient.sni",
    "microsoft.identity.client.nativeinterop",
}

FORBIDDEN_TEXT = (
    "affero", "general public license", "polyform", "noncommercial", "non-commercial",
    "community license", "reciprocal public license", "split license", "lucky penny",
    "duende", "commercial license", "server side public license",
)
ALLOWED_TEXT = (
    "mit license", "permission is hereby granted, free of charge", "apache license",
    "redistribution and use in source and binary forms", "bsd license",
)

REGISTRATION = "https://api.nuget.org/v3/registration5-gz-semver2/{id}/{version}.json"
PACKAGE = "https://api.nuget.org/v3-flatcontainer/{id}/{version}/{id}.{version}.nupkg"


def curl(url: str, max_bytes: int = 60_000_000) -> bytes | None:
    result = subprocess.run(
        ["curl", "-s", "-f", "-L", "--compressed", "--max-filesize", str(max_bytes), "-A", "license-check", url],
        capture_output=True, timeout=120,
    )
    return result.stdout if result.returncode == 0 and result.stdout else None


def fetch_json(url: str):
    raw = curl(url, 5_000_000)
    return json.loads(raw) if raw else None


def version_tuple(version: str) -> tuple:
    return tuple(int(p) if p.isdigit() else 0 for p in re.split(r"[.\-+]", version)[:4])


def classify_text(text: str) -> str:
    lower = text.lower()
    if any(marker in lower for marker in FORBIDDEN_TEXT):
        return "FORBIDDEN"
    if any(marker in lower for marker in ALLOWED_TEXT):
        return "ALLOWED"
    return "REVIEW"


def license_file_text(package_id: str, version: str) -> str | None:
    raw = curl(PACKAGE.format(id=package_id.lower(), version=version.lower()))
    if raw is None:
        return None
    with zipfile.ZipFile(io.BytesIO(raw)) as archive:
        names = [n for n in archive.namelist() if re.search(r"(^|/)licen[cs]e[^/]*$", n, re.IGNORECASE)]
        return archive.read(names[0]).decode("utf-8", errors="replace")[:4000] if names else None


def evaluate(package_id: str, version: str) -> tuple[str, str]:
    """Returns (readable license, verdict)."""
    threshold = KNOWN_RESTRICTED.get(package_id.lower())
    if threshold is not None and version_tuple(version) >= version_tuple(threshold):
        return ("known commercial/restricted", "FORBIDDEN")
    if (package_id.lower(), version.lower()) in KNOWN_FORBIDDEN_VERSIONS:
        return ("known problematic version", "FORBIDDEN")
    if package_id.lower() in KNOWN_FREE_REDISTRIBUTABLE:
        return ("Microsoft Software License (free, redistributable)", "ALLOWED")

    leaf = fetch_json(REGISTRATION.format(id=package_id.lower(), version=version.lower()))
    if leaf is None:
        return ("not found on nuget.org", "REVIEW")
    entry = leaf.get("catalogEntry")
    if isinstance(entry, str):
        entry = fetch_json(entry) or {}
    entry = entry or {}

    expression = entry.get("licenseExpression")
    if expression:
        return (expression, spdx_verdict(expression))

    url = entry.get("licenseUrl") or ""
    match = re.match(r"https?://licenses\.nuget\.org/(.+)$", url)
    if match:
        return (match.group(1), spdx_verdict(match.group(1)))

    if "aka.ms/deprecatelicenseurl" in url.lower():
        text = license_file_text(package_id, version)
        return ("file in the package", classify_text(text) if text else "REVIEW")

    if url:
        raw = curl(url, 1_000_000)
        text = raw.decode("utf-8", errors="replace")[:20000] if raw else ""
        return (url, classify_text(text) if text else "REVIEW")

    return ("no declared license", "REVIEW")


def spdx_verdict(expression: str) -> str:
    upper = expression.upper().replace("(", " ").replace(")", " ")
    alternatives = [alt.strip() for alt in re.split(r"\s+OR\s+", upper)]

    def allowed(alternative: str) -> bool:
        parts = [p.strip().removesuffix("+") for p in re.split(r"\s+AND\s+", alternative)]
        return all(p in ALLOWED for p in parts)

    if any(allowed(alt) for alt in alternatives):
        return "ALLOWED"
    if any(alt.startswith(FORBIDDEN_PREFIXES) for alt in alternatives):
        return "FORBIDDEN"
    return "REVIEW"


def main() -> int:
    with open(sys.argv[1], encoding="utf-8") as handle:
        report = json.load(handle)

    packages = set()
    for project in report.get("projects", []):
        for framework in project.get("frameworks", []):
            for key in ("topLevelPackages", "transitivePackages"):
                for package in framework.get(key, []):
                    packages.add((package["id"], package["resolvedVersion"]))

    if not packages:
        print("The project has no NuGet packages.")
        return 0

    ordered = sorted(packages, key=lambda p: p[0].lower())
    with ThreadPoolExecutor(max_workers=8) as pool:
        results = list(pool.map(lambda p: evaluate(*p), ordered))

    rows = [(pid, ver, lic, result) for (pid, ver), (lic, result) in zip(ordered, results)]
    width = max(len(r[0]) for r in rows)
    order = {"FORBIDDEN": 0, "REVIEW": 1, "ALLOWED": 2}
    for pid, ver, lic, result in sorted(rows, key=lambda r: (order[r[3]], r[0].lower())):
        print(f"{result:10} {pid:<{width}} {ver:<14} {lic}")

    forbidden = sum(1 for r in rows if r[3] == "FORBIDDEN")
    review = sum(1 for r in rows if r[3] == "REVIEW")
    print(f"\n{len(rows)} packages: {len(rows) - forbidden - review} allowed, "
          f"{forbidden} forbidden, {review} to review.")
    return 1 if forbidden or review else 0


if __name__ == "__main__":
    sys.exit(main())
