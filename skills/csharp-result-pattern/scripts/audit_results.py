#!/usr/bin/env python3
"""Heuristic audit of the Result pattern in C# (RES001-RES008).

It does not use the Roslyn semantic model: it detects common text patterns. Review each
finding before changing code. See references/anti-patterns.md.
"""
from __future__ import annotations

import re
import sys
from pathlib import Path

SKIP_DIRS = {"bin", "obj", ".git", "node_modules", ".vs", "BenchmarkDotNet.Artifacts"}

# Methods that return Result: Result, Result<T>, Task<Result...>, ValueTask<Result...>.
RESULT_TYPE = r"(?:(?:Task|ValueTask)\s*<\s*)?Result\s*(?:<(?:[^<>]|<(?:[^<>]|<[^<>]*>)*>)*>)?\s*>?"
DECL_RE = re.compile(
    r"^\s*(?:(?:public|private|protected|internal|static|async|virtual|override|sealed|abstract|partial|new|extern)\s+)*"
    + RESULT_TYPE
    + r"\s+(\w+)\s*(?:<[^>()]*>)?\s*\(",
    re.MULTILINE,
)
# Composition operators whose return value is optional (side effects).
IGNORABLE = {"Tap", "TapError", "ShouldBeSuccess", "ShouldFailWith", "ShouldFailWithType", "ShouldFailWithCodes"}
ALLOWED_THROWS = {
    "ArgumentException", "ArgumentNullException", "ArgumentOutOfRangeException", "InvalidOperationException",
    "NotSupportedException", "NotImplementedException", "ObjectDisposedException", "UnreachableException",
    "OperationCanceledException", "FormatException", "InvalidEnumArgumentException",
}

RULES = {
    "RES001": "ignored result of a method that returns Result",
    "RES002": "catch (Exception) without a filter converted into Error/Result",
    "RES003": ".Value read directly on the call that produces the Result",
    "RES004": "Result<bool>: use Result or a named type",
    "RES005": "exception detail (Message/StackTrace/ToString) inside an Error",
    "RES006": "custom exception thrown in a method that returns Result",
    "RES007": "cancellation converted into Error (it must propagate)",
    "RES008": "HTTP status constants outside the web layer",
}


def strip_comments(text: str) -> str:
    """Replaces comments with spaces, keeping line breaks and positions."""
    out, i, n = [], 0, len(text)
    in_str: str | None = None
    while i < n:
        c = text[i]
        if in_str:
            out.append(c)
            if c == "\\" and in_str == '"' and i + 1 < n:
                out.append(text[i + 1]); i += 2; continue
            if c == in_str:
                in_str = None
            i += 1; continue
        if c in "\"'":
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


def match_close(text: str, open_idx: int, open_ch: str = "(", close_ch: str = ")") -> int:
    depth = 0
    for k in range(open_idx, len(text)):
        if text[k] == open_ch:
            depth += 1
        elif text[k] == close_ch:
            depth -= 1
            if depth == 0:
                return k
    return -1


def line_of(text: str, idx: int) -> int:
    return text.count("\n", 0, idx) + 1


def body_span(text: str, after_paren: int) -> tuple[int, int] | None:
    """Method body starting at the ')' of its parameters: a {...} block or an => ...; expression."""
    m = re.compile(r"\s*(?:where[^{=]*)?(\{|=>)").match(text, after_paren + 1)
    if not m:
        return None
    if m.group(1) == "{":
        start = m.end() - 1
        end = match_close(text, start, "{", "}")
        return (start, end) if end > 0 else None
    depth, k = 0, m.end()
    while k < len(text):
        ch = text[k]
        if ch in "({[":
            depth += 1
        elif ch in ")}]":
            depth -= 1
        elif ch == ";" and depth <= 0:
            return (m.end(), k)
        k += 1
    return None


def is_web_project(path: Path, cache: dict[Path, bool]) -> bool:
    for parent in path.parents:
        if parent in cache:
            return cache[parent]
        projects = list(parent.glob("*.csproj"))
        if projects:
            content = projects[0].read_text(encoding="utf-8", errors="ignore")
            web = "Microsoft.NET.Sdk.Web" in content or "IsTestProject" in content or "Test" in projects[0].stem
            cache[parent] = web
            return web
    return False


