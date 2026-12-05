# .NET Backend Skills for Claude Code

![.NET 10](https://img.shields.io/badge/.NET-10.0-512BD4?logo=dotnet&logoColor=white)
![C# 14](https://img.shields.io/badge/C%23-14-239120?logo=csharp&logoColor=white)
![ASP.NET Core 10](https://img.shields.io/badge/ASP.NET%20Core-10-512BD4?logo=dotnet&logoColor=white)
![EF Core 10](https://img.shields.io/badge/EF%20Core-10-512BD4?logo=dotnet&logoColor=white)
![Claude Code](https://img.shields.io/badge/Claude%20Code-Agent%20Skills-D97757?logo=anthropic&logoColor=white)
![Skills](https://img.shields.io/badge/skills-16-blue)
![SQL Server](https://img.shields.io/badge/SQL%20Server-supported-CC2927?logo=microsoftsqlserver&logoColor=white)
![PostgreSQL](https://img.shields.io/badge/PostgreSQL-supported-4169E1?logo=postgresql&logoColor=white)
![Valkey](https://img.shields.io/badge/Valkey-Redis%20compatible-6983FF)
![Dependencies](https://img.shields.io/badge/dependencies-permissive%20licenses%20only-brightgreen)

A collection of [Agent Skills](https://code.claude.com/docs/en/skills) that teach Claude Code
how to design, write, review and test backend services with **.NET 10 and C# 14**. Each skill packs
the conventions, reference guides, ready-to-copy code kits and audit scripts for one topic, so Claude
applies the same rules every time instead of improvising.

The skills are written to work **together**: they share the same `Result` type, error catalog,
permission format (`action:resource`), identity abstractions, log field names and test conventions,
and they are cross-checked so they never contradict each other.

## Contents

- [What is included](#what-is-included)
- [Principles](#principles)
- [Installation](#installation)
- [Usage](#usage)
- [Repository layout](#repository-layout)
- [Requirements](#requirements)
- [Updating and contributing](#updating-and-contributing)

## What is included

### Architecture and code design

| Skill | What it does |
| --- | --- |
| [`dotnet-clean-architecture`](skills/dotnet-clean-architecture/SKILL.md) | Clean Architecture (Domain, Application, Infrastructure, Presentation) inside a modular monolith: SharedKernel, BuildingBlocks, module boundaries, pipeline behaviors, outbox/inbox, architecture tests. Scripts scaffold a solution and add modules. |
| [`csharp-design-patterns`](skills/csharp-design-patterns/SKILL.md) | Picks and implements the right pattern (Repository, Unit of Work, Specification, CQRS, Strategy, Decorator, Outbox, …) and states when **not** to use each one. |
| [`csharp-result-pattern`](skills/csharp-result-pattern/SKILL.md) | Typed `Result` / `Result<T>` and `Error` for expected failures instead of exceptions, with an installable zero-dependency kit and an audit for ignored results. |
| [`csharp-coding-standards`](skills/csharp-coding-standards/SKILL.md) | Microsoft C# conventions and Framework Design Guidelines: naming, declarations, `.editorconfig`, analyzers and build props. |
| [`csharp-algorithm-complexity`](skills/csharp-algorithm-complexity/SKILL.md) | Big-O analysis, hidden costs (LINQ, allocations, boxing, GC) and BenchmarkDotNet validation of optimizations. |

### Data and messaging

| Skill | What it does |
| --- | --- |
| [`entity-framework-core`](skills/entity-framework-core/SKILL.md) | EF Core 10 for SQL Server and PostgreSQL: Code First or Database First, migrations and bundles, configuration, performance and schema review. |
| [`dotnet-redis-patterns`](skills/dotnet-redis-patterns/SKILL.md) | Redis-compatible (Valkey) patterns for multi-instance services: HybridCache, invalidation, distributed locks, idempotency and work claiming. |
| [`dotnet-server-sent-events`](skills/dotnet-server-sent-events/SKILL.md) | Server-sent events with .NET 10 `TypedResults.ServerSentEvents`: protocol, reconnection, heartbeats, backplane and clients. |

### APIs, errors and security

| Skill | What it does |
| --- | --- |
| [`dotnet-problem-details`](skills/dotnet-problem-details/SKILL.md) | HTTP errors as Problem Details (RFC 9457): type catalogs, `IProblemDetailsService`, mapping `Result` errors to status codes. |
| [`dotnet-input-validation`](skills/dotnet-input-validation/SKILL.md) | Validation at every trust boundary: HTTP, UI forms, message consumers, files and configuration. |
| [`dotnet-owasp-security`](skills/dotnet-owasp-security/SKILL.md) | OWASP Top 10:2025, API Security Top 10, ASVS 5.0 and CWE Top 25 applied to ASP.NET Core, EF Core and infrastructure, with a static security scan. |
| [`dotnet-auth0`](skills/dotnet-auth0/SKILL.md) | Auth0 access tokens and RBAC for ASP.NET Core APIs: hardened token validation, permission policies, tenant setup. |

### Operations and quality

| Skill | What it does |
| --- | --- |
| [`dotnet-resilience`](skills/dotnet-resilience/SKILL.md) | Timeouts, retries, circuit breakers and hedging for HTTP, databases, caches and brokers; inbound rate limiting, health checks and graceful shutdown. |
| [`dotnet-opentelemetry`](skills/dotnet-opentelemetry/SKILL.md) | Logs, traces and metrics correlated by W3C trace context from the browser to databases, caches and background consumers. |
| [`dotnet-testing`](skills/dotnet-testing/SKILL.md) | What is worth testing: unit tests, integration tests with `WebApplicationFactory` and Testcontainers, and a few Playwright end-to-end tests. |
| [`git-no-ai-attribution`](skills/git-no-ai-attribution/SKILL.md) | Keeps commits, pull requests and code free of AI-assistant attribution lines, with a scanner and a `commit-msg` hook. |

Every skill follows the same shape:

```text
<skill-name>/
├── SKILL.md       # When to use it, the rules and the workflow (loaded by Claude Code)
├── references/    # Detailed guides, loaded only when a task needs them
├── assets/        # Code kits, templates, samples and config files to copy
└── scripts/       # Install, scaffold and audit scripts (bash + Python 3)
```

## Principles

- **.NET 10 / C# 14 only.** Everything targets `net10.0`; no preview SDKs or 11.x packages.
- **Free, permissive dependencies only.** MIT, Apache-2.0, BSD or similar. No commercial or
  paid-license libraries.
- **SQL Server and PostgreSQL** as the relational databases; **Valkey** as the Redis-compatible server.
- **Real infrastructure in tests.** Integration tests use Testcontainers (Docker), not in-memory fakes.
- **Generic and in English.** No domain-, company- or country-specific rules; examples use neutral
  names (Orders, Catalog, Widgets).
- **Verified.** Code kits and samples build with zero warnings, and every skill ships an audit
  script to check a codebase against its rules.

## Installation

This repository is also a Claude Code **plugin** (it ships `.claude-plugin/plugin.json`). Claude Code
loads any plugin folder placed under a project's `.claude/skills/`, so the recommended setup is a
**git submodule** at `.claude/skills/dotnet-skills`. Every project pins a known version, teammates
get the skills when they clone, and updating is one command.

### Option 1 — Submodule in `.claude/skills` (recommended)

From the root of the repository that should use the skills:

```bash
git submodule add https://github.com/ArmandoBMTH/dotnet-skills.git .claude/skills/dotnet-skills
```

```bash
git commit -m "chore: add dotnet-skills as a submodule"
```

Resulting layout in your project:

```text
your-project/
├── .gitmodules
└── .claude/
    └── skills/
        ├── your-own-skill/          # existing project skills keep working
        └── dotnet-skills/           # ← submodule (this repository)
            ├── .claude-plugin/plugin.json
            └── skills/
                ├── dotnet-clean-architecture/SKILL.md
                ├── csharp-result-pattern/SKILL.md
                └── ...
```

Start Claude Code from the repository root and accept the workspace trust prompt. The skills load as
the `dotnet-skills` plugin, so their slash commands carry the plugin prefix, for example
`/dotnet-skills:dotnet-clean-architecture`. Run `/plugin` to see them under **Installed**, or
`/reload-plugins` if Claude Code was already open.

**Cloning a project that already has the submodule:**

```bash
git clone --recurse-submodules <your-project-url>
```

Or, in an existing clone:

```bash
git submodule update --init --recursive
```

**Updating to the latest version:**

```bash
git submodule update --remote .claude/skills/dotnet-skills
```

```bash
git commit -am "chore: update dotnet-skills"
```

**Pinning a specific version** (a tag or commit of this repository):

```bash
git -C .claude/skills/dotnet-skills checkout <tag-or-commit>
```

```bash
git commit -am "chore: pin dotnet-skills to <tag-or-commit>"
```

**Removing it:**

```bash
git submodule deinit -f .claude/skills/dotnet-skills
```

```bash
git rm -f .claude/skills/dotnet-skills && rm -rf .git/modules/.claude/skills/dotnet-skills
```

> [!NOTE]
> - Claude Code reads plugins only from the `.claude/skills/` of the folder it was started in, so
>   launch it from the repository root (or move there with `/cd`).
> - In the desktop app, worktree sessions load plugins from the main checkout, so initialize the
>   submodule there.
> - If your organization manages Claude Code settings, skills-directory plugins can be blocked by
>   `strictPluginOnlyCustomization` or `strictKnownMarketplaces`; the individual skills still load
>   as plain skills in that case.
> - This repository is private: everyone who clones the project (and your CI) needs read access to it.

### Option 2 — Submodule plus symlinks (skills without the plugin prefix)

If you prefer `/dotnet-clean-architecture` over `/dotnet-skills:dotnet-clean-architecture`, keep the
submodule outside `.claude/skills` and link each skill into it. Claude Code follows a symlinked skill
folder and reads its `SKILL.md` from the target.

```bash
git submodule add https://github.com/ArmandoBMTH/dotnet-skills.git .claude/vendor/dotnet-skills
```

```bash
mkdir -p .claude/skills && for dir in .claude/vendor/dotnet-skills/skills/*/; do name=$(basename "$dir"); ln -sfn "../vendor/dotnet-skills/skills/$name" ".claude/skills/$name"; done
```

```bash
git add .claude && git commit -m "chore: add dotnet-skills with skill symlinks"
```

Re-run the `for` loop after an update that adds a new skill. On Windows, symlinks need Developer
Mode and `git config core.symlinks true`; prefer Option 1 there.

### Option 3 — Personal install (all your projects on this machine)

```bash
git clone https://github.com/ArmandoBMTH/dotnet-skills.git ~/.claude/skills/dotnet-skills
```

Claude Code loads it as the `dotnet-skills` plugin in every session. Update it with
`git -C ~/.claude/skills/dotnet-skills pull`.

## Usage

Once installed, the skills load automatically when a task matches their description. For example:

- *"Create a new modular monolith called Contoso.Platform"* → `dotnet-clean-architecture`
- *"Review this handler for ignored results"* → `csharp-result-pattern`
- *"Add a migration for the new column"* → `entity-framework-core`
- *"Why does this endpoint return 500 instead of 422?"* → `dotnet-problem-details`

You can also call a skill directly with a slash command and an optional argument (with Option 2,
drop the `dotnet-skills:` prefix):

```text
/dotnet-skills:dotnet-clean-architecture src/Modules/Orders
/dotnet-skills:dotnet-owasp-security review src/
/dotnet-skills:entity-framework-core migration AddOrderNotes
/dotnet-skills:csharp-algorithm-complexity OrderService.Recalculate
```

Most skills include scripts you can run yourself. With the Option 1 layout:

```bash
# Scaffold a solution and add a module
SKILLS=.claude/skills/dotnet-skills/skills
bash $SKILLS/dotnet-clean-architecture/scripts/scaffold-solution.sh ./platform Contoso.Platform
bash $SKILLS/dotnet-clean-architecture/scripts/add-module.sh ./platform Orders

# Audit an existing codebase
bash $SKILLS/dotnet-clean-architecture/scripts/audit-architecture.sh ./platform
bash $SKILLS/dotnet-owasp-security/scripts/security-scan.sh ./src
```

> Some skills build on others (for example `dotnet-clean-architecture` installs the kits from
> `csharp-result-pattern`, `csharp-coding-standards` and `dotnet-testing`), so install the whole
> collection in the same folder.

## Repository layout

```text
.
├── README.md
├── .gitignore
├── .claude-plugin/
│   └── plugin.json          # Plugin manifest (name: dotnet-skills)
└── skills/
    ├── csharp-algorithm-complexity/
    ├── csharp-coding-standards/
    ├── csharp-design-patterns/
    ├── csharp-result-pattern/
    ├── dotnet-auth0/
    ├── dotnet-clean-architecture/
    ├── dotnet-input-validation/
    ├── dotnet-opentelemetry/
    ├── dotnet-owasp-security/
    ├── dotnet-problem-details/
    ├── dotnet-redis-patterns/
    ├── dotnet-resilience/
    ├── dotnet-server-sent-events/
    ├── dotnet-testing/
    ├── entity-framework-core/
    └── git-no-ai-attribution/
```

## Requirements

| Tool | Needed for |
| --- | --- |
| [Claude Code](https://code.claude.com/docs/en/overview) | Loading and running the skills |
| [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) | Building the kits, templates and samples |
| Bash and Python 3 | Install, scaffold and audit scripts (macOS, Linux, WSL or Git Bash) |
| Docker (Docker Desktop, OrbStack or Colima) | Integration tests with Testcontainers (PostgreSQL, SQL Server, Valkey) |
| git 2.13+ | Submodule commands used in [Installation](#installation) |

## Updating and contributing

1. Edit the skill in `skills/<skill-name>/`. Keep `SKILL.md` short and move detail to `references/`.
2. Keep the shared conventions consistent across skills (Result and Error types, permission format,
   log field names, test naming `Method_Scenario_ExpectedBehavior`).
3. Build every kit or sample you touched with zero warnings, and run the skill's audit script.
4. Keep skill descriptions under 1024 characters and every link relative and working.
   Run `claude plugin validate .` from the repository root before pushing, and bump `version` in
   `.claude-plugin/plugin.json` when a release changes behavior.
5. Commit with a [Conventional Commits](https://www.conventionalcommits.org/) message, for example
   `feat(dotnet-testing): add Respawn reset helper`.

## License

[MIT](LICENSE).
