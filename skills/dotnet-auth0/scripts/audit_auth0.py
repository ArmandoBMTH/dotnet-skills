"""Heuristic audit of API authentication and authorization code (C#, configuration, Auth0 Actions and Next.js).

Usage: audit_auth0.py <path>... [--strict]
Rules AUTH001-AUTH012 are described in the dotnet-auth0 skill (references/security.md). A finding can be suppressed
with a comment "audit-auth0: ignore AUTHnnn" on the same line or the line above.
Exit code: 0, or 1 with --strict when there are errors or warnings; 2 on incorrect usage or a missing path.
"""
import re
import sys
from pathlib import Path

SKIP_DIRS = {"bin", "obj", "node_modules", ".git", ".vs", ".next", "dist", "build"}
TEST_FOLDER = re.compile(r"(^|[._-])tests?($|[._-])", re.I)
CODE_SUFFIXES = {".cs", ".js", ".mjs", ".cjs", ".ts", ".tsx", ".jsx"}
CONFIG_SUFFIXES = {".json"}

JWT_LITERAL = re.compile(r"eyJ[A-Za-z0-9_-]{8,}\.eyJ[A-Za-z0-9_-]{8,}\.[A-Za-z0-9_-]{8,}")
PLACEHOLDER = re.compile(r"^$|^<.*>$|^\$\{.*\}$|^\{.*\}$|YOUR_|_HERE|CHANGE|REPLACE|PLACEHOLDER|example|xxx", re.I)


_AUTH0_PROJECTS: dict[Path, bool] = {}


def uses_auth0(path: Path, raw: str) -> bool:
    """True when the file's code (comments excluded) or its project (nearest folder with a .csproj: the project file and
    appsettings) mentions Auth0.

    A plain "roles" claim is right for other identity providers (the generic JWT setup of dotnet-owasp-security), so
    AUTH004 applies only to Auth0 code.
    """
    if re.search(r"auth0", raw, re.I):
        return True
    folder = path.parent
    while True:
        projects = list(folder.glob("*.csproj"))
        if projects or folder.parent == folder:
            break
        folder = folder.parent
    if folder not in _AUTH0_PROJECTS:
        candidates = projects + list(folder.glob("appsettings*.json"))
        _AUTH0_PROJECTS[folder] = bool(projects) and any(
            re.search(r"auth0", candidate.read_text(encoding="utf-8", errors="replace"), re.I) for candidate in candidates)
    return _AUTH0_PROJECTS[folder]


def is_test_file(path: Path, root: Path) -> bool:
    try:
        parts = path.relative_to(root).parts
    except ValueError:
        parts = path.parts
    return (any(TEST_FOLDER.search(part) for part in parts[:-1])
            or re.search(r"(Tests?|\.test|\.spec)$", path.stem) is not None)


def balanced_call(text: str, open_index: int) -> str:
    """Returns the text between the parenthesis at open_index and its matching closing parenthesis."""
    depth = 0
    for index in range(open_index, len(text)):
        if text[index] == "(":
            depth += 1
        elif text[index] == ")":
            depth -= 1
            if depth == 0:
                return text[open_index + 1:index]
    return text[open_index + 1:]


def strip_comments(text: str) -> str:
    text = re.sub(r"/\*.*?\*/", lambda m: re.sub(r"[^\n]", " ", m.group(0)), text, flags=re.S)
    return re.sub(r"(?<![:\"'\\])//[^\n]*", "", text)


def line_of(text: str, index: int) -> int:
    return text.count("\n", 0, index) + 1


