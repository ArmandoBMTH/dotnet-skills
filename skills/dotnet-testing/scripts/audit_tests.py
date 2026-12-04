#!/usr/bin/env python3
"""Heuristic audit of .NET test code for low-value and fragile tests (TS001-TS014).

It does not use the Roslyn semantic model: it detects common text patterns in .cs files and package
references in project files. Review each finding before changing code. The rules are explained in
references/test-quality.md of the dotnet-testing skill. Suppress a finding that is intended with a
comment "audit-tests: ignore TSnnn" on its line or on the line above.
"""
from __future__ import annotations

import re
import sys
from pathlib import Path

SKIP_DIRS = {"bin", "obj", ".git", "node_modules", ".vs", "BenchmarkDotNet.Artifacts", "TestResults"}
PROJECT_FILES = {".csproj", ".props", ".targets"}

RULES = {
    "TS001": ("high", "test without an assertion: it passes whatever the code does"),
    "TS002": ("medium", "only interaction assertions (Received/Verify): assert the outcome instead of the calls"),
    "TS003": ("medium", "Thread.Sleep in test code: slow and flaky; use Eventually or a FakeTimeProvider"),
    "TS004": ("medium", "Task.Delay in test code: slow and flaky; use Eventually or advance a FakeTimeProvider"),
    "TS005": ("medium", "real clock in test code (DateTime/DateTimeOffset Now, UtcNow, Today): use fixed instants or FakeTimeProvider"),
    "TS006": ("high", "EF Core InMemory provider: no SQL, constraints or transactions; use the real engine with Testcontainers"),
    "TS007": ("high", "mocked DbContext, DbSet or IQueryable: queries are not exercised; use the real database"),
    "TS008": ("high", "async void test method: exceptions are lost; return Task"),
    "TS009": ("medium", "blocking on a task (.Result, .Wait(), GetAwaiter().GetResult()): await it"),
    "TS010": ("medium", "reflection into non-public members: test through the public surface"),
    "TS011": ("low", "skipped test without an issue or link: fix it, link an issue, or delete it"),
    "TS012": ("medium", "assertion that cannot fail or proves almost nothing (Assert.True(true), only Assert.NotNull)"),
    "TS013": ("high", "package not allowed by the license policy (FluentAssertions 8+, Moq 4.20.0, Microsoft.Testing.Extensions.CodeCoverage)"),
    "TS014": ("low", "many test doubles in one test class: too many responsibilities, or an integration test in disguise"),
}

TEST_ATTRIBUTE = re.compile(r"\[\s*(?:Xunit\.)?(Fact|Theory|Test|TestCase|TestMethod|DataTestMethod|Property)\b[^\]]*\]")
ASSERTION = re.compile(
    r"\bAssert\w*\s*\.|\b(Assert|Expect|Verify|Should|Check)\w*\s*\(|\.Should\w*\s*\(|\bAwait\.Expect|\bExpect\s*\(|"
    r"\.Received\s*\(|\.DidNotReceive\s*\(|\.ReceivedWithAnyArgs\s*\(|\.Verify\w*\s*\(|\bEventually\s*\.|\bthrow\b")
INTERACTION = re.compile(r"\.Received(WithAnyArgs)?\s*\(|\.DidNotReceive(WithAnyArgs)?\s*\(|\.Verify(All|NoOtherCalls)?\s*\(|\bReceived\.InOrder\s*\(")
OUTCOME = re.compile(r"\bAssert\w*\s*\.|\b(Assert|Expect|Should|Check)\w*\s*\(|\.Should\w*\s*\(|\bExpect\s*\(|\bEventually\s*\.|\bVerifier\.|\bawait\s+Verify\s*\(")
TRIVIAL = re.compile(r"\bAssert\s*\.\s*(True\s*\(\s*true\s*\)|False\s*\(\s*false\s*\))")
NOT_NULL_ONLY = re.compile(r"\bAssert\s*\.\s*NotNull\s*\(")
ASYNC_VOID = re.compile(r"\basync\s+void\s+\w+\s*\(")
DOUBLE = re.compile(r"\bSubstitute\s*\.\s*For(PartsOf)?\s*<|\bnew\s+Mock\s*<|\bA\s*\.\s*Fake\s*<")

