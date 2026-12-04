"""Heuristic audit of timeouts, retries and failure handling in C# files and project files.

Usage: audit_resilience.py <path>... [--strict]
Rules RSL001-RSL012 are described in the dotnet-resilience skill. A finding can be suppressed with a comment
"audit-resilience: ignore RSLnnn" on the same line or the line above.
Exit code: 0; 1 with --strict when there are warnings; 2 for incorrect usage or a missing path.
"""
import re
import sys
from pathlib import Path

SKIP_DIRS = {"bin", "obj", "node_modules", ".git", ".vs"}
TEST_FOLDER = re.compile(r"(^|[._-])tests?($|[._-])", re.I)
HANDLERS = re.compile(r"\.(AddStandardResilienceHandler|AddStandardHedgingHandler|AddResilienceHandler)\s*\(|\.AddResilientHttpClient\s*<")


def is_test_file(path: Path, root: Path) -> bool:
    try:
        parts = path.resolve().relative_to(root.resolve()).parts
    except ValueError:
        parts = path.parts
    return any(TEST_FOLDER.search(part) for part in parts[:-1]) or path.stem.endswith("Tests")


def strip_comments(text: str) -> str:
    text = re.sub(r"/\*.*?\*/", lambda m: re.sub(r"[^\n]", " ", m.group(0)), text, flags=re.S)
    return re.sub(r"(?<![:\"'])//[^\n]*", "", text)


def line_of(text: str, index: int) -> int:
    return text.count("\n", 0, index) + 1


def statement_at(text: str, index: int) -> tuple[int, int]:
    """Returns the bounds of the statement around index: from the previous ';', '{' or '}' at depth 0 to the next ';'."""
    start = max(text.rfind(";", 0, index), text.rfind("{\n", 0, index), text.rfind("}\n", 0, index)) + 1
    depth = 0
    for position in range(index, len(text)):
        char = text[position]
        if char in "({[":
            depth += 1
        elif char in ")}]":
            depth -= 1
        elif char == ";" and depth <= 0:
            return start, position
    return start, len(text)


