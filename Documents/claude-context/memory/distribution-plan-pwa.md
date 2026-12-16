---
name: distribution-plan-pwa
description: "User's chosen future distribution path for ZTX16 — browser host installable as a PWA, instead of code-signing the Windows exe"
metadata:
  node_type: memory
  type: project
  originSessionId: 38d4c156-4c2c-42c4-a6f8-a5abf9883d27
  modified: 2026-11-26T00:26:38.493Z
---

On 2026-11-26 the user decided not to code-sign `ZTX16.exe` now. Their preferred future path is a browser host (.NET WebAssembly: canvas for video, Web Audio, browser input) installable as a PWA, possibly also published on itch.io (HTML5).

**Why:** Smart App Control on the user's PC blocks unsigned binaries (it blocked ZTX16.Platform.dll before), and the single-file exe also extracts an unsigned SDL3.dll. Code signing costs money, and the cheap paths need an open-source repo. A browser host needs no signing and adds Mac, Linux and phones.

**How to apply:** When distribution or "how to run without cmd" comes up again, propose the web host + PWA stage rather than signing. The platform (VM, graphics, audio, input) is host-independent C#, and SDL3 lives only in src/ZTX16.Host, so a web host is a new host project. Do not start it until the user asks. Their plan after the launcher was the Storage/Random stage (14_Resources_Storage_Random). See [[ztx16-workflow]].
