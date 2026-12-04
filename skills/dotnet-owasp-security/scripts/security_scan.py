"""Insecure pattern scanner for .NET code (C#, Razor, configuration).

Usage:
    python3 -I security_scan.py <path> [--min-severity low|medium|high|critical] [--json] [--exclude folder ...]

Complements the Roslyn analyzers: detects patterns they do not cover (ECB mode,
DTD in XML, unvalidated certificates, concatenated commands, unvalidated JWT, open CORS,
secrets in configuration, swallowed exceptions, regex without a timeout, etc.).
Each finding includes the OWASP Top 10:2025 category and the CWE. It is heuristic: review every finding.
Suppress one reviewed finding with a comment "security-scan: ignore SECnnn" and the reason, on the same line or the
line above.
Exit code: 0 with no high/critical findings, 1 if there are any, 2 on incorrect usage.
"""
import json
import os
import re
import sys
from dataclasses import dataclass

SEVERITIES = ["low", "medium", "high", "critical"]
SKIP_DIRS = {"bin", "obj", ".git", "node_modules", ".vs", ".idea", "TestResults", "packages"}
EXTENSIONS = (".cs", ".cshtml", ".razor", ".json", ".config", ".xml", ".csproj", ".props")


@dataclass
class Rule:
    rule_id: str
    severity: str
    owasp: str
    cwe: str
    pattern: str
    message: str
    fix: str
    files: tuple = (".cs",)
    unless: str | None = None          # Do not report if the line also matches this.


