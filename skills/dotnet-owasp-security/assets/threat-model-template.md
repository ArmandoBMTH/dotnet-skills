# Threat model: <feature or system>

**Date**: <yyyy-mm-dd> · **Target ASVS level**: <L1 | L2 | L3> · **Owner**: <role>

## 1. What we are building
- Short description and data flow diagram (actors, processes, data stores, flows).
- Data handled and its classification: <public | internal | confidential | personal | secret>.

## 2. Trust boundaries
| Boundary | From → to | What crosses it | Control at the boundary |
|---|---|---|---|
| Internet → API | Client → ASP.NET Core | JSON, tokens | TLS, authentication, validation, limits |
| API → database | App → SQL Server/PostgreSQL | Queries | Parameters, least-privilege user, RLS |
| API → external service | App → third party | Outbound requests | Allowlist, SSRF protection, timeout |

## 3. Threats (STRIDE)
| # | Element | STRIDE | Threat | OWASP / CWE | Likelihood | Impact | Mitigation | Status |
|---|---|---|---|---|---|---|---|---|
| 1 | Endpoint `GET /orders/{id}` | Elevation of privilege | Read another user's orders by changing the id | A01 / API1 / CWE-639 | High | High | Resource-based authorization + owner filter | Pending |
| 2 | | | | | | | | |

STRIDE: **S**poofing, **T**ampering, **R**epudiation,
**I**nformation disclosure, **D**enial of service, **E**levation of
privilege.

## 4. Abuse cases
- As an attacker, I want to <malicious action> in order to <goal>. Control that prevents it: <control>.

## 5. Accepted risks
| Risk | Reason | Accepted by | Review date |
|---|---|---|---|

## 6. Verification
- [ ] Every mitigation has a test (unit, integration or DAST)
- [ ] `security-scan.sh` with no high findings
- [ ] Reviewed against the ASVS checklist for the target level
