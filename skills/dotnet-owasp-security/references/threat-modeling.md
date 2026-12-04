# Threat modeling (OWASP A06 Insecure Design)

Design flaws are not fixed with secure code: they are avoided by thinking like an attacker before
implementing. Template: [../assets/threat-model-template.md](../assets/threat-model-template.md).

## Contents
- [When to do it](#when-to-do-it)
- [The four questions](#the-four-questions)
- [STRIDE applied to .NET](#stride-applied-to-net)
- [Business logic abuse cases](#business-logic-abuse-cases)
- [Security requirements from design](#security-requirements-from-design)

## When to do it

- New functionality that handles authentication, payments, personal data, files, external
  integrations or permissions.
- Changes to trust boundaries (a new external service, a new public API, multi-tenancy).
- Before exposing something to the Internet for the first time.

## The four questions

1. **What are we building?** Data flow diagram with actors, processes, data stores and
   trust boundaries.
2. **What can go wrong?** STRIDE per element and abuse cases.
3. **What are we going to do about it?** Documented mitigation, transfer or acceptance.
4. **Did we do a good job?** Every mitigation with its test and ASVS verification.

## STRIDE applied to .NET

| Threat | Property violated | Examples | Typical controls |
|---|---|---|---|
| **S**poofing | Authentication | Session theft, forged token, *credential stuffing* | Identity/OIDC, validated JWT, MFA/passkeys, login limits |
| **T**ampering | Integrity | Changing the price on the client, *mass assignment*, altering messages | Input DTOs, server-calculated prices, HMAC/signatures, optimistic concurrency |
| **R**epudiation | Non-repudiation | "I didn't make that transfer" | Immutable audit with user, time and trace |
| **I**nformation disclosure | Confidentiality | BOLA, errors with details, logs with personal data | Resource-based authorization, generic Problem Details, redaction, encryption |
| **D**enial of service | Availability | Huge bodies, ReDoS, unbounded queries | Kestrel limits, rate limiter, pagination, timeouts, regex with a maximum time |
| **E**levation of privilege | Authorization | A regular user invokes an administrative endpoint | Fallback policy, per-function policies, least privilege in the database |

## Business logic abuse cases

Write "misuse" stories alongside the user stories:

| Abuse case | Design control |
|---|---|
| Applying the same coupon 100 times in parallel | Unique constraint + transaction, optimistic concurrency |
| Changing the quantity to a negative number to get a refund | Range validation + `CHECK` in the database |
| Skipping the payment step by calling "confirm" directly | State machine (State pattern) with allowed transitions |
| Enumerating resources by changing sequential ids | Unguessable identifiers + resource-based authorization |
| Automating mass account creation | Per-flow limits, email verification, abuse detection |
| Retrying a charge until it goes through | Idempotency key |

## Security requirements from design

- Choose the target ASVS level (L2 by default) and turn it into acceptance criteria.
- Classify the data (public, internal, confidential, personal, secret) and decide on encryption,
  retention and who has access.
- Define the trust boundaries and validate at each one.
- Design to fail closed and for least privilege from the start; adding them later is
  more expensive.