CS_PATTERNS: list[tuple[str, re.Pattern[str]]] = [
    ("TS003", re.compile(r"\bThread\s*\.\s*Sleep\s*\(")),
    ("TS004", re.compile(r"\bTask\s*\.\s*Delay\s*\((?![^;\n]*(TimeProvider|[Cc]lock))")),
    ("TS005", re.compile(r"\b(DateTime|DateTimeOffset)\s*\.\s*(Now|UtcNow|Today)\b")),
    ("TS006", re.compile(r"\.\s*UseInMemoryDatabase\s*\(")),
    ("TS007", re.compile(r"(Substitute\s*\.\s*For(PartsOf)?|new\s+Mock|A\s*\.\s*Fake)\s*<\s*(\w*DbContext|DbSet\s*<|IQueryable\s*<|IDbConnection)")),
    ("TS009", re.compile(r"\.\s*Result\b(?!\s*[=(])(?!\s*\.\s*Should)|\.\s*Wait\s*\(\s*\)|\.\s*GetAwaiter\s*\(\s*\)\s*\.\s*GetResult\s*\(")),
    ("TS010", re.compile(r"\bBindingFlags\s*\.\s*NonPublic\b")),
]
SKIP_ATTRIBUTE = re.compile(r"\[\s*(Fact|Theory|Test|TestMethod)\s*\([^\]]*\bSkip\s*=\s*(\"[^\"]*\"|@\"[^\"]*\")")
ISSUE_REFERENCE = re.compile(r"https?://|#\d+|\b[A-Z][A-Z0-9]+-\d+\b|\bissue\b", re.IGNORECASE)

PACKAGE = re.compile(r"<(?:PackageReference|PackageVersion)\b([^>]*)>", re.IGNORECASE)
ATTRIBUTE_INCLUDE = re.compile(r"\b(?:Include|Update)\s*=\s*\"([^\"]+)\"", re.IGNORECASE)
ATTRIBUTE_VERSION = re.compile(r"\bVersion\s*=\s*\"([^\"]*)\"", re.IGNORECASE)
SUPPRESSION = re.compile(r"audit-tests:\s*ignore\s+(TS\d{3})")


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


def suppressed(raw_lines: list[str], line: int, rule: str) -> bool:
    """A finding is suppressed by "audit-tests: ignore TSnnn" on its line or on the line above."""
    for index in (line - 1, line - 2):
        if 0 <= index < len(raw_lines):
            if any(m.group(1) == rule for m in SUPPRESSION.finditer(raw_lines[index])):
                return True
    return False


def skip_attributes(text: str, start: int) -> int:
    """Returns the index after further attributes ([InlineData(new[] { ... })], [Trait(...)]) that follow a test attribute."""
    while True:
        while start < len(text) and text[start].isspace():
            start += 1
        if start >= len(text) or text[start] != "[":
            return start
        depth = 0
        for index in range(start, len(text)):
            if text[index] == "[":
                depth += 1
            elif text[index] == "]":
                depth -= 1
                if depth == 0:
                    start = index + 1
                    break
        else:
            return start


def method_body(text: str, start: int) -> tuple[int, str]:
    """Returns the start index and text of the body of the method declared after a test attribute."""
    start = skip_attributes(text, start)
    paren = text.find("(", start)
    if paren < 0:
        return start, ""
    depth, index = 0, paren
    while index < len(text):
        if text[index] == "(":
            depth += 1
        elif text[index] == ")":
            depth -= 1
            if depth == 0:
                break
        index += 1
    rest = index + 1
    brace = text.find("{", rest)
    arrow = text.find("=>", rest)
    semicolon = text.find(";", rest)
    if arrow >= 0 and (brace < 0 or arrow < brace) and (semicolon < 0 or arrow < semicolon):
        end = text.find(";", arrow)
        end = len(text) if end < 0 else end
        return arrow, text[arrow:end]
    if brace < 0:
        return rest, ""
    depth = 0
    for index in range(brace, len(text)):
        if text[index] == "{":
            depth += 1
        elif text[index] == "}":
            depth -= 1
            if depth == 0:
                return brace, text[brace:index + 1]
    return brace, text[brace:]


TEST_FOLDER = re.compile(r"(^|[._-])tests?($|[._-])", re.IGNORECASE)


