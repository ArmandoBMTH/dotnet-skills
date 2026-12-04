#!/usr/bin/env python3
"""Heuristic audit of Problem Details (RFC 9457) usage in ASP.NET Core projects (PD001-PD010).

It does not use the Roslyn semantic model: it detects common text patterns in .cs files and package
references in project files. Review each finding before changing code. The rules are explained in
SKILL.md and in the references of the dotnet-problem-details skill.
"""
from __future__ import annotations

import re
import sys
from pathlib import Path

SKIP_DIRS = {"bin", "obj", ".git", "node_modules", ".vs", "BenchmarkDotNet.Artifacts"}
PROJECT_FILES = {".csproj", ".props", ".targets"}

RULES = {
    "PD001": ("high", "exception text copied into the problem detail: it leaks implementation details"),
    "PD002": ("high", "exception or stack trace added as a problem extension"),
    "PD003": ("medium", "instance built as 'METHOD path', which is not a URI reference: use the escaped request path"),
    "PD004": ("medium", "title set to an error code: the title summarizes the problem type; codes go in errorCodes"),
    "PD005": ("medium", "error response that is not problem details (plain text or an anonymous object)"),
    "PD006": ("medium", "error text written directly to the response: write problems through IProblemDetailsService"),
    "PD007": ("high", "UseExceptionHandler() without AddProblemDetails(): the application fails at startup"),
    "PD008": ("medium", "IExceptionHandler without logging: since .NET 10 handled exceptions are not logged by the middleware"),
    "PD009": ("low", "SuppressDiagnosticsCallback: make sure exceptions are not logged twice (or not at all)"),
    "PD010": ("low", "Hellang.Middleware.ProblemDetails: replaced by the built-in services since .NET 7"),
}

# Rules that inspect string contents (interpolated instance values); the others run on code whose string
# contents are blanked, so text inside strings never triggers them.
STRING_RULES = {"PD003", "PD002"}

CS_PATTERNS: list[tuple[str, re.Pattern[str]]] = [
    ("PD001", re.compile(r"\b[Dd]etail\s*[:=]\s*[\w.?]*\b(exception|ex|e|error)(\??\.InnerException)*\??\.(Message|StackTrace|ToString\s*\(\s*\))")),
    ("PD002", re.compile(r"Extensions\s*(\[\s*|\.(Add|TryAdd)\s*\(\s*)\"[^\"\n]*(exception|stack|inner)[^\"\n]*\"", re.IGNORECASE)),
    ("PD003", re.compile(r"Instance\s*(=|\?\?=)\s*(\$\"\{[^}\n]*Method\}\s|[\w.]*Method\s*\+\s*\" )")),
    ("PD004", re.compile(r"(\btitle\s*:|\bTitle\s*=)\s*[\w.?]*\.Code\b")),
    ("PD005", re.compile(r"\b(Results|TypedResults)\.(BadRequest|NotFound|Conflict|UnprocessableEntity|Unauthorized|InternalServerError)\s*\(\s*(\$?@?\"|new\s*\{)"
                         r"|\breturn\s+(BadRequest|NotFound|Conflict|UnprocessableEntity|StatusCode)\s*\(\s*(\d+\s*,\s*)?(\$?@?\"|new\s*\{)"
                         r"|\bResults\.Json\s*\([^;]*statusCode\s*:\s*(StatusCodes\.Status)?[45]\d\d")),
    ("PD009", re.compile(r"\bSuppressDiagnosticsCallback\b")),
    ("PD010", re.compile(r"\busing\s+Hellang\b|\bAddProblemDetails\s*\(\s*\w+\s*=>\s*\w+\.(Map|IncludeExceptionDetails)\b")),
]

ERROR_STATUS = re.compile(r"Response\.StatusCode\s*=\s*(StatusCodes\.Status)?[45]\d\d")
WRITE_TEXT = re.compile(r"Response\.WriteAsync\s*\(")
USE_EXCEPTION_HANDLER = re.compile(r"\.UseExceptionHandler\s*\(\s*\)")
# Anything that satisfies the parameterless UseExceptionHandler(): problem details, or a configured path or handler.
ADD_PROBLEM_DETAILS = re.compile(r"\b(AddProblemDetails|AddStandardProblemDetails)\s*\(|Configure\s*<\s*ExceptionHandlerOptions\s*>|\bAddExceptionHandler\s*\(\s*\w+\s*=>")
EXCEPTION_HANDLER_CLASS = re.compile(r"class\s+(\w+)[^{;]*:\s*[^{;]*\bIExceptionHandler\b")
LOGGING = re.compile(r"\bLog\w*\s*\(|\[LoggerMessage\b|\blogger\.")
HELLANG_PACKAGE = re.compile(r"Include\s*=\s*\"Hellang\.Middleware\.ProblemDetails\"", re.IGNORECASE)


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


def class_body(text: str, start: int) -> str:
    """Returns the text of the class body that starts at the first brace after start."""
    open_index = text.find("{", start)
    if open_index < 0:
        return ""
    depth = 0
    for index in range(open_index, len(text)):
        if text[index] == "{":
            depth += 1
        elif text[index] == "}":
            depth -= 1
            if depth == 0:
                return text[open_index:index + 1]
    return text[open_index:]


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


def audit_cs_file(path: Path, text: str) -> list[tuple[Path, int, str, str]]:
    findings = []
    masked = mask_strings(text)
    for rule, pattern in CS_PATTERNS:
        source = text if rule in STRING_RULES else masked
        for m in pattern.finditer(source):
            detail = text[m.start():m.end()].strip().splitlines()[0][:80]
            findings.append((path, line_of(text, m.start()), rule, detail))
    status_lines = [line_of(text, m.start()) for m in ERROR_STATUS.finditer(masked)]
    for m in WRITE_TEXT.finditer(masked):
        line = line_of(text, m.start())
        if any(0 <= line - status_line <= 15 for status_line in status_lines):
            findings.append((path, line, "PD006", "Response.WriteAsync("))
    for m in EXCEPTION_HANDLER_CLASS.finditer(masked):
        body = class_body(masked, m.end())
        if not LOGGING.search(body):
            findings.append((path, line_of(text, m.start()), "PD008", m.group(1)))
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
    exception_handler_calls: list[tuple[Path, int]] = []
    has_problem_details = False
    for path in files:
        raw = path.read_text(encoding="utf-8", errors="ignore")
        if path.suffix in PROJECT_FILES:
            for m in HELLANG_PACKAGE.finditer(raw):
                findings.append((path, line_of(raw, m.start()), "PD010", "Hellang.Middleware.ProblemDetails package"))
            continue
        text = strip_comments(raw)
        masked = mask_strings(text)
        findings.extend(audit_cs_file(path, text))
        has_problem_details |= bool(ADD_PROBLEM_DETAILS.search(masked))
        exception_handler_calls.extend((path, line_of(text, m.start())) for m in USE_EXCEPTION_HANDLER.finditer(masked))

    # PD007 is a project-wide rule: the parameterless middleware needs IProblemDetailsService somewhere.
    if not has_problem_details:
        findings.extend((path, line, "PD007", "UseExceptionHandler()") for path, line in exception_handler_calls)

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