def audit_code(path: Path, root: Path, raw: str, findings: list):
    text = strip_comments(raw)
    test = is_test_file(path, root)
    csharp = path.suffix == ".cs"

    def add(index: int, rule: str, severity: str, message: str):
        findings.append((path, line_of(text, index), rule, severity, message))

    if csharp:
        for m in re.finditer(r"\b(ValidateIssuer|ValidateAudience|ValidateLifetime|ValidateIssuerSigningKey|"
                             r"RequireSignedTokens|RequireExpirationTime|RequireHttpsMetadata)\s*=\s*false\b", text):
            add(m.start(), "AUTH001", "error", f"{m.group(1)} = false disables token validation; keep the SDK's validation.")
        for m in re.finditer(r"\b(SignatureValidator|IssuerSigningKeyValidator|IssuerValidator|AudienceValidator|LifetimeValidator|TokenReplayValidator)\s*=", text):
            add(m.start(), "AUTH001", "error", f"{m.group(1)} replaces the built-in check; a delegate that returns true accepts any token.")
        for m in re.finditer(r"\bValidAlgorithms\s*=[^;]*\b(?:HS|none)\w*", text, re.I):
            add(m.start(), "AUTH001", "error", "Symmetric or 'none' algorithm accepted: Auth0 access tokens for APIs are RS256; accept only RS256.")
        for m in re.finditer(r"\bMapInboundClaims\s*=\s*true\b|\bDefaultMapInboundClaims\s*=\s*true\b", text):
            add(m.start(), "AUTH012", "warning", "Inbound claim mapping on: sub, roles and permissions are renamed and the kit's claim types stop matching.")
        if not test:
            for m in re.finditer(r"\.(ReadJwtToken|ReadJsonWebToken|ReadToken)\s*\(|\b(?:Convert\.FromBase64String|Base64UrlEncoder\.Decode(?:Bytes)?|WebEncoders\.Base64UrlDecode)\s*\([^)]*[Tt]oken", text):
                add(m.start(), "AUTH002", "error", "Token read without validation: claims of an unvalidated token are attacker-controlled; use the authenticated principal.")
        for m in re.finditer(r"\b(?:RequireClaim|HasClaim|FindFirst|FindFirstValue|FindAll)\s*\(\s*\"scope\"|\b(?:RequireClaim|HasClaim)\s*\(\s*Auth0ClaimTypes\.Scope\b|\.Type\s*==\s*\"scope\"", text):
            context = text[max(0, text.rfind("class ", 0, m.start())):m.start()]
            if "MachineScope" in context:
                continue  # The kit's machine scope requirement.
            add(m.start(), "AUTH003", "warning", "Authorization from the scope claim: with RBAC it is what the application requested; require permissions (machines: RequireMachineScope).")
        for m in re.finditer(r"(?:RoleClaimType\s*=\s*|(?:RequireClaim|HasClaim|FindFirst|FindFirstValue|FindAll)\s*\(\s*|\.Type\s*==\s*)\"roles\"", text if uses_auth0(path, text) else ""):
            add(m.start(), "AUTH004", "error", "Plain \"roles\" claim: Auth0 reserves it and drops it from access tokens; use the namespaced roles claim.")
        for m in re.finditer(r"Query\s*\[\s*\"access_token\"\s*\]|Query\.TryGetValue\s*\(\s*\"access_token\"|\"[^\"\n]*[?&]access_token=", text):
            add(m.start(), "AUTH005", "error", "Access token in a URL or read from the query string: URLs end up in logs, history and Referer headers; use the Authorization header.")
        for m in re.finditer(r"\bClockSkew\s*=\s*TimeSpan\.From(Minutes|Hours|Days|Seconds)\s*\(\s*(\d+(?:\.\d+)?)", text):
            unit, amount = m.group(1), float(m.group(2))
            seconds = amount * {"Seconds": 1, "Minutes": 60, "Hours": 3600, "Days": 86400}[unit]
            if seconds > 60:
                add(m.start(), "AUTH006", "warning", f"ClockSkew of {m.group(2)} {unit.lower()}: expired tokens stay valid that long; 30 seconds is enough.")
        for m in re.finditer(r"\bClockSkew\s*=\s*TimeSpan\.MaxValue", text):
            add(m.start(), "AUTH006", "warning", "ClockSkew = TimeSpan.MaxValue: expired tokens never expire; 30 seconds is enough.")
        for m in re.finditer(r"\bClockSkew\s*=\s*new\s+TimeSpan\s*\(\s*(\d+)\s*,\s*(\d+)\s*,\s*(\d+)\s*\)", text):
            if int(m.group(1)) * 3600 + int(m.group(2)) * 60 + int(m.group(3)) > 60:
                add(m.start(), "AUTH006", "warning", "ClockSkew over 1 minute: expired tokens stay valid that long; 30 seconds is enough.")
        for m in re.finditer(r"\bClientSecret\s*=\s*\"([^\"]*)\"", text):
            if not PLACEHOLDER.search(m.group(1)) and not test:
                add(m.start(), "AUTH007", "error", "Hard-coded client secret: read it from configuration backed by a secret store.")
        if re.search(r"\bManagementApiClient\b|/api/v2/", text) and re.search(
                r"\.Map(?:Get|Post|Put|Patch|Delete|Methods)?\s*\(|:\s*(?:Controller|ControllerBase)\b|InvokeAsync\s*\(\s*HttpContext|IAuthorizationHandler|IClaimsTransformation", text):
            m = re.search(r"\bManagementApiClient\b|/api/v2/", text)
            add(m.start(), "AUTH008", "warning", "Auth0 Management API used in request handling: it is rate-limited; put roles and metadata in the token or your database.")
        for m in re.finditer(r"\b(?:Authority|Domain|MetadataAddress)\s*=\s*\$?@?\"http://", text):
            add(m.start(), "AUTH009", "error", "Auth0 authority over http: keys and metadata must come over https.")
        if not test:
            for m in re.finditer(r"\.IsInRole\s*\(|\bHasClaim\s*\([^)]*roles", text):
                add(m.start(), "AUTH010", "warning", "Role check inside code: require a permission on the endpoint (RequirePermission) so roles can change without code changes.")
            for m in re.finditer(r"\[Authorize\s*\(\s*Roles\s*=", text):
                add(m.start(), "AUTH010", "info", "[Authorize(Roles = ...)]: prefer permissions; keep role checks for administration only.")
    else:
        for m in re.finditer(r"setCustomClaim\s*\(\s*['\"`]roles['\"`]", text):
            add(m.start(), "AUTH004", "error", "Plain \"roles\" claim in an Action: Auth0 drops it from access tokens; use a namespaced claim.")
        for m in re.finditer(r"[?&]access_token=", text):
            add(m.start(), "AUTH005", "error", "Access token in a URL: send it in the Authorization header.")
        for m in re.finditer(r"\bclientSecret\s*:\s*['\"]([^'\"]+)['\"]", text):
            if not PLACEHOLDER.search(m.group(1)) and not test:
                add(m.start(), "AUTH007", "error", "Hard-coded client secret: read it from the server environment.")
        for m in re.finditer(r"\bNEXT_PUBLIC_\w*(?:SECRET|TOKEN)\w*", text):
            add(m.start(), "AUTH007", "error", "Secret or token in a NEXT_PUBLIC_ variable: it is shipped to the browser.")
        for m in re.finditer(r"\bnew\s+Auth0Client\s*\(", text):
            body = balanced_call(text, m.end() - 1)
            if not re.search(r"enableAccessTokenEndpoint\s*:\s*false", body):
                add(m.start(), "AUTH011", "warning", "Auth0Client without enableAccessTokenEndpoint: false: /auth/access-token exposes the access token to the browser (default true).")
        if re.search(r"^\s*['\"]use client['\"]", text, re.M):
            for m in re.finditer(r"\bgetAccessToken\s*\(", text):
                add(m.start(), "AUTH011", "warning", "getAccessToken in a client component: the token reaches the browser; call the API from a route handler or server action.")

    if not test:
        for m in JWT_LITERAL.finditer(text):
            add(m.start(), "AUTH007", "error", "JWT literal in source: tokens are credentials; generate test tokens at run time.")


