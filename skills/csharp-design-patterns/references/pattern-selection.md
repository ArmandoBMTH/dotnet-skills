# How to choose patterns

## Contents
- [Step 1: questions about the requirement](#step-1-questions-about-the-requirement)
- [Step 2: signals → pattern](#step-2-signals--pattern)
- [Step 3: recipes by feature type](#step-3-recipes-by-feature-type)
- [Common combinations](#common-combinations)
- [Data access decision tree](#data-access-decision-tree)
- [When NOT to apply a pattern](#when-not-to-apply-a-pattern)

## Step 1: questions about the requirement

| Question | If the answer is "yes", consider |
|---|---|
| Are there several ways to do the same thing depending on country, customer, plan or configuration? | Strategy, Factory |
| Does the object to create have a lot of optional data or construction steps? | Builder |
| Does it integrate with an external service or SDK whose contract I do not control? | Adapter + Retry/Circuit Breaker |
| Do you need to add caching, logging, metrics or validation without changing the logic? | Decorator |
| Does the entity go through states with allowed and forbidden transitions? | State |
| Must other parts react when something happens (send email, audit)? | Observer / domain events, Outbox |
| Do reads have a different shape and volume than writes? | CQRS |
| Are there complex queries repeated in several places? | Specification, Repository |
| Must several writes be atomic? | Unit of Work |
| Are there sequential steps that can stop the flow (validations, authorizations)? | Chain of Responsibility |
| Can the process run in the background? | Producer/Consumer (`Channel<T>` + `BackgroundService`) |
| Are there expected business errors the client must see? | Result |
| Does the feature need configuration (URLs, limits, keys)? | Options |

## Step 2: signals → pattern

Signals in existing code that indicate a pattern is needed:

| Signal in the code | Problem | Pattern |
|---|---|---|
| `switch`/`if` over a type or code that grows with each variant | Violates open/closed | Strategy (+ Factory or keyed services) |
| `new ConcreteService(...)` inside business logic | Coupling, hard to test | Dependency injection, Factory |
| Constructor with 6+ parameters, several optional | Unreadable construction | Builder or parameter object |
| The same LINQ query copied into several services | Duplication | Specification / Repository |
| Logging/caching/retry code mixed with business logic | Mixed responsibilities | Decorator, resilience |
| Calls to an external SDK scattered across the code | Coupling to the provider | Adapter |
| A method that orchestrates 5 subsystems from a controller | Fat controller | Facade or command handler |
| `if (status == ...)` in many methods of the same class | Scattered state rules | State |
| Service that directly calls email, audit and accounting after saving | Temporal coupling | Observer / domain events |
| `try/catch` for business validation errors | Exceptions as control flow | Result |
| Repeated `if (logger != null)` | Optional dependency | Null Object |

## Step 3: recipes by feature type

### Simple query or CRUD
- `DbContext` directly in the handler/service, projection to a DTO with `Select`, `AsNoTracking`.
- Result for "not found". No Repository or formal CQRS unless the project already uses them.

### Operation with business rules (place order, cancel, apply payment)
- **Command + handler** ([cqrs.md](cqrs.md)), entity with methods that protect rules, **Result**.
- Aggregate **Repository** + **Unit of Work** if there are several writes.
- **Observer/domain events** for side effects; **Outbox** if they must be reliable.
- **Decorator** for cross-cutting validation and logging.

### Integration with an external service (payments, shipping, email)
- **Adapter** behind your own interface (`IPaymentGateway`).
- `IHttpClientFactory` + `AddStandardResilienceHandler` (**Retry + Circuit Breaker + Timeout**).
- **Abstract Factory** or **Strategy with keyed services** if there are several interchangeable providers.
- **Options** for URLs and credentials, validated at startup.

### Calculation with variants (pricing, discounts, shipping)
- **Strategy** per variant; selection through **Factory** or keyed services.
- **Composite** if the rules combine into a tree (volume discount + coupon + promotion).
- **Specification** for reusable eligibility conditions.

### Document generation (PDF, XML, CSV)
- **Builder** for documents with optional sections.
- **Template Method** (or Strategy) when the formats share steps.

### Stateful workflow (order, ticket, request)
- **State** when each state has different behavior; for a few rules, a transition
  table inside the entity is enough.

### Background processes (bulk sending, reconciliation)
- **Producer/Consumer** with `Channel<T>` and `BackgroundService` for in-process work.
- **Outbox** + worker for work that must survive restarts.
- **Command** to queue serializable operations.

### Heavy reads (reports, dashboards)
- **CQRS** with a projected read model; **Cache-aside** with `HybridCache`.
- Validate the cost with the **csharp-algorithm-complexity** skill.

## Common combinations

| Combination | What it is for |
|---|---|
| Strategy + Factory (or keyed services) | Choosing the algorithm at runtime without a `switch` in the logic |
| Repository + Specification + Unit of Work | Aggregate persistence with reusable queries and atomic writes |
| Command + Decorator | Validation, logging and transactions around each handler |
| Adapter + Retry/Circuit Breaker + Options | Robust, configurable external integrations |
| Observer + Outbox | Reliable side effects after the transaction commits |
| Builder + Prototype | Object templates that are cloned and adjusted |
| Facade + Command | A simple entry point to a multi-step process |

## Data access decision tree

```
Does the feature only read and project data?
├─ Yes → DbContext + Select to DTO + AsNoTracking (no Repository)
└─ No → Does it modify an aggregate with business rules?
        ├─ No (plain CRUD) → DbContext directly
        └─ Yes → Is the aggregate query reused, or do you want to isolate EF Core in tests?
                ├─ Yes → Repository per aggregate (+ Specification if there are variable criteria)
                └─ No → DbContext directly inside the handler
```

## When NOT to apply a pattern

- There is a single implementation and no concrete plans for another → no Strategy/Factory.
- The pattern adds more types than the lines of logic it organizes.
- The framework already solves it (`DbContext`, `IHttpClientFactory`, middleware, `IOptions`).
- The team does not understand it and there is no time to explain it: clarity is a requirement.

See also [anti-patterns.md](anti-patterns.md).
