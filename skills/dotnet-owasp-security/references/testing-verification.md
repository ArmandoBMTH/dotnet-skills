# Security testing and verification

## Contents
- [Static analysis (SAST)](#static-analysis-sast)
- [The skill's scanner](#the-skills-scanner)
- [Automated security tests](#automated-security-tests)
- [Dynamic analysis (DAST)](#dynamic-analysis-dast)
- [Manual review with ASVS](#manual-review-with-asvs)

## Static analysis (SAST)

Analyzers included in the SDK (no extra packages). With `AnalysisModeSecurity=All`, these
rules fired when building insecure code on .NET 10 (verified):

| Rule | Detects | OWASP |
|---|---|---|
| CA2100 | SQL built from strings in `SqlCommand` | A05 |
| **EF1003** (EF Core) | Concatenation in `FromSqlRaw` / `ExecuteSqlRaw` | A05 |
| CA2300 / CA2301 | `BinaryFormatter` | A08 |
| CA2326 / CA2327 | `TypeNameHandling` other than `None` (Newtonsoft.Json) | A08 |
| CA5350 | SHA-1 | A04 |
| CA5351 | MD5, DES | A04 |
| CA5364 | Obsolete TLS protocols pinned in code | A04 |
| CA5379 | PBKDF2 with SHA-1 | A04 |
| CA5387 | PBKDF2 with fewer than 100,000 iterations | A04 |
| CA5394 | `Random` for security | A04 |
| SYSLIB0011 (error) | Use of `BinaryFormatter` | A08 |

**Not detected** by the analyzers in that test (covered by `security-scan.sh`): ECB-mode
encryption, `DtdProcessing.Parse`, certificate validation disabled with a lambda and
`Process.Start` with concatenated arguments. The data-flow rules (CA3001–CA3012) only
track data from recognized web sources.

`SecurityCodeScan` is LGPL-licensed: it does not meet the permissive-license policy.

## The skill's scanner

```bash
bash ${CLAUDE_SKILL_DIR}/scripts/security-scan.sh <repo-or-project-path>                      # Everything.
bash ${CLAUDE_SKILL_DIR}/scripts/security-scan.sh <path> --patterns-only                      # Quick.
bash ${CLAUDE_SKILL_DIR}/scripts/security-scan.sh <path> --min-severity high                  # For CI.
```

Three stages: (1) insecure patterns in `.cs`, `.cshtml`, `.razor`, `.json`, `.config` files with
OWASP category and CWE; (2) a build with the security analyzers; (3) vulnerable
packages (direct and transitive). It exits with code 1 if there are high or critical findings.

## Automated security tests

With `WebApplicationFactory` (`Microsoft.AspNetCore.Mvc.Testing`, MIT), test the controls like
any other requirement:

```csharp
public static class SecurityAssertions
{
    public static async Task<IReadOnlyList<string>> CheckBaselineAsync(
        HttpClient client, string anonymousPath, string protectedPath, CancellationToken cancellationToken)
    {
        var failures = new List<string>();

        using HttpResponseMessage publicResponse = await client.GetAsync(anonymousPath, cancellationToken);
        foreach (string header in new[] { "X-Content-Type-Options", "X-Frame-Options", "Content-Security-Policy", "Referrer-Policy" })
        {
            if (!publicResponse.Headers.Contains(header))
            {
                failures.Add($"Missing header {header}");
            }
        }

        if (publicResponse.Headers.Contains("Server"))
        {
            failures.Add("The Server header is exposed");
        }

        using HttpResponseMessage protectedResponse = await client.GetAsync(protectedPath, cancellationToken);
        if (protectedResponse.StatusCode != HttpStatusCode.Unauthorized)
        {
            failures.Add($"{protectedPath} responded with status code {(int)protectedResponse.StatusCode} without authentication");
        }

        return failures;
    }
}
```

Cases every API should test:

- Every endpoint without credentials → 401 (except the declared anonymous ones).
- User A requesting B's resource → 404/403 (BOLA).
- A regular user on administrative endpoints → 403.
- JSON with unknown or duplicate properties → 400.
- A body larger than the limit → 413; too many requests → 429.
- Errors → Problem Details without stack traces or internal messages.
- Paths with `../` and files with a disallowed extension or signature → rejected.

## Dynamic analysis (DAST)

- **ZAP** (Apache-2.0) against a test environment: a baseline scan on every deployment and a scheduled
  full scan; for APIs, feed it the OpenAPI document.
- Never against production without explicit authorization.

## Manual review with ASVS

For every new feature or relevant change, go through the
[../assets/security-review-checklist.md](../assets/security-review-checklist.md) checklist for the target
level and record the evidence (test, configuration or justification).
