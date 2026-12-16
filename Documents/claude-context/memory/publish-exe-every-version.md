---
name: publish-exe-every-version
description: "Rebuild dist/ZTX16/ZTX16.exe (tools/publish.ps1) after every new version, and report it with its build time"
metadata:
  node_type: memory
  type: feedback
  originSessionId: 38d4c156-4c2c-42c4-a6f8-a5abf9883d27
  modified: 2026-11-27T18:18:21.589Z
---

After every finished change (each commit/push), run `tools/publish.ps1` so `dist/ZTX16/ZTX16.exe` is the new
version, without waiting to be asked. In the reply, state explicitly that the exe was rebuilt and its build time.

**Why:** the user tests only through the exe and asked (2026-11-27) to build it for every new version; they once
thought it had not been rebuilt even though it had, so the reply must make the rebuild visible.

**How to apply:** last step of every piece of work: tests → commit → push → publish.ps1 (fails if the exe is running;
then ask the user to close it) → mention "ехе зібрано о HH:MM" in the answer.