RULES = [
    Rule("SEC001", "high", "A05", "CWE-89", r"\b(FromSqlRaw|ExecuteSqlRaw|ExecuteSqlRawAsync|SqlQueryRaw)\s*(<[^>]*>)?\s*\(\s*(\$@?\"|@?\$\"|[^,)]*\+)",
         "Raw SQL with interpolation or concatenation", "Use interpolated FromSql/ExecuteSql (they parameterize) or positional parameters"),
    Rule("SEC002", "high", "A05", "CWE-89", r"new\s+(Sql|Npgsql)Command\s*\(\s*(\$@?\"|@?\$\"|[^,)]*\+)",
         "SQL command built from strings", "Use parameters (command.Parameters)"),
    Rule("SEC003", "critical", "A08", "CWE-502", r"\b(BinaryFormatter|SoapFormatter|NetDataContractSerializer|LosFormatter|ObjectStateFormatter)\b",
         "Insecure serializer", "Use System.Text.Json into your own types"),
    Rule("SEC004", "high", "A08", "CWE-502", r"TypeNameHandling\.(All|Auto|Objects|Arrays)",
         "Newtonsoft.Json with insecure TypeNameHandling", "TypeNameHandling.None or polymorphism with a closed list"),
    Rule("SEC005", "medium", "A04", "CWE-327", r"\b(MD5|SHA1)\.(Create|HashData)\b|new\s+(MD5CryptoServiceProvider|SHA1Managed)\b",
         "Weak hash (MD5/SHA-1)", "SHA-256 or stronger; for passwords, PBKDF2/Argon2id"),
    Rule("SEC006", "high", "A04", "CWE-327", r"\b(DES|TripleDES|RC2)\.Create\b|CipherMode\.ECB|\.EncryptEcb\(|\.DecryptEcb\(",
         "Obsolete cipher or ECB mode", "AES-GCM (AesGcm) with a random nonce"),
    Rule("SEC007", "low", "A04", "CWE-338", r"new\s+Random\s*\(|Random\.Shared",
         "Non-cryptographic generator", "RandomNumberGenerator for tokens, keys and codes"),
    Rule("SEC008", "high", "A04", "CWE-295", r"ServerCertificateCustomValidationCallback\s*=\s*\([^)]*\)\s*=>\s*true|DangerousAcceptAnyServerCertificateValidator|RemoteCertificateValidationCallback\s*=\s*\([^)]*\)\s*=>\s*true",
         "TLS certificate validation disabled", "Do not accept any certificate; configure the correct CA"),
    Rule("SEC009", "high", "A05", "CWE-611", r"DtdProcessing\s*=\s*DtdProcessing\.Parse|XmlResolver\s*=\s*new\s+XmlUrlResolver",
         "XML with DTD/external resolution (XXE)", "DtdProcessing.Prohibit and XmlResolver = null"),
    Rule("SEC010", "high", "A05", "CWE-78", r"Process\.Start\s*\([^)]*(\+|\$\")|Arguments\s*=\s*(\$\"|[^;]*\+)",
         "System command with concatenated arguments", "ProcessStartInfo.ArgumentList without a shell"),
    Rule("SEC011", "medium", "A05", "CWE-79", r"Html\.Raw\s*\(|new\s+HtmlString\s*\(|\(MarkupString\)|new\s+MarkupString\s*\(",
         "Unencoded HTML output", "Let Razor encode; sanitize user HTML", (".cs", ".cshtml", ".razor")),
    Rule("SEC012", "low", "A01", "CWE-862", r"\[AllowAnonymous\]|\.AllowAnonymous\(\)",
         "Anonymous endpoint (check that it is intentional)", "Keep the fallback policy and document every exception",
         # Health probes are anonymous on purpose: the orchestrator calls them without a token (dotnet-resilience).
         unless=r"MapHealthChecks\("),
    Rule("SEC013", "medium", "A01", "CWE-352", r"\[IgnoreAntiforgeryToken|\.DisableAntiforgery\(\)",
         "CSRF protection disabled", "Only if the endpoint does not use cookies; document why"),
    Rule("SEC014", "medium", "A02", "CWE-942", r"\.AllowAnyOrigin\(\)",
         "CORS open to any origin", "WithOrigins(...) with explicit origins"),
    Rule("SEC015", "medium", "A09", "CWE-532", r"\.EnableSensitiveDataLogging\(\s*(true)?\s*\)",
         "EF Core logs parameter values", "Only in development (environment condition)"),
    Rule("SEC016", "medium", "A02", "CWE-295", r"TrustServerCertificate\s*=\s*(True|true)",
         "Database server certificate not validated", "Only in local development; on servers, a valid certificate", (".cs", ".json", ".config")),
    Rule("SEC017", "high", "A04", "CWE-798", r"(?i)(password|pwd)\s*=\s*(?!\s*[\"']?\s*[<{$])[^;\"'\s]{4,}",
         "Plain-text password in a connection string or configuration", "Secrets in user-secrets / a vault / environment variables", (".cs", ".json", ".config")),
    Rule("SEC018", "high", "A04", "CWE-798", r"-----BEGIN (RSA |EC |OPENSSH |ENCRYPTED )?PRIVATE KEY-----",
         "Private key in the repository", "Move it to a key vault and rotate it", EXTENSIONS),
    Rule("SEC019", "medium", "A04", "CWE-798", r"(?i)\"(api[_-]?key|client[_-]?secret|secret|token|access[_-]?key)\"\s*:\s*\"[^\"<{$]{12,}\"",
         "Possible secret in a configuration file", "Secrets outside appsettings*.json", (".json",)),
    Rule("SEC020", "low", "A02", "CWE-16", r"\"AllowedHosts\"\s*:\s*\"\*\"",
         "Open host filtering", "List of real hosts in production", (".json",)),
    Rule("SEC021", "medium", "A02", "CWE-209", r"UseDeveloperExceptionPage\s*\(",
         "Developer exception page", "Only inside IsDevelopment(); production uses UseExceptionHandler"),
    Rule("SEC022", "low", "A01", "CWE-639", r"\.IgnoreQueryFilters\(\s*\)",
         "ALL filters are removed (tenant included)", "EF 10: IgnoreQueryFilters([\"FilterName\"]) for only the one needed"),
    Rule("SEC023", "low", "A10", "CWE-1333", r"new\s+Regex\s*\(|Regex\.(IsMatch|Match|Matches|Replace|Split)\s*\(",
         "Regex without a timeout (ReDoS)", "Use matchTimeout, RegexOptions.NonBacktracking or [GeneratedRegex(..., matchTimeoutMilliseconds:)]",
         unless=r"TimeSpan|NonBacktracking|matchTimeout"),
    Rule("SEC024", "medium", "A10", "CWE-390", r"catch\s*(\([^)]*\))?\s*\{\s*\}",
         "Swallowed exception", "Handle the expected exception or let it propagate; log and fail closed"),
    Rule("SEC025", "high", "A07", "CWE-347", r"(ValidateIssuer|ValidateAudience|ValidateLifetime|ValidateIssuerSigningKey|RequireSignedTokens|RequireHttpsMetadata)\s*=\s*false",
         "Token validation disabled", "Validate issuer, audience, lifetime and signature"),
    Rule("SEC026", "medium", "A07", "CWE-614", r"CookieSecurePolicy\.(None|SameAsRequest)|HttpOnly\s*=\s*false",
         "Cookie without Secure/HttpOnly", "HttpOnly = true and SecurePolicy = Always"),
    Rule("SEC027", "high", "A04", "CWE-326", r"SslProtocols\.(Tls|Tls11|Ssl2|Ssl3)\b|SecurityProtocolType\.(Tls|Tls11|Ssl3)\b",
         "Obsolete TLS protocol pinned in code", "Do not pin protocols; let the OS use TLS 1.2/1.3"),
    Rule("SEC028", "medium", "A08", "CWE-470", r"Assembly\.(Load|LoadFrom|LoadFile)\s*\(|Activator\.CreateInstance\s*\(\s*Type\.GetType\s*\(",
         "Dynamic loading of types/assemblies", "Closed list of allowed types"),
    Rule("SEC029", "low", "A01", "CWE-601", r"\bRedirect\s*\(\s*[a-zA-Z_]",
         "Redirect with a variable value (possible open redirect)", "LocalRedirect / IsLocalUrl or an allowlist"),
    Rule("SEC030", "low", "A04", "CWE-787", r"\bunsafe\b|\bstackalloc\b",
         "Unsafe code or stackalloc (check lengths)", "Avoid it or bound lengths that come from external data"),
]

