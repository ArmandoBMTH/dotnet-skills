"""Heuristic audit of server-sent event code in C#, JavaScript and TypeScript files.

Usage: audit_sse.py <path>... [--strict]
Rules SSE001-SSE010 are described in references/ of the dotnet-server-sent-events skill. A finding can be
suppressed with a comment "audit-sse: ignore SSEnnn" on the same line or the line above.
Exit code: 0, or 1 with --strict when there are warnings.
"""
import re
import sys
from pathlib import Path

SKIP_DIRS = {"bin", "obj", "node_modules", ".git", ".vs"}
CODE_SUFFIXES = {".cs", ".js", ".mjs", ".ts", ".tsx", ".jsx"}

SSE_MARKERS = re.compile(r"ServerSentEvents|SseItem<|SseParser|text/event-stream|EventSource\b")


def strip_cs_comments(text: str) -> str:
    """Blanks // and /* */ comments and keeps line numbers; leaves string contents as they are."""
    text = re.sub(r"/\*.*?\*/", lambda m: re.sub(r"[^\n]", " ", m.group(0)), text, flags=re.S)
    return re.sub(r"(?<![:\"'])//[^\n]*", "", text)


def line_of(text: str, index: int) -> int:
    return text.count("\n", 0, index) + 1


def suppressed(lines: list[str], line: int, rule: str) -> bool:
    marker = f"audit-sse: ignore {rule}"
    return marker in lines[line - 1] or (line >= 2 and marker in lines[line - 2])


def method_bodies(text: str):
    """Yields (start, end) of brace-delimited blocks that follow a method or lambda header."""
    for match in re.finditer(r"\)\s*(?:=>\s*)?\{", text):
        depth, index = 0, match.end() - 1
        while index < len(text):
            if text[index] == "{":
                depth += 1
            elif text[index] == "}":
                depth -= 1
                if depth == 0:
                    yield match.start(), index
                    break
            index += 1


def audit_cs(path: Path, raw: str, findings: list):
    text = strip_cs_comments(raw)
    uses_sse = bool(SSE_MARKERS.search(text))

    def add(index: int, rule: str, severity: str, message: str):
        findings.append((path, line_of(text, index), rule, severity, message))

    # SSE001: hand-written event streams.
    for m in re.finditer(r"ContentType\s*=\s*\"text/event-stream\"|WriteAsync\(\s*\$?\"(?:data|event|id|retry):", text):
        add(m.start(), "SSE001", "warning", "Hand-written event stream: use TypedResults.ServerSentEvents (.NET 10).")

    if uses_sse:
        # SSE002: unbounded or lossy buffers in SSE code.
        for m in re.finditer(r"Channel\.CreateUnbounded\b", text):
            add(m.start(), "SSE002", "warning", "Unbounded channel in streaming code: memory grows with slow clients; use a bounded buffer that disconnects.")
        for m in re.finditer(r"BoundedChannelFullMode\.Drop(?:Oldest|Newest|Write)", text):
            add(m.start(), "SSE002", "warning", "A dropping buffer loses events silently; disconnect the subscriber so it replays.")

        # SSE003: buffered HTTP reads of a stream.
        for m in re.finditer(r"\.GetStringAsync\(|\.ReadAsStringAsync\(", text):
            add(m.start(), "SSE003", "warning", "Reading an event stream as a string buffers the whole endless body.")
        for m in re.finditer(r"\.(?:GetAsync|SendAsync)\(([^;]*?)\);", text, flags=re.S):
            if "ResponseHeadersRead" not in m.group(1) and "SseParser" in text:
                add(m.start(), "SSE003", "warning", "Event stream requested without HttpCompletionOption.ResponseHeadersRead: the body is buffered.")

        # SSE005: Last-Event-ID read without validation.
        for m in re.finditer(r"Headers\[\s*\"Last-Event-ID\"\s*\]|Query\[\s*\"lastEventId\"\s*\]", text, flags=re.I):
            if "LastEventId.TryRead" not in text and "LastEventId.IsValid" not in text:
                add(m.start(), "SSE005", "warning", "Last-Event-ID is untrusted input: validate it (LastEventId.TryRead).")

    # SSE004: SSE endpoints without the stream conventions.
    if "TypedResults.ServerSentEvents" in text or "Results.ServerSentEvents" in text:
        if "WithServerSentEvents" not in text and "DisableRequestTimeout" not in text:
            m = re.search(r"(?:Typed)?Results\.ServerSentEvents", text)
            add(m.start(), "SSE004", "info", "Stream endpoint without WithServerSentEvents()/DisableRequestTimeout: check request timeouts and proxy buffering.")
        if "ApplicationStopping" not in text and "SseConnectionPolicy" not in text and ".Apply(" not in text:
            m = re.search(r"(?:Typed)?Results\.ServerSentEvents", text)
            add(m.start(), "SSE004", "info", "Stream without an immediate first event, heartbeats or ApplicationStopping: apply SseConnectionPolicy.")

    # SSE006: DbContext injected into a stream endpoint (lambda or named handler that returns a stream).
    for m in re.finditer(r"\(([^()]*\b\w*DbContext\s+\w+[^()]*)\)\s*=>\s*(?:\{[^{}]*?)?(?:Typed)?Results\.ServerSentEvents", text, flags=re.S):
        add(m.start(), "SSE006", "warning", "A DbContext injected into a stream endpoint lives as long as the connection; read before streaming or use short scopes.")
    for m in re.finditer(r"ServerSentEventsResult<[^>]*>[^(]*?\s\w+\s*\(([^)]*\b\w*DbContext\s+\w+[^)]*)\)", text, flags=re.S):
        add(m.start(), "SSE006", "warning", "A DbContext injected into a stream endpoint lives as long as the connection; read before streaming or use short scopes.")

    # SSE009: a stream source that polls a data store per connection.
    for start, end in method_bodies(text):
        body = text[start:end]
        header = text[max(0, start - 300):start]
        if ("IAsyncEnumerable" in header and "yield return" in body and "Task.Delay(" in body
                and re.search(r"\.(?:ToListAsync|ToArrayAsync|FirstOrDefaultAsync|SingleOrDefaultAsync|AnyAsync|CountAsync|QueryAsync|ExecuteReaderAsync)\(", body)):
            add(start, "SSE009", "warning", "A stream source polls a data store: N connections run N queries per interval; publish once to a hub.")

    # SSE010: async iterator with a token but without [EnumeratorCancellation].
    for m in re.finditer(r"async\s+IAsyncEnumerable<[^>]*(?:<[^>]*>)?[^>]*>\s+\w+(?:<[^>]*>)?\s*\(([^)]*)\)", text, flags=re.S):
        params = m.group(1)
        if "CancellationToken" in params and "EnumeratorCancellation" not in params:
            add(m.start(), "SSE010", "warning", "Async iterator without [EnumeratorCancellation]: the request token never reaches it.")


