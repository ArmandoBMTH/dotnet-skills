# Official sources

Documentation consulted to structure this skill and its configuration (December 2026).

## Skill structure

- [Extend Claude with skills — Claude Code Docs](https://code.claude.com/docs/en/skills):
  locations (`~/.claude/skills/<name>/SKILL.md`, `.claude/skills/<name>/SKILL.md`, plugins),
  precedence (enterprise > personal > project), frontmatter fields (`name`, `description`,
  `when_to_use`, `argument-hint`, `allowed-tools`, `disable-model-invocation`, `user-invocable`,
  `context`, `paths`, `metadata`…), substitutions (`$ARGUMENTS`, `${CLAUDE_SKILL_DIR}`) and the
  1,536-character limit for `description` + `when_to_use` in the listing.
- [Skill authoring best practices — Claude Docs](https://platform.claude.com/docs/en/agents-and-tools/agent-skills/best-practices):
  `name` in lowercase letters/numbers/hyphens, max. 64 characters, without the reserved words
  `anthropic`/`claude`; `description` in third person, max. 1,024 characters, with *what* and
  *when*; `SKILL.md` under 500 lines; references one level deep; table of contents
  in reference files longer than 100 lines; paths with `/`.
- [Agent Skills overview — Claude Docs](https://docs.claude.com/en/docs/agents-and-tools/agent-skills/overview):
  progressive loading model (metadata → `SKILL.md` → supporting files).
- [Extend agents with skills — Agent SDK](https://code.claude.com/docs/en/agent-sdk/skills).
- [Equipping agents for the real world with Agent Skills — Anthropic Engineering](https://www.anthropic.com/engineering/equipping-agents-for-the-real-world-with-agent-skills).

## Attribution configuration

- [All settings — Claude Code Docs](https://code.claude.com/docs/en/settings-reference):
  `attribution.commit`, `attribution.pr`, `attribution.sessionUrl`, `attribution: false`
  (v2.1.281+) and `includeCoAuthoredBy` (deprecated since v2.0.62).
- [Claude Code settings — Claude Code Docs](https://code.claude.com/docs/en/settings):
  settings files and precedence order.

## Git and GitHub CLI

- [git-interpret-trailers](https://git-scm.com/docs/git-interpret-trailers) — trailer format.
- [githooks: commit-msg](https://git-scm.com/docs/githooks#_commit_msg) — hook used in `assets/hooks/`.
- [git-rebase --exec](https://git-scm.com/docs/git-rebase#Documentation/git-rebase.txt---execltcmdgt).
- [git-filter-repo](https://github.com/newren/git-filter-repo) — full history rewriting.
- [gh pr create](https://cli.github.com/manual/gh_pr_create) and [gh pr edit](https://cli.github.com/manual/gh_pr_edit).