def audit_config(path: Path, raw: str, findings: list):
    for m in re.finditer(r"\"(?:ClientSecret|client_secret)\"\s*:\s*\"([^\"]*)\"", raw):
        if not PLACEHOLDER.search(m.group(1)):
            findings.append((path, line_of(raw, m.start()), "AUTH007", "error", "Client secret in a configuration file: use user secrets, environment variables or a secret store."))
    for m in re.finditer(r"\"(?:Authority|Domain|MetadataAddress)\"\s*:\s*\"http://", raw):
        findings.append((path, line_of(raw, m.start()), "AUTH009", "error", "Auth0 authority over http: keys and metadata must come over https."))
    for m in JWT_LITERAL.finditer(raw):
        findings.append((path, line_of(raw, m.start()), "AUTH007", "error", "JWT in a configuration file: tokens are credentials."))


def audit_env(path: Path, raw: str, findings: list):
    for m in re.finditer(r"^\s*(?:export\s+)?(NEXT_PUBLIC_\w*(?:SECRET|TOKEN)\w*)\s*=", raw, re.M):
        findings.append((path, line_of(raw, m.start(1)), "AUTH007", "error", "Secret or token in a NEXT_PUBLIC_ variable: it is shipped to the browser."))


def is_env_file(path: Path) -> bool:
    return path.name == ".env" or path.name.startswith(".env.")


def collect(paths: list[str]) -> list[Path]:
    files = []
    for arg in paths:
        root = Path(arg)
        if root.is_file():
            files.append(root)
            continue
        for path in root.rglob("*"):
            if is_env_file(path) and path.is_file() and not (set(path.parts) & SKIP_DIRS):
                files.append(path)
                continue
            if path.is_file() and path.suffix in CODE_SUFFIXES | CONFIG_SUFFIXES and not (set(path.parts) & SKIP_DIRS):
                if path.suffix == ".json" and not path.name.startswith("appsettings"):
                    continue
                files.append(path)
    return sorted(set(files))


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
    findings: list = []
    files = []
    for target in targets:
        root = Path(target) if Path(target).is_dir() else Path(target).parent
        for path in collect([target]):
            files.append(path)
            raw = path.read_text(encoding="utf-8", errors="ignore")
            if is_env_file(path):
                audit_env(path, raw, findings)
            elif path.suffix in CONFIG_SUFFIXES:
                audit_config(path, raw, findings)
            else:
                audit_code(path, root, raw, findings)
    if not files:
        print("No C#, appsettings*.json, .env, JavaScript or TypeScript files found.")
        return 0

    reported = []
    for path, line, rule, severity, message in dict.fromkeys(findings):
        lines = path.read_text(encoding="utf-8", errors="ignore").splitlines()
        marker = f"audit-auth0: ignore {rule}"
        if line <= len(lines) and (marker in lines[line - 1] or (line >= 2 and marker in lines[line - 2])):
            continue
        reported.append((path, line, rule, severity, message))

    for path, line, rule, severity, message in sorted(reported, key=lambda f: (str(f[0]), f[1])):
        print(f"{path}:{line}: {rule} [{severity}] {message}")
    errors = sum(1 for f in reported if f[3] == "error")
    warnings = sum(1 for f in reported if f[3] == "warning")
    infos = len(reported) - errors - warnings
    print(f"\n{len(files)} files analyzed, {errors} error(s), {warnings} warning(s), {infos} info finding(s). Heuristics: confirm each one.")
    return 1 if strict and (errors or warnings) else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
