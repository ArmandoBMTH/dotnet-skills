# Claude Code `attribution` setting

Disabling attribution in the configuration prevents Claude Code from generating it. This is the root-cause
fix; the scripts and the hook in this skill are the safety net.

## Contents
- [Schema](#schema)
- [Recommended configuration](#recommended-configuration)
- [Where to put it](#where-to-put-it)
- [Deprecated `includeCoAuthoredBy` setting](#deprecated-includecoauthoredby-setting)
- [Verification](#verification)

## Schema

| Key | Type | Default | Effect |
|---|---|---|---|
| `attribution.commit` | string | unset → trailer `Co-Authored-By: <model> <noreply@anthropic.com>` | `""` hides it |
| `attribution.pr` | string | unset → `🤖 Generated with [Claude Code](https://claude.com/claude-code)` | `""` hides it |
| `attribution.sessionUrl` | boolean | `true` | `false` omits the claude.ai session link (`Claude-Session` trailer and URL in the PR) in cloud and Remote Control sessions |
| `attribution: false` | boolean | — | Hides all attribution. Requires Claude Code **v2.1.281 or later** |

> Versions earlier than v2.1.281 reject `attribution: false` and **discard the entire settings
> file** that contains it. Check with `claude --version` before using it; if the
> version is old or unknown, use the object form.

## Recommended configuration

Compatible with any version that supports `attribution`:

```json
{
  "attribution": {
    "commit": "",
    "pr": "",
    "sessionUrl": false
  }
}
```

Short form (v2.1.281+ only):

```json
{
  "attribution": false
}
```

Merge the key into the existing JSON; do not overwrite the file.

## Where to put it

| Scope | File | When |
|---|---|---|
| User | `~/.claude/settings.json` | Applies to all of the user's projects (recommended) |
| Shared project | `.claude/settings.json` | The whole team on the repo; it is versioned |
| Local project | `.claude/settings.local.json` | Only this machine and this repo |

Precedence (highest to lowest): managed → `--settings` → local project → shared project → user.
A *managed* organization policy can enforce something else; in that case, tell the user.

## Deprecated `includeCoAuthoredBy` setting

- Deprecated since v2.0.62, replaced by `attribution`.
- It is still read (`"includeCoAuthoredBy": false`), but it is ignored if `attribution.commit` or
  `attribution.pr` is defined. Use `attribution`.

## Verification

1. `claude --version` to confirm the version.
2. Read the chosen settings file and confirm the JSON is valid
   (`python3 -m json.tool <file>`).
3. Make a test commit and run
   `bash ${CLAUDE_SKILL_DIR}/scripts/scan-ai-traces.sh --range HEAD~1..HEAD`.