def audit_script(path: Path, text: str, findings: list):
    if "EventSource" not in text:
        return
    lines = text.splitlines()
    for number, line in enumerate(lines, start=1):
        # SSE007: credentials in the stream URL.
        if re.search(r"(access_token|token|apikey|api_key)=", line, flags=re.I) and ("EventSource" in line or "events" in line.lower()):
            findings.append((path, number, "SSE007", "warning", "Credential in an event stream URL: URLs are logged; use cookies or a single-use ticket."))
        if re.search(r"\.innerHTML\s*=", line):
            findings.append((path, number, "SSE007", "warning", "innerHTML with event data allows script injection; use textContent."))
    # SSE008: giving up after a non-200 response.
    if re.search(r"new\s+EventSource\(", text) and "CLOSED" not in text:
        m = re.search(r"new\s+EventSource\(", text)
        findings.append((path, line_of(text, m.start()), "SSE008", "info", "No handling of readyState CLOSED: after a 401/429/503 the browser never reconnects by itself."))


def collect(paths: list[str]) -> list[Path]:
    files = []
    for arg in paths:
        root = Path(arg)
        if root.is_file():
            files.append(root)
            continue
        for path in root.rglob("*"):
            if path.suffix in CODE_SUFFIXES and not (set(path.parts) & SKIP_DIRS):
                files.append(path)
    return sorted(set(files))


def main(argv: list[str]) -> int:
    strict = "--strict" in argv
    targets = [a for a in argv if not a.startswith("--")]
    if not targets:
        print(__doc__)
        return 2
    files = collect(targets)
    findings: list = []
    for path in files:
        raw = path.read_text(encoding="utf-8", errors="ignore")
        if path.suffix == ".cs":
            audit_cs(path, raw, findings)
        else:
            audit_script(path, raw, findings)

    reported = []
    for path, line, rule, severity, message in dict.fromkeys(findings):
        lines = path.read_text(encoding="utf-8", errors="ignore").splitlines()
        if line <= len(lines) and suppressed(lines, line, rule):
            continue
        reported.append((path, line, rule, severity, message))

    for path, line, rule, severity, message in sorted(reported, key=lambda f: (str(f[0]), f[1])):
        print(f"{path}:{line}: {rule} [{severity}] {message}")
    warnings = sum(1 for f in reported if f[3] == "warning")
    print(f"\n{len(files)} files analyzed, {warnings} warning(s), {len(reported) - warnings} info finding(s). Heuristics: confirm each one.")
    return 1 if strict and warnings else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
