# Feature design: <name>

## Requirement
- **What it does**: <description in one or two sentences>
- **Inputs / outputs**: <data it receives and returns>
- **Business rules**: <list>
- **Integrations**: <external services, queues, files>
- **Volume and frequency**: <requests/day, data size>

## Identified forces
| Force | Evidence |
|---|---|
| <variation / integration / states / heavy reads / atomicity> | <why it applies> |

## Chosen patterns
| Pattern | Where | Why | Rejected alternative and reason |
|---|---|---|---|
| <Strategy> | `<IShippingCostStrategy>` | <several shipping methods> | <switch: grows with each method> |

## File structure
```
<Feature>/
├── <Command or query>.cs
├── <Handler>.cs
└── <Endpoints>.cs
```

## DI registration
| Service | Implementation | Lifetime | Reason |
|---|---|---|---|
| | | | |

## Tests
- Unit: <entity rules, strategies, handlers with test doubles>
- Integration: <endpoint + real database or container>

## Risks and open items
- <idempotency, concurrency, query cost (skill csharp-algorithm-complexity)>
