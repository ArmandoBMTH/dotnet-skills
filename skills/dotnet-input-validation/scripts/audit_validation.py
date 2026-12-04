#!/usr/bin/env python3
"""Heuristic audit of input validation in C# projects (IV001-IV012).

It does not use the Roslyn semantic model: it detects common text patterns in .cs files and
package references in project files. Review each finding before changing code. The rules are
explained in SKILL.md and in the references of the dotnet-input-validation skill.
"""
from __future__ import annotations

import re
import sys
from pathlib import Path

SKIP_DIRS = {"bin", "obj", ".git", "node_modules", ".vs", "BenchmarkDotNet.Artifacts"}
PROJECT_FILES = {".csproj", ".props", ".targets"}

RULES = {
    "IV001": ("high", "FluentValidation.AspNetCore automatic validation (no longer recommended or supported)"),
    "IV002": ("high", "JsonSchema.Net 9.x or later (not a permissive license)"),
    "IV003": ("medium", "ValidateAndThrow: invalid input as an exception instead of Result"),
    "IV004": ("medium", "regex anchored with ^...$: $ also matches before a final line feed (use \\A...\\z)"),
    "IV005": ("low", "DisableValidation(): endpoint without built-in validation, review"),
    "IV006": ("low", "[ValidatableType]/[SkipValidation] are experimental in .NET 10 (ASP0029): justified only for Blazor nested validation, review"),
    "IV007": ("medium", "validator with database access: state rules belong in the handler"),
    "IV008": ("medium", "cache key built by interpolation or concatenation: use CacheKeyBuilder with validated segments"),
    "IV009": ("medium", "output cache varies by every query key: cache flooding"),
    "IV010": ("low", "route constraint used as validation: invalid input returns 404, not 400"),
    "IV011": ("low", "JsonSerializer.Deserialize without options: unknown members and missing members accepted"),
    "IV012": ("low", "EmailAddressAttribute or MailAddress used as email validation: accepts display names and spaces"),
}

CS_PATTERNS: list[tuple[str, re.Pattern[str]]] = [
    ("IV001", re.compile(r"\bAddFluentValidation(AutoValidation|ClientsideAdapters)?\s*\(")),
    ("IV003", re.compile(r"\.ValidateAndThrow(Async)?\s*\(")),
    ("IV004", re.compile(r"(GeneratedRegex|Regex\.(IsMatch|Match|Matches)|new\s+Regex|\.Matches)\s*\([^\n]*@?\"\^[^\"\n]*[^\\\n]\$\"")),
    ("IV005", re.compile(r"\.DisableValidation\s*\(\s*\)")),
    ("IV006", re.compile(r"\[\s*(ValidatableType|SkipValidation)\s*(\]|\()")),
    ("IV008", re.compile(r"(?i:\w*cache\w*)\s*\.\s*(GetOrCreateAsync|SetAsync|GetAsync|GetStringAsync|SetStringAsync|RemoveAsync|TryGetValue|Set|Remove)\s*(<[^>()]*>)?\s*\(\s*(key\s*:\s*)?(\$@?\"|@\$\"|\"[^\"\n]*\"\s*\+|[\w.]+\s*\+|string\.(Format|Concat)\s*\()")),
    ("IV009", re.compile(r"SetVaryByQuery\s*\(\s*\"\*\"|VaryByQueryKeys\s*=\s*(new[^;]*)?\"\*\"")),
    ("IV010", re.compile(r"\"[^\"\n]*\{\w+:(?:\w+:)*(min|max|range|length|minlength|maxlength|regex)\(")),
    ("IV011", re.compile(r"\bJsonSerializer\.Deserialize(Async)?\s*<[^>()]+>\s*\(\s*[^,()]+(\([^()]*\))?\s*(,\s*cancellationToken\s*:\s*[^,()]+)?\)")),
    ("IV012", re.compile(r"\[\s*EmailAddress\s*(\]|\()|\bnew\s+EmailAddressAttribute\s*\(|\bMailAddress\.TryCreate\s*\(|\bnew\s+MailAddress\s*\(")),
]

# Rules that inspect the contents of string literals (patterns, keys, route templates); every other rule runs on a
# copy of the code whose string contents are blanked, so text inside strings never triggers it.
STRING_RULES = {"IV004", "IV008", "IV009", "IV010"}

PACKAGE_ELEMENT = re.compile(r"<Package(?:Reference|Version)\b[^>]*>", re.IGNORECASE)
JSON_SCHEMA_NET = re.compile(r"\bInclude\s*=\s*\"JsonSchema\.Net\"", re.IGNORECASE)
VERSION_MAJOR = re.compile(r"\bVersion\s*=\s*\"\[?\s*(\d+)", re.IGNORECASE)
FV_ASPNETCORE = re.compile(r"Include=\"FluentValidation\.AspNetCore\"", re.IGNORECASE)
DB_ACCESS = re.compile(r"\bDbContext\b|\bDbSet<|\.AnyAsync\s*\(|\.FirstOrDefaultAsync\s*\(|\.CountAsync\s*\(")


