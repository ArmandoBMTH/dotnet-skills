---
name: csharp-design-patterns
description: Selects and implements the right design patterns in C# 14 / .NET 10 (creational, structural, behavioral, data access, CQRS and application patterns such as Repository, Unit of Work, Specification, CQRS, Factory, Builder, Strategy, Decorator, Adapter, Facade, Observer, State, Chain of Responsibility, Result, Options, Outbox) and states clearly when to use and when not to use each one. Use whenever starting, designing or implementing a new feature, use case, endpoint, service, integration or background process, when refactoring code with growing conditionals or duplication, or when the user names any design pattern. Enforces a free, permissive-license-only dependency policy (MIT, Apache-2.0, BSD) and checks NuGet licenses before adding or updating packages.
when_to_use: Trigger on "new feature", "implement", "new endpoint", "new service", "use case", "integration with", "refactor", "design pattern", "repository", "CQRS", "factory", "builder", "strategy", "decorator", "add a NuGet package", "which library should I use", "license".
argument-hint: "[feature description | pattern name]"
metadata:
  version: 1.0.0
  language: en
  target-framework: net10.0
  csharp-version: "14"
---

# Design patterns in C# 14 / .NET 10

Goal: every new feature uses **the patterns its problem needs, and no more**, implemented
idiomatically in .NET 10 and registered correctly in the dependency injection container.

Arguments received: $ARGUMENTS

## Principles

1. **The problem chooses the pattern.** A pattern is justified by a concrete force (variation,
   coupling, construction complexity, changing rules). Without that force, straightforward
   code is the best option (KISS, YAGNI).
2. **Composition over inheritance.** Prefer small interfaces + dependency injection over
   base class hierarchies.
3. **The framework already implements many patterns.** `DbContext` is Unit of Work + Repository,
   `IHttpClientFactory` is Factory, middleware is Chain of Responsibility, `IOptions<T>` is
   Options. Use them before reinventing them.
4. **Every pattern can be tested in isolation.** If the design does not make unit testing easy,
   revisit the choice.
