---
name: dist-in-git-temporary
description: "dist/ is committed to git only temporarily, until the user moves to the new machine (2026-12-17)"
metadata:
  node_type: memory
  type: project
  originSessionId: 38d4c156-4c2c-42c4-a6f8-a5abf9883d27
  modified: 2026-12-17T03:05:12.980Z
---

Since 2026-12-17 `dist/` (latest Windows, Linux, Android builds) is committed and pushed after each build, at the user's request.

**Why:** temporary, only until the user has moved to another machine (this one gets formatted). Each build adds ~190 MB to git history.

**How to apply:** keep committing `dist/` after builds for now. Once the user says the move is done, offer to put `dist/` back into `.gitignore` and drop step 5 ("commit dist/") from CLAUDE.md. Related: [[publish-exe-every-version]].