FILE_RULES = [
    ("SEC031", "high", "A02", "CWE-942", re.compile(r"\.AllowAnyOrigin\(\)"), re.compile(r"\.AllowCredentials\(\)"),
     "CORS with any origin and credentials in the same file", "Explicit origins when there are credentials"),
]


def iter_files(root, excludes):
    if os.path.isfile(root):
        yield root
        return
    for current, dirs, files in os.walk(root):
        dirs[:] = [d for d in dirs if d not in SKIP_DIRS and d not in excludes]
        for name in files:
            if name.endswith(EXTENSIONS):
                yield os.path.join(current, name)


PRAGMA_RE = re.compile(r"#pragma\s+warning\s+(disable|restore)\s+(.*)")


def scan(root, excludes):
    findings = []
    compiled = [(r, re.compile(r.pattern), re.compile(r.unless) if r.unless else None) for r in RULES]
    for path in iter_files(root, excludes):
        try:
            text = open(path, encoding="utf-8-sig", errors="replace").read()
        except OSError:
            continue
        rel = os.path.relpath(path, root) if os.path.isdir(root) else path
        # Analyzer warnings disabled with #pragma in the current region: a justified CA5394 suppression (randomness
        # that is not security related, such as a benchmark seed) also silences SEC007.
        disabled = set()
        lines = text.splitlines()
        for number, line in enumerate(lines, start=1):
            stripped = line.strip()
            pragma = PRAGMA_RE.match(stripped)
            if pragma:
                codes = set(re.findall(r"[A-Z]+\d+", pragma.group(2).split("//")[0]))
                disabled = disabled | codes if pragma.group(1) == "disable" else disabled - codes
                continue
            if stripped.startswith(("//", "*", "/*", "<!--")):
                continue
            for rule, regex, unless in compiled:
                if not path.endswith(rule.files):
                    continue
                if rule.rule_id == "SEC007" and "CA5394" in disabled:
                    continue
                marker = f"security-scan: ignore {rule.rule_id}"
                if marker in line or (number > 1 and marker in lines[number - 2]):
                    continue
                if regex.search(line) and not (unless and unless.search(line)):
                    findings.append({"file": rel, "line": number, "rule": rule.rule_id, "severity": rule.severity,
                                     "owasp": rule.owasp, "cwe": rule.cwe, "message": rule.message,
                                     "fix": rule.fix, "code": stripped[:160]})
        if path.endswith(".cs"):
            for rule_id, severity, owasp, cwe, first, second, message, fix in FILE_RULES:
                if first.search(text) and second.search(text):
                    findings.append({"file": rel, "line": 0, "rule": rule_id, "severity": severity, "owasp": owasp,
                                     "cwe": cwe, "message": message, "fix": fix, "code": ""})
    return findings


def main():
    args = sys.argv[1:]
    if not args or args[0].startswith("-"):
        print(__doc__)
        return 2
    root = args[0]
    min_severity = "low"
    excludes = set()
    if "--min-severity" in args:
        min_severity = args[args.index("--min-severity") + 1]
        if min_severity not in SEVERITIES:
            print(f"Invalid severity: {min_severity}")
            return 2
    if "--exclude" in args:
        i = args.index("--exclude") + 1
        while i < len(args) and not args[i].startswith("--"):
            excludes.add(args[i])
            i += 1

    findings = [f for f in scan(root, excludes) if SEVERITIES.index(f["severity"]) >= SEVERITIES.index(min_severity)]
    findings.sort(key=lambda f: (-SEVERITIES.index(f["severity"]), f["file"], f["line"]))

    if "--json" in args:
        print(json.dumps(findings, ensure_ascii=False, indent=2))
    else:
        for f in findings:
            location = f"{f['file']}:{f['line']}" if f["line"] else f["file"]
            print(f"[{f['severity'].upper():8}] {f['rule']} {f['owasp']} {f['cwe']:9} {location}")
            print(f"           {f['message']}. Fix: {f['fix']}")
            if f["code"]:
                print(f"           > {f['code']}")
        counts = {s: sum(1 for f in findings if f["severity"] == s) for s in SEVERITIES}
        print(f"\nFindings: critical {counts['critical']}, high {counts['high']}, medium {counts['medium']}, low {counts['low']}")
    return 1 if any(f["severity"] in ("high", "critical") for f in findings) else 0


if __name__ == "__main__":
    sys.exit(main())