def collect_files(args: list[str]) -> list[Path]:
    roots = [Path(a) for a in args] or [Path(".")]
    files: list[Path] = []
    for root in roots:
        if root.is_file() and root.suffix == ".cs":
            files.append(root)
        elif root.is_dir():
            for p in root.rglob("*.cs"):
                if not any(part in SKIP_DIRS for part in p.parts):
                    files.append(p)
    return sorted(set(files))


NON_RESULT_DECL_RE = re.compile(
    r"^\s*(?:(?:public|private|protected|internal|static|async|virtual|override|sealed|abstract|partial|new|extern)\s+)+"
    r"(?!Result\b|Result<|Task<Result|ValueTask<Result)[\w.<>\[\],? ]+?\s+(\w+)\s*(?:<[^>()]*>)?\s*\(",
    re.MULTILINE,
)
TYPE_DECL_RE = re.compile(r"\b(?:class|interface|record|struct)\s+(\w+)")


def returns_result(text: str, prefix: str, name: str, result_by_type: dict, path, sources: dict) -> bool:
    """For a name declared with Result and with other return types: whether this call's receiver returns Result."""
    receiver = re.search(r"(\w+)\.\s*$", prefix)
    if receiver is None:
        # A call without receiver: a method of this file.
        return name in {m.group(1) for m in DECL_RE.finditer(text)}
    declared = re.search(r"([\w.]+)(?:<[^>]*>)?\??\s+" + re.escape(receiver.group(1)) + r"\b\s*[=;,)]", text)
    if declared is None:
        return False
    return name in result_by_type.get(declared.group(1).split(".")[-1], set())


def not_a_result_receiver(text: str, prefix: str) -> bool:
    """True when the call's receiver is declared in this file as a context or a cancellation token source."""
    receiver = re.search(r"(\w+)\.\s*$", prefix)
    if receiver is None:
        return False
    declared = re.search(r"([\w.]+)(?:<[^>]*>)?\??\s+" + re.escape(receiver.group(1)) + r"\b\s*[=;,)]", text)
    return declared is not None and (declared.group(1).endswith("Context") or declared.group(1) == "CancellationTokenSource")


