# Claude Code context of ZTX16

What Claude Code keeps outside the repository, saved here so the work can go on after the machine is reinstalled.

- `memory/`: Claude Code's memory for this project (`MEMORY.md` is the index, the other files are the notes it
  points to). On a new machine, after cloning to `C:\Projects\ZTX16`, copy them to
  `%USERPROFILE%\.claude\projects\c--Projects-ZTX16\memory\` (the folder name is the project path with `:` and `\`
  turned into `-`; for another path, open Claude Code in the project once and look in `%USERPROFILE%\.claude\projects`).
- The state of the work and the history of the sessions: `Documents/SESSION_CONTEXT.md`.
- How to set up the machine and the whole working process: `Documents/DEVELOPMENT_PROCESS.md`.
- The rules Claude Code follows in this repository: `CLAUDE.md` in the root (read automatically).

The conversation transcripts (`%USERPROFILE%\.claude\projects\c--Projects-ZTX16\*.jsonl`, over 100 MB) are not kept
here: everything they decided is in the files above.

The latest builds are in `builds/`: `ZTX16-win-x64.zip` (ZTX16.exe with the demo cartridge) and
`ZTX16-linux-x64.tar.gz`. `tools/publish.ps1 -Store` (and `-Runtime linux-x64 -Store`) refreshes them.