5. **Explain the decision.** Every proposal states which pattern is used, why, and which alternative was rejected.
6. **Only permissive, free dependencies.** See [Dependency licenses](#dependency-licenses-mandatory-rule).

## Workflow for a new feature

Copy this list and check it off as you go:

```
- [ ] 1. Understand the requirement: inputs, outputs, rules, integrations, volume
- [ ] 2. Identify the forces (signals) of the problem
- [ ] 3. Choose patterns with the selection guide
- [ ] 4. Read the reference for each chosen pattern
- [ ] 5. Implement following the C# / .NET 10 standards
- [ ] 6. Register in DI with one extension method per feature
- [ ] 7. Write tests for the behavior (not for the pattern)
- [ ] 8. Document the decision with the template
```

1. **Requirement**: if a piece of information that changes the design is missing (Are there several
   variants? Does it integrate with a third party? Is it read far more often than written?), ask before designing.
2. **Forces and selection** (steps 2 and 3): use [references/pattern-selection.md](references/pattern-selection.md).
   It has a signals → pattern table and recipes by feature type (CRUD, business
   rules, external integration, calculations with variants, background processes, stateful workflows).
4. **References by family**: open only the ones you need (catalog table below).
5. **Implementation**: the sample domain is in [references/sample-domain.md](references/sample-domain.md).
6. **DI**: lifetimes, keyed services and per-feature registration in
   [references/dependency-injection.md](references/dependency-injection.md).
7. **Tests**: test the observable behavior of the feature, not the pattern's internals.
8. **Documentation**: [assets/feature-design-template.md](assets/feature-design-template.md).

## Catalog

| Pattern | Family | Use it when | Avoid it when | Reference |
|---|---|---|---|---|
| Factory / Factory Method | Creational | The concrete type depends on runtime data | There is only one implementation | [creational.md](references/creational.md#factory) |
| Abstract Factory | Creational | You create **families** of objects that must be compatible | The objects are unrelated | [creational.md](references/creational.md#abstract-factory) |
| Builder | Creational | Objects with many optional parameters or step-by-step construction with validation | `required` + initializers are enough | [creational.md](references/creational.md#builder) |
| Prototype | Creational | Creating variations of an existing object | The object is mutable and shared | [creational.md](references/creational.md#prototype) |
| Singleton | Creational | One shared instance with no per-request mutable state | It stores user/request state | [creational.md](references/creational.md#singleton) |
| Adapter | Structural | Integrating an external SDK/API behind your own interface | You already control both interfaces | [structural.md](references/structural.md#adapter) |
| Decorator | Structural | Adding caching, logging, retries, validation without touching the class | The behavior is part of the core | [structural.md](references/structural.md#decorator) |
| Facade | Structural | Simplifying a subsystem with several steps | It would wrap a single call | [structural.md](references/structural.md#facade) |
| Proxy | Structural | Controlling access: lazy loading, caching, permissions, remote | A decorator expresses it just as clearly | [structural.md](references/structural.md#proxy) |
| Composite | Structural | Tree structures treated uniformly | Flat list | [structural.md](references/structural.md#composite) |
| Strategy | Behavioral | Several interchangeable algorithms (pricing, discounts, shipping) | There is only one variant | [behavioral.md](references/behavioral.md#strategy) |
| Observer / Domain events | Behavioral | Reacting to something that happened without coupling to the sender | The reaction is part of the same rule (call it directly), or it calls another system (use Outbox) | [behavioral.md](references/behavioral.md#observer) |
| Command | Behavioral | Encapsulating an operation (queue, retry, audit, undo) | Simple direct call | [behavioral.md](references/behavioral.md#command) |
| Chain of Responsibility | Behavioral | Chained steps that can short-circuit the flow (validations, HTTP handlers) | Fixed order with no short-circuits | [behavioral.md](references/behavioral.md#chain-of-responsibility) |
| Mediator | Behavioral | Decoupling senders from handlers and applying cross-cutting behaviors | A single direct call is enough | [behavioral.md](references/behavioral.md#mediator) |
| State | Behavioral | Behavior changes with the state and there are transitions with rules | Two states with no rules | [behavioral.md](references/behavioral.md#state) |
| Template Method | Behavioral | Algorithm with fixed steps and some variable ones | The variants differ in everything | [behavioral.md](references/behavioral.md#template-method) |
| Null Object | Behavioral | Avoiding repeated `if (x is null)` for an optional dependency | Absence is an error | [behavioral.md](references/behavioral.md#null-object) |
| Repository | Data access | Encapsulating an aggregate's queries and isolating persistence | Simple CRUD over `DbContext` | [data-access.md](references/data-access.md#repository) |
| Unit of Work | Data access | Several writes must be committed together | A single write | [data-access.md](references/data-access.md#unit-of-work) |
| Specification | Data access | Reusable, composable query criteria | A filter used once | [data-access.md](references/data-access.md#specification) |
| CQRS | Application | Reads and writes with different needs | Trivial CRUD | [cqrs.md](references/cqrs.md) |
| Result | Application | Expected business errors without exceptions | Exceptional/infrastructure failures | [application-patterns.md](references/application-patterns.md#result) |
| Options | Application | Typed, validated configuration | Constant values in code | [application-patterns.md](references/application-patterns.md#options) |
| Retry / Circuit Breaker | Application | Calls to external services with transient failures | Non-idempotent operations without an idempotency key | [application-patterns.md](references/application-patterns.md#retry-and-circuit-breaker) |
| Cache-aside | Application | Expensive, repeated reads | Data that must always be exact | [application-patterns.md](references/application-patterns.md#cache-aside) |
| Outbox | Application | Publishing events/messages reliably together with the write | Best-effort notification | [application-patterns.md](references/application-patterns.md#outbox) |
| Producer/Consumer | Application | In-process background work | Requires durability across restarts | [application-patterns.md](references/application-patterns.md#producerconsumer) |

What **not** to do and why: [references/anti-patterns.md](references/anti-patterns.md).

## Implementation standards

- `net10.0`, C# 14, `<Nullable>enable</Nullable>`, `<ImplicitUsings>enable</ImplicitUsings>`,
  `<AnalysisLevel>latest-recommended</AnalysisLevel>`. No .NET 11 / C# 15; `Microsoft.*`
  packages on their 10.x line with an explicit version (without one, NuGet picks 11.x).
- File-scoped namespaces; one public type per file; folders by feature.
- Primary constructors to inject dependencies; `sealed` classes unless designed for inheritance.
- Small interfaces named after a role (`IOrderRepository`, `IShippingCostStrategy`), not generic "just in case".
- `async` I/O methods with the `Async` suffix and `CancellationToken` as the last parameter.
- `record` / `record struct` for DTOs, commands, queries and events (immutable).
- Business errors with the Result pattern; exceptions only for the exceptional.
- DI registration through one extension method per feature (`services.AddSales()`).

## Dependency licenses (mandatory rule)

Only **free, royalty-free libraries with a permissive license** that allows commercial use
(MIT, Apache-2.0, BSD and the other permissive licenses in the allow-list of
[references/licensing.md](references/licensing.md), such as ISC or the PostgreSQL License) are used. Never paid, commercial, revenue-threshold
or copyleft (GPL/AGPL/LGPL/MPL/EPL) libraries, even if the project "already has a license": propose replacing them.

- Forbidden because they became commercial: MediatR 13+, AutoMapper 15+, MassTransit 9+,
  FluentAssertions 8+, ImageSharp 3+, QuestPDF 2023.4+, PDFsharp 6.5+, EPPlus 5+, iText,
  Duende IdentityServer, Hangfire.
- Before adding or updating a package, check its license **per version**:
  `bash ${CLAUDE_SKILL_DIR}/scripts/check-licenses.sh <project.csproj | solution.sln>`
  (it also checks transitive dependencies; it exits with code 1 if something does not comply).
- Allowed alternatives by need and the full criteria:
  [references/licensing.md](references/licensing.md).

## Relationship with other skills

- **csharp-coding-standards**: how the code of each pattern is written (names, injected
  dependency fields, properties, XML docs and comments in English, mapping between layers).
- **csharp-algorithm-complexity**: invoke it when the chosen pattern involves collections,
  caches, queries or *hot path* code (Repository with in-memory filters, Cache-aside,
  deep Composite, Specification evaluated in memory). This skill decides the **structure**;
  that one validates the **cost** in CPU and RAM.
- **entity-framework-core**: invoke it for connections, `DbContext`, migrations (Code First) or
  scaffolding (Database First). It detects the approach the project already uses; this skill's
  Repository, Unit of Work and Specification are built on top of that `DbContext`.
- **dotnet-owasp-security**: OWASP controls over the patterns (authorization as a decorator,
  fail closed, idempotency, Null Object/Singleton/Cache risks) and security review.
- **csharp-result-pattern**: the full `Error`/`Result` implementation that the application
  patterns return.
- **dotnet-problem-details**: how errors leave the API (RFC 9457 pipeline and error catalog).
- **dotnet-input-validation**: validation at every trust boundary (HTTP, UI, messages, cache).
- **dotnet-redis-patterns**: Cache-aside across several instances, distributed locks and
  duplicate-processing prevention on Valkey.
- **dotnet-opentelemetry**: spans, logs and metrics of the patterns; Outbox rows that carry `traceparent`.
- **dotnet-testing**: which tests the generated code deserves and at which level.
- **dotnet-resilience**: Retry, Circuit Breaker, Bulkhead and Timeout as configured pipelines (HTTP and other
  dependencies), idempotent retries, workers that survive outages, the Outbox dispatcher's backoff.
- **dotnet-clean-architecture**: where these patterns live in a modular monolith (layers, modules, contracts, outbox
  and inbox); its dispatcher runs the cross-cutting steps as pipeline behaviors, in the same order as the decorators here.
- **git-no-ai-attribution**: apply its rules when committing, pushing or opening a pull request for the generated code.

## References

- [references/pattern-selection.md](references/pattern-selection.md) — how to choose: signals, recipes by feature type and combinations.
- [references/sample-domain.md](references/sample-domain.md) — sales domain used in every example.
- [references/creational.md](references/creational.md) — Factory, Abstract Factory, Builder, Prototype, Singleton.
- [references/structural.md](references/structural.md) — Adapter, Decorator, Facade, Proxy, Composite.
- [references/behavioral.md](references/behavioral.md) — Strategy, Observer, Command, Chain of Responsibility, Mediator, State, Template Method, Null Object.
- [references/data-access.md](references/data-access.md) — Repository, Unit of Work, Specification with EF Core 10.
- [references/cqrs.md](references/cqrs.md) — CQRS with a custom dispatcher and cross-cutting decorators.
- [references/application-patterns.md](references/application-patterns.md) — Result, Options, resilience, caching, Outbox, Producer/Consumer.
- [references/dependency-injection.md](references/dependency-injection.md) — lifetimes, keyed services, per-feature registration.
- [references/anti-patterns.md](references/anti-patterns.md) — common mistakes and how to fix them.
- [references/licensing.md](references/licensing.md) — license policy, forbidden libraries and allowed alternatives.
- [scripts/check-licenses.sh](scripts/check-licenses.sh) — license checker for NuGet packages (direct and transitive).
- [references/sources.md](references/sources.md) — official documentation and sources.
- [assets/feature-design-template.md](assets/feature-design-template.md) — design decision record.
- Result pattern in depth (full implementation, HTTP, EF Core, tests, audit): skill `csharp-result-pattern`.