def main(argv: list[str]) -> int:
    strict = "--strict" in argv
    files = collect_files([a for a in argv if not a.startswith("--")])
    sources = {f: strip_comments(f.read_text(encoding="utf-8", errors="ignore")) for f in files}

    # 1) Names of methods that return Result across all analyzed files.
    result_methods: set[str] = set()
    for text in sources.values():
        result_methods.update(m.group(1) for m in DECL_RE.finditer(text))
    result_methods -= IGNORABLE
    non_result_methods: set[str] = set()
    result_by_type: dict[str, set[str]] = {}
    for text in sources.values():
        non_result_methods.update(m.group(1) for m in NON_RESULT_DECL_RE.finditer(text))
        declared = {m.group(1) for m in DECL_RE.finditer(text)}
        for type_name in TYPE_DECL_RE.findall(text):
            result_by_type.setdefault(type_name, set()).update(declared)
    ambiguous = result_methods & non_result_methods

    findings: list[tuple[Path, int, str, str]] = []
    web_cache: dict[Path, bool] = {}

    for path, text in sources.items():
        # RES001 and RES003: calls to Result methods.
        if result_methods:
            names = "|".join(sorted(map(re.escape, result_methods)))
            stmt_re = re.compile(r"^[ \t]*(?:await\s+)?(?:[\w.\]\[]+(?:\([^()]*\))?\.)*(" + names + r")\s*(?:<[^>()]*>)?\(", re.MULTILINE)
            for m in stmt_re.finditer(text):
                prefix = text[m.start():m.start(1)]
                if re.search(r"\b(return|new|var|throw)\b|=", prefix):
                    continue
                # Binding configuration to options (configuration.GetSection("X").Bind(options)) is not Result.Bind.
                if m.group(1) == "Bind" and re.search(r"(?i)config|GetSection\(|options", prefix):
                    continue
                # Same name, other type: DbContext.SaveChangesAsync, CancellationTokenSource.Cancel, or a name some type
                # declares with another return type (SseEventHub.Validate): flag it only when the receiver's type returns Result.
                if not_a_result_receiver(text, prefix):
                    continue
                if m.group(1) in ambiguous and not returns_result(text, prefix, m.group(1), result_by_type, path, sources):
                    continue
                # A continuation line (the value of an assignment, an argument or an expression body) is not a statement.
                previous = text[:m.start()].rstrip()
                if previous.endswith(("=", "=>", "(", ",", "?", ":", "&&", "||")):
                    continue
                close = match_close(text, m.end() - 1)
                if close < 0:
                    continue
                tail = text[close + 1:close + 40].lstrip()
                # Declarations (with a return type before the name) no longer match because of the anchor; an immediate ; means a statement.
                if tail.startswith(";"):
                    line_text = text[m.start():text.find("\n", m.start())]
                    if not DECL_RE.match(line_text):
                        findings.append((path, line_of(text, m.start(1)), "RES001", f"{m.group(1)}(...)"))

            call_re = re.compile(r"\b(" + names + r")\s*(?:<[^>()]*>)?\(")
            for m in call_re.finditer(text):
                close = match_close(text, m.end() - 1)
                if close > 0 and re.match(r"\s*\)?\s*\.Value\b", text[close + 1:close + 20]):
                    findings.append((path, line_of(text, m.start()), "RES003", f"{m.group(1)}(...).Value"))

        # RES002 and RES007: problematic catch blocks that return errors.
        for m in re.finditer(r"catch\s*\(\s*(?:System\.)?(Exception|OperationCanceledException|TaskCanceledException)\b[^)]*\)\s*(when\b)?", text):
            if m.group(2):
                continue
            brace = text.find("{", m.end())
            end = match_close(text, brace, "{", "}") if brace >= 0 else -1
            block = text[brace:end] if end > 0 else ""
            if re.search(r"\breturn\b[^;]*(Error\b|Error\.|Result\b|Result\.|Failure|Errors\.)", block):
                rule = "RES002" if m.group(1) == "Exception" else "RES007"
                findings.append((path, line_of(text, m.start()), rule, m.group(0).strip()))

        # RES004
        for m in re.finditer(r"\bResult\s*<\s*bool\s*>", text):
            findings.append((path, line_of(text, m.start()), "RES004", "Result<bool>"))

        # RES005
        for m in re.finditer(r"\bError\.\w+\s*\(", text):
            close = match_close(text, m.end() - 1)
            args = text[m.end():close] if close > 0 else ""
            if re.search(r"\.(Message|StackTrace|InnerException)\b|\b(ex|exception|e)\.ToString\(\)", args):
                findings.append((path, line_of(text, m.start()), "RES005", text[m.start():m.end()] + "...)"))

        # RES006: custom exceptions thrown inside methods that return Result.
        for m in DECL_RE.finditer(text):
            if m.group(1) in IGNORABLE:
                continue
            paren = m.end() - 1
            close = match_close(text, paren)
            span = body_span(text, close) if close > 0 else None
            if not span:
                continue
            for t in re.finditer(r"\bthrow\s+new\s+([\w.]+)", text[span[0]:span[1]]):
                exc = t.group(1).split(".")[-1]
                if exc not in ALLOWED_THROWS and not exc.endswith("AssertionException"):
                    findings.append((path, line_of(text, span[0] + t.start()), "RES006", f"{m.group(1)} throws {exc}"))

        # RES008
        if not is_web_project(path.resolve(), web_cache):
            for m in re.finditer(r"\bStatusCodes\.Status\d+\w*", text):
                findings.append((path, line_of(text, m.start()), "RES008", m.group(0)))

    findings.sort(key=lambda f: (str(f[0]), f[1], f[2]))
    for path, line, rule, detail in findings:
        print(f"{path}:{line}: {rule} {RULES[rule]} — {detail}")

    print(f"\n{len(files)} files analyzed, {len(result_methods)} Result methods detected, {len(findings)} findings.")
    if findings:
        counts: dict[str, int] = {}
        for f in findings:
            counts[f[2]] = counts.get(f[2], 0) + 1
        print("By rule: " + ", ".join(f"{k}={v}" for k, v in sorted(counts.items())))
        print("These are heuristics: review each case (references/anti-patterns.md).")
    return 1 if strict and findings else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