def is_test_file(path: Path, text: str) -> bool:
    """A file with test attributes, or under a folder such as tests/ or MyApp.Tests.Unit/."""
    return bool(TEST_ATTRIBUTE.search(text)) or any(TEST_FOLDER.search(part) for part in path.parts[:-1])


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


def version_tuple(version: str) -> tuple[int, ...]:
    return tuple(int(part) for part in re.findall(r"\d+", version)[:3])


def audit_project(path: Path, raw: str) -> list[tuple[Path, int, str, str]]:
    findings = []
    for m in PACKAGE.finditer(raw):
        include = ATTRIBUTE_INCLUDE.search(m.group(1))
        if include is None:
            continue
        version_match = ATTRIBUTE_VERSION.search(m.group(1))
        name, version = include.group(1), version_match.group(1) if version_match else ""
        lowered = name.lower()
        line = line_of(raw, m.start())
        # Without a version here, Central Package Management sets it in Directory.Packages.props (also audited).
        if lowered == "fluentassertions" and version and version_tuple(version) >= (8,):
            findings.append((path, line, "TS013", f"{name} {version or '(no version)'}"))
        elif lowered == "moq" and version.startswith("4.20.0"):
            findings.append((path, line, "TS013", f"{name} {version}"))
        elif lowered == "microsoft.testing.extensions.codecoverage":
            findings.append((path, line, "TS013", name))
        elif lowered == "microsoft.entityframeworkcore.inmemory":
            findings.append((path, line, "TS006", name))
    return findings


def audit_cs_file(path: Path, raw: str) -> list[tuple[Path, int, str, str]]:
    text = strip_comments(raw)
    masked = mask_strings(text)
    if not is_test_file(path, masked):
        return []
    findings = []
    for rule, pattern in CS_PATTERNS:
        for m in pattern.finditer(masked):
            findings.append((path, line_of(text, m.start()), rule, text[m.start():m.end()].strip()[:60]))
    for m in SKIP_ATTRIBUTE.finditer(text):
        if not ISSUE_REFERENCE.search(m.group(2)):
            findings.append((path, line_of(text, m.start()), "TS011", m.group(0)[:60]))
    for m in TEST_ATTRIBUTE.finditer(masked):
        if re.search(r"\bSkip\s*=", masked[m.start():m.end()]):
            continue
        header_start = skip_attributes(masked, m.end())
        header_end = masked.find("(", header_start)
        header = masked[header_start:header_end] if header_end >= 0 else ""
        name_match = re.search(r"(\w+)\s*$", header)
        name = name_match.group(1) if name_match else "?"
        line = line_of(text, m.start())
        if ASYNC_VOID.search(masked[header_start:header_end + 1]):
            findings.append((path, line, "TS008", name))
        _, body = method_body(masked, m.end())
        if not ASSERTION.search(body):
            findings.append((path, line, "TS001", name))
            continue
        if INTERACTION.search(body) and not OUTCOME.search(body):
            findings.append((path, line, "TS002", name))
        if TRIVIAL.search(body):
            findings.append((path, line, "TS012", name))
        elif NOT_NULL_ONLY.search(body) and len(ASSERTION.findall(body)) == 1:
            findings.append((path, line, "TS012", name))
    # TS014 per class: count the doubles created in the class body.
    for m in re.finditer(r"\bclass\s+(\w+)", masked):
        open_index = masked.find("{", m.end())
        if open_index < 0:
            continue
        depth, index = 0, open_index
        for index in range(open_index, len(masked)):
            if masked[index] == "{":
                depth += 1
            elif masked[index] == "}":
                depth -= 1
                if depth == 0:
                    break
        doubles = {d.group(0) + masked[d.end():d.end() + 60].split(">")[0] for d in DOUBLE.finditer(masked[open_index:index])}
        if len(doubles) > 3:
            findings.append((path, line_of(text, m.start()), "TS014", f"{m.group(1)} ({len(doubles)} doubles)"))
    raw_lines = raw.splitlines()
    return [f for f in findings if not suppressed(raw_lines, f[1], f[2])]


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
            findings.extend(audit_project(path, raw))
        else:
            findings.extend(audit_cs_file(path, raw))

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
