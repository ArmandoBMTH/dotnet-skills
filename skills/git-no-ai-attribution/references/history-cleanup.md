# Cleaning up commits that already exist

Rewriting history changes the hashes. **Ask the user for explicit confirmation** before
any step in this guide if the commits are already on the remote or other people use them.

## Contents
- [1. Diagnosis](#1-diagnosis)
- [2. Last unpushed commit](#2-last-unpushed-commit)
- [3. Several unpushed commits](#3-several-unpushed-commits)
- [4. Already-pushed commits](#4-already-pushed-commits)
- [5. Full repository history](#5-full-repository-history)

## 1. Diagnosis

```bash
bash ${CLAUDE_SKILL_DIR}/scripts/scan-ai-traces.sh --range @{upstream}..HEAD   # Not pushed yet.
bash ${CLAUDE_SKILL_DIR}/scripts/scan-ai-traces.sh --range origin/main..HEAD   # Whole branch.
```

## 2. Last unpushed commit

```bash
git log -1 --format=%B > /tmp/msg.txt
bash ${CLAUDE_SKILL_DIR}/scripts/strip-ai-trailers.sh /tmp/msg.txt
git commit --amend --file /tmp/msg.txt
```

If the author is wrong: `git commit --amend --reset-author --file /tmp/msg.txt`.

## 3. Several unpushed commits

Non-interactive rebase that cleans the message of every commit since `<base>` (for example `@{upstream}`):

```bash
git -c core.editor=true rebase <base> \
  --exec 'git log -1 --format=%B > "$(git rev-parse --git-dir)/clean-msg" &&
          bash '"${CLAUDE_SKILL_DIR}"'/scripts/strip-ai-trailers.sh "$(git rev-parse --git-dir)/clean-msg" &&
          git commit --amend --no-verify --file "$(git rev-parse --git-dir)/clean-msg"'
```

Verify afterward with the scanner (step 1).

## 4. Already-pushed commits

1. Confirm with the user that they accept rewriting the remote branch.
2. Apply step 3 on the correct base (`origin/main`, etc.).
3. Push with `git push --force-with-lease` (never plain `--force`).
4. **Never** rewrite `main`/`master` or protected branches without an explicit request.
5. If there is an open PR, also review and clean its title and body (`gh pr edit`).

## 5. Full repository history

For entire repos use `git filter-repo` (external tool; requires installation and the user's permission):

```bash
git filter-repo --message-callback '
import re
pat = re.compile(rb"^\s*(co-authored-by:.*(claude|anthropic)|claude-session:|.*generated with \[?claude).*\n?", re.I | re.M)
return pat.sub(b"", message).rstrip() + b"\n"
'
```

`filter-repo` removes the `origin` remote as a safeguard; the user must add it back and
coordinate the force-push with their team.
