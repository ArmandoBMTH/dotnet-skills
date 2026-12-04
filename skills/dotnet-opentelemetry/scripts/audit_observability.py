"""Heuristic audit of logging, tracing and metrics code in C# files and project files.

Usage: audit_observability.py <path>... [--strict]
Rules OBS001-OBS012 are described in the dotnet-opentelemetry skill. A finding can be suppressed with a comment
"audit-observability: ignore OBSnnn" on the same line or the line above.
Exit code: 0, or 1 with --strict when there are warnings.
"""
import re
import sys
from pathlib import Path

SKIP_DIRS = {"bin", "obj", "node_modules", ".git", ".vs"}
TEST_FOLDER = re.compile(r"(^|[._-])tests?($|[._-])", re.I)

LOG_METHOD = (r"\.Log(?:Trace|Debug|Information|Warning|Error|Critical)?\s*\(\s*(?:LogLevel\.\w+\s*,\s*)?"
              r"(?:(?:new\s+EventId\([^)]*\)|[\w.]+)\s*,\s*){0,2}")
SENSITIVE = re.compile(
    r"\{(Password|Passwd|Pwd|Secret|ClientSecret|Token|AccessToken|RefreshToken|ApiKey|Authorization|Cookie|"
    r"ConnectionString|CardNumber|Pan|Cvv|Email|EmailAddress|Phone|PhoneNumber|Ssn|NationalId)\}", re.I)


def is_test_file(path: Path) -> bool:
    return any(TEST_FOLDER.search(part) for part in path.parts[:-1]) or path.stem.endswith("Tests")


def strip_comments(text: str) -> str:
    text = re.sub(r"/\*.*?\*/", lambda m: re.sub(r"[^\n]", " ", m.group(0)), text, flags=re.S)
    return re.sub(r"(?<![:\"'])//[^\n]*", "", text)


def line_of(text: str, index: int) -> int:
    return text.count("\n", 0, index) + 1


def audit_cs(path: Path, raw: str, findings: list):
    text = strip_comments(raw)
    test = is_test_file(path)

    def add(index: int, rule: str, severity: str, message: str):
        findings.append((path, line_of(text, index), rule, severity, message))

    for m in re.finditer(LOG_METHOD + r"(?:\$+@?|@\$+)\"", text):
        add(m.start(), "OBS001", "warning", "Interpolated log message: built even when the level is disabled, values lost as fields; use a template or [LoggerMessage].")
    for m in re.finditer(LOG_METHOD + r"\"[^\"\n]*\"\s*\+", text):
        add(m.start(), "OBS002", "warning", "Concatenated log message: use a message template or [LoggerMessage].")

    if not test:
        for m in re.finditer(r"\b(?:Console\.Write(?:Line)?|Debug\.WriteLine|Trace\.WriteLine)\s*\(", text):
            add(m.start(), "OBS003", "info", "Direct console or debug output: use ILogger so entries are structured and correlated.")
        creations = list(re.finditer(r"\bnew\s+(ActivitySource|Meter)\s*\(", text))
        creations += list(re.finditer(r"\b(ActivitySource|Meter)\??\s+\w+\s*=\s*new\s*\(", text))
        for m in creations:
            line = text[text.rfind("\n", 0, m.start()) + 1:text.find("\n", m.start())]
            if "static readonly" not in line:
                add(m.start(), "OBS004", "warning", f"{m.group(1)} created outside a static field: create one per component, once.")
        for m in re.finditer(r"\b(AlwaysOnSampler|SimpleActivityExportProcessor|SimpleLogRecordExportProcessor)\b", text):
            add(m.start(), "OBS007", "warning", f"{m.group(1)} in application code: synchronous export or recording every trace; use batching and a ratio sampler.")

    if re.search(r"Correlation-?Id", text, re.I) and "Guid.NewGuid()" in text:
        m = re.search(r"Correlation-?Id", text, re.I)
        add(m.start(), "OBS005", "warning", "Custom correlation id: use the W3C trace context (Activity.TraceId), which every library propagates.")

    for m in re.finditer(r"\"[^\"\n]*\"", text):
        s = SENSITIVE.search(m.group(0))
        if s and ("Log" in text[max(0, m.start() - 200):m.start()] or "LoggerMessage" in text[max(0, m.start() - 200):m.start()]):
            add(m.start(), "OBS006", "warning", f"Placeholder {{{s.group(1)}}} in a log template: secrets and personal data must not be logged; log an identifier or redact.")

    for m in re.finditer(r"\bAddTraceBasedSampler\s*\(", text):
        add(m.start(), "OBS009", "info", "Trace-based log sampling also drops console logs of unsampled traces (verified); make sure that is intended.")
    for m in re.finditer(r"\.TraceIdentifier\b", text):
        line = text[text.rfind("\n", 0, m.start()) + 1:m.start()]
        if "Activity" in line and "??" in line:
            continue  # A fallback when there is no activity, as ASP.NET Core itself does.
        add(m.start(), "OBS010", "info", "HttpContext.TraceIdentifier is a Kestrel request counter, not the trace id; use Activity.Current.TraceId.")

    for m in re.finditer(r"\.StartActivity\s*\(", text):
        line_start = text.rfind("\n", 0, m.start()) + 1
        line = text[line_start:text.find("\n", m.start())].strip()
        if not re.match(r"^(using\b|return\b|\?|:|=>)", line) and "using " not in line and "=>" not in line:
            add(m.start(), "OBS011", "warning", "Activity started without 'using': it must be disposed to end the span and restore Activity.Current.")

    if re.search(r"\bUseOtlpExporter\s*\(", text) and not re.search(r"OTEL_EXPORTER_OTLP_ENDPOINT|OtlpEndpointVariable", text):
        m = re.search(r"\bUseOtlpExporter\s*\(", text)
        add(m.start(), "OBS012", "info", "OTLP exporter added unconditionally: without an endpoint it exports to localhost:4317 forever; add it only when OTEL_EXPORTER_OTLP_ENDPOINT is set.")


def audit_project(path: Path, text: str, findings: list):
    for m in re.finditer(r"<Package(?:Reference|Version)\b[^>]*>", text):
        tag = m.group(0)
        include = re.search(r"Include=\"([^\"]+)\"", tag)
        version = re.search(r"Version=\"([^\"]+)\"", tag)
        if not include or not version or not include.group(1).startswith("OpenTelemetry"):
            continue
        parts = re.match(r"(\d+)\.(\d+)", version.group(1))
        if parts and (int(parts.group(1)), int(parts.group(2))) >= (1, 21):
            findings.append((path, line_of(text, m.start()), "OBS008", "warning",
                             f"{include.group(1)} {version.group(1)}: OpenTelemetry 1.21+ depends on System.Diagnostics.DiagnosticSource 11.0.0 on net10.0; use 1.20.x."))


def collect(paths: list[str]) -> list[Path]:
    files = []
    for arg in paths:
        root = Path(arg)
        if root.is_file():
            files.append(root)
            continue
        for path in root.rglob("*"):
            if path.suffix in {".cs", ".csproj", ".props", ".targets"} and not (set(path.parts) & SKIP_DIRS):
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
            audit_project(path, raw, findings)

    reported = []
    for path, line, rule, severity, message in dict.fromkeys(findings):
        lines = path.read_text(encoding="utf-8", errors="ignore").splitlines()
        marker = f"audit-observability: ignore {rule}"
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
