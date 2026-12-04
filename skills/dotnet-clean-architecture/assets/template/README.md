# EnterprisePlatform

A modular monolith: one deployable host, business modules with their own layers, schema and contracts.

- `src/SharedKernel`: technology-free primitives (entities, value objects, `Result`, `Error`).
- `src/BuildingBlocks`: reusable mechanisms per layer (application, infrastructure, presentation); no business rules.
- `src/Modules/<Module>`: Domain, Application, Infrastructure, Presentation, Contracts and Module (composition root).
- `src/Host`: composes the modules; no business code.
- `tests`: unit, integration, functional, contract and architecture tests.

Modules talk to each other only through `Contracts`: the public API (in-process calls) and versioned integration events
(outbox and inbox). `tests/Architecture` fails the build when a dependency rule is broken.

```bash
dotnet build
dotnet test
dotnet run --project src/Host/EnterprisePlatform.Host
```