def audit_cs(path: Path, root: Path, raw: str, findings: list, retrying_strategy: bool):
    text = strip_comments(raw)
    test = is_test_file(path, root)

    def add(index: int, rule: str, severity: str, message: str):
        findings.append((path, line_of(text, index), rule, severity, message))

    if not test:
        for m in re.finditer(r"\bnew\s+HttpClient\s*\(\s*\)", text):
            add(m.start(), "RSL001", "warning", "new HttpClient() without a handler: use IHttpClientFactory (AddHttpClient / AddResilientHttpClient) so connections are pooled and the client has timeouts and retries.")
        for m in re.finditer(r"\.Timeout\s*=\s*(?:System\.Threading\.)?Timeout\.InfiniteTimeSpan", text):
            add(m.start(), "RSL001", "warning", "HttpClient without a deadline: keep a finite Timeout above the pipeline's total timeout as a backstop.")

    for m in re.finditer(r"\.AddStandardResilienceHandler\s*\(", text):
        start, end = statement_at(text, m.start())
        statement = text[start:end]
        if not re.search(r"DisableForUnsafeHttpMethods|DisableFor\s*\(|Retry\.ShouldHandle", statement):
            add(m.start(), "RSL002", "warning", "The standard resilience handler retries every method, POST and PATCH included: call Retry.DisableForUnsafeHttpMethods() or DisableFor(...), or use AddResilientHttpClient (idempotent requests and Idempotency-Key only).")

    for m in HANDLERS.finditer(text):
        start, end = statement_at(text, m.start())
        statement = text[start:end]
        if m.start() != start + next(HANDLERS.finditer(statement)).start():
            continue  # Report each statement once, at its first handler.
        handlers = [h for h in HANDLERS.finditer(statement) if not re.match(r"\.AddResilienceHandler\s*\(\s*\"[^\"]*chaos", statement[h.start():], re.I)]
        if len(handlers) > 1 and "RemoveAllResilienceHandlers" not in statement:
            add(m.start(), "RSL003", "warning", "Several resilience handlers on one client: their retries multiply. Keep one pipeline (chaos handlers excepted), or call RemoveAllResilienceHandlers() first.")

    if not test:
        for m in re.finditer(r"\bcatch\b", text):
            window_before = text[max(0, m.start() - 700):m.start()]
            window_after = text[m.start():m.start() + 500]
            loop = re.search(r"\b(for|while)\s*\(", window_before)
            if loop and re.search(r"\b(Task\.Delay|Thread\.Sleep)\s*\(", window_after) and re.search(r"attempt|retr(y|ies)|tries", window_before + window_after, re.I):
                add(m.start(), "RSL004", "warning", "Hand-written retry loop: use a resilience pipeline (backoff with jitter, a cap, transient-only handling, telemetry) instead.")
        for m in re.finditer(r"\bThread\.Sleep\s*\(", text):
            add(m.start(), "RSL005", "warning", "Thread.Sleep blocks a thread-pool thread: use await Task.Delay(delay, timeProvider, cancellationToken) or a pipeline delay.")

    if re.search(r"\bBeginTransaction(Async)?\s*\(", text) and "CreateExecutionStrategy" not in text:
        m = re.search(r"\bBeginTransaction(Async)?\s*\(", text)
        severity = "warning" if retrying_strategy else "info"
        add(m.start(), "RSL006", severity, "Explicit transaction outside CreateExecutionStrategy().ExecuteAsync(...): with EnableRetryOnFailure it throws, and without it a transient failure is not retried as a unit.")

    for m in re.finditer(r"\bPolicy\s*\.\s*(Handle|HandleResult|TimeoutAsync|BulkheadAsync|WrapAsync)\b|\.(WaitAndRetryAsync|WaitAndRetry|CircuitBreakerAsync|AdvancedCircuitBreakerAsync)\s*\(|\b(AddTransientHttpErrorPolicy|AddPolicyHandler)\s*\(", text):
        add(m.start(), "RSL007", "warning", "Polly v7 API or Microsoft.Extensions.Http.Polly: use Polly v8 pipelines (AddResiliencePipeline) and Microsoft.Extensions.Http.Resilience.")

    for m in re.finditer(r"(\.?[\w.]*?)\bBackoffType\s*=\s*DelayBackoffType\.Exponential", text):
        start, end = statement_at(text, m.start())
        prefix = m.group(1)
        if prefix.endswith(".Retry.") or "HttpRetryStrategyOptions" in text[max(0, start - 200):m.start()]:
            continue  # The HTTP retry options (standard handler included) default to UseJitter = true.
        if prefix:
            # An assignment (options.Retry.BackoffType = ...): look for the same object's UseJitter a few lines around.
            nearby = text[text.rfind("\n", 0, max(0, start - 300)) + 1:end + 300]
            jitter = re.search(re.escape(prefix) + r"UseJitter\s*=\s*true", nearby)
        else:
            jitter = re.search(r"UseJitter\s*=\s*true", text[start:end])
        if not jitter:
            add(m.start(), "RSL008", "warning", "Exponential backoff without jitter: instances that failed together retry together; set UseJitter = true.")

    for m in re.finditer(r"MaxRetryAttempts\s*=\s*(int\.MaxValue|\d+)", text):
        value = m.group(1)
        if value == "int.MaxValue" or int(value) > 10:
            add(m.start(), "RSL009", "warning", f"MaxRetryAttempts = {value}: retries multiply the load on a failing dependency; use 2-3 and a circuit breaker.")
    for m in re.finditer(r"EnableRetryOnFailure\s*\(\s*(?:maxRetryCount\s*:\s*)?(\d+)", text):
        if int(m.group(1)) > 10:
            add(m.start(), "RSL009", "warning", f"EnableRetryOnFailure({m.group(1)}): long waits per failing request; use 3-6 and a bounded maxRetryDelay.")

    if not test:
        for m in re.finditer(r"\.ExecuteAsync\s*\(\s*(?:static\s+)?async\s+(?:_|\(\s*\w+\s*,\s*_\s*\))\s*=>", text):
            add(m.start(), "RSL010", "warning", "The pipeline's cancellation token is discarded ('_'): timeouts cannot cancel the operation; pass the token the pipeline gives.")

    for m in re.finditer(r"\bMapHealthChecks\s*\(\s*\"[^\"]*live[^\"]*\"", text, re.I):
        start, end = statement_at(text, m.start())
        if "Predicate" not in text[m.start():end]:
            add(m.start(), "RSL011", "warning", "Liveness endpoint without a Predicate runs every health check: a database or downstream outage would restart every instance. Use Predicate = _ => false.")


