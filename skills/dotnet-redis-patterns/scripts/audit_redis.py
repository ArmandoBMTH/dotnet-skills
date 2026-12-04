#!/usr/bin/env python3
"""Heuristic audit of Redis usage in C# projects (RD001-RD010).

It does not use the Roslyn semantic model: it detects common text patterns in .cs and configuration
files. Review each finding before changing code. The rules are explained in SKILL.md and in the
references of the dotnet-redis-patterns skill.
"""
from __future__ import annotations

import re
import sys
from pathlib import Path

SKIP_DIRS = {"bin", "obj", ".git", "node_modules", ".vs", "BenchmarkDotNet.Artifacts"}
CONFIG_SUFFIXES = {".json", ".config"}

RULES = {
    "RD001": ("high", "ConnectionMultiplexer created outside a singleton registration: share one connection"),
    "RD002": ("medium", "keyspace iteration (KEYS/SCAN over all keys) in application code: it blocks or loads the server"),
    "RD003": ("high", "lock or claim key deleted without checking the owner: use LockReleaseAsync or a compare-and-delete script"),
    "RD004": ("high", "SET NX without an expiry: a crashed owner keeps the key forever"),
    "RD005": ("medium", "synchronous Redis call: use the Async method"),
    "RD006": ("high", "blocking wait on a Redis task (.Result/.Wait()/GetAwaiter().GetResult())"),
    "RD007": ("medium", "abortConnect=true: the application fails to start while the server is unavailable"),
    "RD008": ("high", "allowAdmin enabled: admin commands do not belong in application code"),
    "RD009": ("high", "FLUSHALL/FLUSHDB from application code: it deletes every key, locks included"),
    "RD010": ("medium", "RedisCacheOptions.ConnectionMultiplexerFactory with HybridCache: consumers may get different HybridCache instances"),
}

SYNC_COMMANDS = r"(StringGet|StringSet|StringIncrement|KeyDelete|KeyExists|KeyExpire|HashGet|HashSet|HashGetAll|ScriptEvaluate|LockTake|LockRelease|LockExtend|ListLeftPush|ListRightPop|SetAdd|SortedSetAdd)"

# Rules that inspect string contents (connection strings, command names); the others run on code whose string
# contents are blanked, so text inside strings never triggers them.
STRING_RULES = {"RD003", "RD007", "RD008", "RD009"}

CS_PATTERNS: list[tuple[str, re.Pattern[str]]] = [
    ("RD002", re.compile(r"\.Keys(Async)?\s*\(")),
    ("RD003", re.compile(r"\bKeyDelete(Async)?\s*\([^;\n]*\b(?i:lock|claim)")),
    ("RD004", re.compile(r"\bStringSet(Async)?\s*\((?![^;]*(?i:timespan|expir|ttl|lease|timeout|duration|lifetime))[^;]*When\.NotExists")),
    ("RD005", re.compile(r"\.\s*" + SYNC_COMMANDS + r"\s*\(")),
    ("RD006", re.compile(r"\b\w+Async\s*\([^;]*\)\s*\.\s*(Result\b|Wait\s*\(|GetAwaiter\s*\(\s*\)\s*\.\s*GetResult)")),
    ("RD007", re.compile(r"abortConnect\s*=\s*true|AbortOnConnectFail\s*=\s*true", re.IGNORECASE)),
    ("RD008", re.compile(r"allowAdmin\s*=\s*true|AllowAdmin\s*=\s*true", re.IGNORECASE)),
    ("RD009", re.compile(r"\bFlushAllDatabases(Async)?\s*\(|\bFlushDatabase(Async)?\s*\(|\"FLUSHALL\"|\"FLUSHDB\"", re.IGNORECASE)),
    ("RD010", re.compile(r"\bConnectionMultiplexerFactory\s*=")),
]

CONNECT = re.compile(r"\bConnectionMultiplexer\.Connect(Async)?\s*\(")
SINGLETON_CONTEXT = re.compile(r"AddSingleton|static\s+readonly|Lazy\s*<|IAsyncLifetime|InitializeAsync|Fixture")
# Raw KEYS commands (string contents are inspected).
RAW_KEYS = re.compile(r"\bExecute(Async)?\s*\(\s*\"KEYS\"", re.IGNORECASE)

# Raw SET commands with NX but without PX/EX (string contents are inspected).
RAW_SET_NX = re.compile(r"\bExecute(Async)?\s*\(\s*\"SET\"(?![^;]*\"(?i:px|ex)\")[^;]*\"(?i:nx)\"")

CONFIG_PATTERNS = [
    ("RD007", re.compile(r"abortConnect\s*=\s*true|\"AbortOnConnectFail\"\s*:\s*true", re.IGNORECASE)),
    ("RD008", re.compile(r"allowAdmin\s*=\s*true|\"AllowAdmin\"\s*:\s*true", re.IGNORECASE)),
]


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
                if p.is_file() and (p.suffix == ".cs" or p.suffix in CONFIG_SUFFIXES) and not any(part in SKIP_DIRS for part in p.parts):
                    files.append(p)
    return sorted(set(files))


SUPPRESSION = re.compile(r"audit-redis:\s*ignore\s+(RD\d{3})")


def suppressed(raw_lines: list[str], line: int, rule: str) -> bool:
    """A finding is suppressed by "audit-redis: ignore RDnnn" on its line or on the line above."""
    for index in (line - 1, line - 2):
        if 0 <= index < len(raw_lines):
            for m in SUPPRESSION.finditer(raw_lines[index]):
                if m.group(1) == rule:
                    return True
    return False


def audit_cs_file(path: Path, text: str) -> list[tuple[Path, int, str, str]]:
    findings = []
    masked = mask_strings(text)
    for rule, pattern in CS_PATTERNS:
        source = text if rule in STRING_RULES else masked
        for m in pattern.finditer(source):
            detail = text[m.start():m.end()].strip().splitlines()[0][:80]
            findings.append((path, line_of(text, m.start()), rule, detail))
    for m in RAW_KEYS.finditer(text):
        findings.append((path, line_of(text, m.start()), "RD002", text[m.start():m.end()].strip()[:80]))
    for m in RAW_SET_NX.finditer(text):
        findings.append((path, line_of(text, m.start()), "RD004", text[m.start():m.end()].strip()[:80]))
    # RD001: a connection created where it is not a singleton (registration, static field, lazy, test fixture).
    lines = masked.splitlines()
    for m in CONNECT.finditer(masked):
        line = line_of(masked, m.start())
        context = "\n".join(lines[max(0, line - 12):line])
        if not SINGLETON_CONTEXT.search(context):
            findings.append((path, line, "RD001", "ConnectionMultiplexer.Connect"))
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
        if path.suffix in CONFIG_SUFFIXES:
            for rule, pattern in CONFIG_PATTERNS:
                for m in pattern.finditer(raw):
                    findings.append((path, line_of(raw, m.start()), rule, m.group(0)))
            continue
        raw_lines = raw.splitlines()
        findings.extend(f for f in audit_cs_file(path, strip_comments(raw)) if not suppressed(raw_lines, f[1], f[2]))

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