def strip_comments(text: str) -> str:
    """Replaces comments with spaces, keeping line breaks, positions and string contents."""
    out, i, n = [], 0, len(text)
    in_str: str | None = None
    verbatim = False
    while i < n:
        c = text[i]
        if in_str:
            out.append(c)
            if c == "\\" and in_str == '"' and not verbatim and i + 1 < n:
                out.append(text[i + 1]); i += 2; continue
            if c == in_str:
                if verbatim and i + 1 < n and text[i + 1] == '"':
                    out.append('"'); i += 2; continue
                in_str = None
            i += 1; continue
        if c in "\"'":
            verbatim = c == '"' and (text[i - 1:i] == "@" or text[max(0, i - 2):i] in ("@$", "$@"))
            in_str = c; out.append(c); i += 1; continue
        if text.startswith("//", i):
            j = text.find("\n", i)
            j = n if j < 0 else j
            out.append(" " * (j - i)); i = j; continue
        if text.startswith("/*", i):
            j = text.find("*/", i + 2)
            j = n if j < 0 else j + 2
            out.append("".join(ch if ch == "\n" else " " for ch in text[i:j])); i = j; continue
        out.append(c); i += 1
    return "".join(out)


def mask_strings(text: str) -> str:
    """Replaces the contents of string and character literals with spaces, keeping quotes and line breaks."""
    out, i, n = [], 0, len(text)
    while i < n:
        c = text[i]
        if c == '"':
            quotes = len(text[i:]) - len(text[i:].lstrip('"'))
            if quotes >= 3:
                end = text.find('"' * quotes, i + quotes)
                end = n if end < 0 else end
                out.append('"' * quotes)
                out.append("".join(ch if ch == "\n" else " " for ch in text[i + quotes:end]))
                out.append('"' * quotes if end < n else "")
                i = end + quotes; continue
            verbatim = text[i - 1:i] == "@" or text[max(0, i - 2):i] in ("@$", "$@")
            j = i + 1
            while j < n:
                if text[j] == "\\" and not verbatim:
                    j += 2; continue
                if text[j] == '"':
                    if verbatim and j + 1 < n and text[j + 1] == '"':
                        j += 2; continue
                    break
                if text[j] == "\n" and not verbatim:
                    break
                j += 1
            out.append('"' + "".join(ch if ch == "\n" else " " for ch in text[i + 1:j]) + ('"' if j < n else ""))
            i = j + 1; continue
        if c == "'":
            j = i + 1
            while j < n and j < i + 12:
                if text[j] == "\\":
                    j += 2; continue
                if text[j] == "'":
                    break
                j += 1
            if j < n and text[j] == "'":
                out.append("'" + " " * (j - i - 1) + "'")
                i = j + 1; continue
        out.append(c); i += 1
    return "".join(out)


def line_of(text: str, idx: int) -> int:
    return text.count("\n", 0, idx) + 1


def collect_files(args: list[str]) -> list[Path]:
    roots = [Path(a) for a in args] or [Path(".")]
    files: list[Path] = []
    for root in roots:
        if root.is_file():
            files.append(root)
        elif root.is_dir():
            for p in root.rglob("*"):
                if p.is_file() and (p.suffix == ".cs" or p.suffix in PROJECT_FILES) and not any(part in SKIP_DIRS for part in p.parts):
                    files.append(p)
    return sorted(set(files))


def audit_project_file(path: Path, text: str) -> list[tuple[Path, int, str, str]]:
    findings = []
    for element in PACKAGE_ELEMENT.finditer(text):
        version = VERSION_MAJOR.search(element.group(0))
        if JSON_SCHEMA_NET.search(element.group(0)) and version and int(version.group(1)) >= 9:
            findings.append((path, line_of(text, element.start()), "IV002", f"JsonSchema.Net {version.group(1)}.x"))
    for m in FV_ASPNETCORE.finditer(text):
        findings.append((path, line_of(text, m.start()), "IV001", "FluentValidation.AspNetCore package"))
    return findings


def audit_cs_file(path: Path, text: str) -> list[tuple[Path, int, str, str]]:
    findings = []
    masked = mask_strings(text)
    for rule, pattern in CS_PATTERNS:
        source = text if rule in STRING_RULES else masked
        for m in pattern.finditer(source):
            detail = text[m.start():m.end()].strip().splitlines()[0][:80]
            findings.append((path, line_of(text, m.start()), rule, detail))
    # IV007: a FluentValidation validator in a file that also reaches the database.
    if re.search(r"\bAbstractValidator\s*<", masked) and re.search(r"\b(MustAsync|CustomAsync|WhenAsync)\s*\(", masked):
        db = DB_ACCESS.search(masked)
        if db:
            findings.append((path, line_of(text, db.start()), "IV007", db.group(0).strip()))
    return findings


def main(argv: list[str]) -> int:
    strict = "--strict" in argv
    paths = [a for a in argv if not a.startswith("--")]
    missing = [p for p in paths if not Path(p).exists()]
    if missing:
        print("Path not found: " + ", ".join(missing), file=sys.stderr)
        return 2
    files = collect_files(paths)
    findings: list[tuple[Path, int, str, str]] = []
    for path in files:
        raw = path.read_text(encoding="utf-8", errors="ignore")
        if path.suffix in PROJECT_FILES:
            findings.extend(audit_project_file(path, raw))
        else:
            findings.extend(audit_cs_file(path, strip_comments(raw)))

    findings.sort(key=lambda f: (str(f[0]), f[1], f[2]))
    for path, line, rule, detail in findings:
        severity, message = RULES[rule]
        print(f"{path}:{line}: {rule} [{severity}] {message} — {detail}")
    print(f"\n{len(files)} files analyzed, {len(findings)} findings.")
    if findings:
        counts: dict[str, int] = {}
        for f in findings:
            counts[f[2]] = counts.get(f[2], 0) + 1
        print("By rule: " + ", ".join(f"{k}={v}" for k, v in sorted(counts.items())))
        print("These are heuristics: review each case before changing code.")
    return 1 if strict and findings else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