def audit_project(path: Path, text: str, findings: list):
    for m in re.finditer(r"<Package(?:Reference|Version)\b[^>]*>", text):
        tag = m.group(0)
        include = re.search(r"Include=\"([^\"]+)\"", tag)
        version = re.search(r"Version=\"([^\"]+)\"", tag)
        if not include or not version:
            continue
        name, ver = include.group(1), version.group(1)
        parts = re.match(r"\[?(\d+)\.(\d+)\.?(\d+)?", ver)
        if not parts:
            continue
        major, minor, patch = int(parts.group(1)), int(parts.group(2)), int(parts.group(3) or 0)
        line = line_of(text, m.start())
        if name == "Microsoft.Extensions.Http.Polly" or (name == "Polly" and major < 8):
            findings.append((path, line, "RSL007", "warning", f"{name} {ver}: Polly v7 based; use Microsoft.Extensions.Http.Resilience and Polly.Core 8.x."))
        elif name in ("Microsoft.Extensions.Http.Resilience", "Microsoft.Extensions.Resilience", "Microsoft.Extensions.TimeProvider.Testing") and major >= 11:
            findings.append((path, line, "RSL012", "warning", f"{name} {ver}: the .NET 11 line; use 10.11.1 on net10.0."))
        elif name.startswith("Polly") and major == 8 and (minor, patch) < (9, 1):
            findings.append((path, line, "RSL012", "info", f"{name} {ver}: pin Polly packages to 8.9.1 (fixes for the circuit breaker's ExecutionContext, a scheduler deadlock and cancellation)."))


def collect(paths: list[str]) -> dict[Path, Path]:
    """Maps every file to the root it was found under (test folders are detected below that root)."""
    files: dict[Path, Path] = {}
    for arg in paths:
        root = Path(arg)
        if root.is_file():
            files.setdefault(root, root.parent)
            continue
        for path in root.rglob("*"):
            if path.suffix in {".cs", ".csproj", ".props", ".targets"} and not (set(path.relative_to(root).parts) & SKIP_DIRS):
                files.setdefault(path, root)
    return dict(sorted(files.items()))


def main(argv: list[str]) -> int:
    strict = "--strict" in argv
    targets = [a for a in argv if not a.startswith("--")]
    if not targets:
        print(__doc__)
        return 2
    missing = [t for t in targets if not Path(t).exists()]
    if missing:
        print(f"Path not found: {', '.join(missing)}", file=sys.stderr)
        return 2
    files = collect(targets)
    if not files:
        print("No C# or project files found.")
        return 0

    sources = {path: path.read_text(encoding="utf-8", errors="ignore") for path in files}
    retrying_strategy = any("EnableRetryOnFailure" in text for text in sources.values())
    findings: list = []
    for path, raw in sources.items():
        if path.suffix == ".cs":
            audit_cs(path, files[path], raw, findings, retrying_strategy)
        else:
            audit_project(path, raw, findings)

    reported = []
    for path, line, rule, severity, message in dict.fromkeys(findings):
        lines = sources[path].splitlines()
        marker = f"audit-resilience: ignore {rule}"
        if line <= len(lines) and (marker in lines[line - 1] or (line >= 2 and marker in lines[line - 2])):
            continue
        reported.append((path, line, rule, severity, message))

    for path, line, rule, severity, message in sorted(reported, key=lambda f: (str(f[0]), f[1])):
        print(f"{path}:{line}: {rule} [{severity}] {message}")
    warnings = sum(1 for f in reported if f[3] == "warning")
    print(f"\n{len(files)} files analyzed, {warnings} warning(s), {len(reported) - warnings} info finding(s). Heuristics: confirm each one.")
    return 1 if strict and warnings else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
