# Working on scrcpy GUI

Instructions for the assistant working in this repository.

scrcpy GUI is a personal project used on a work PC in a production environment: no
homelab hostnames or addresses in code, docs, issues or commits; nothing that an endpoint
or security policy would flag (no new runtime, no listening port, no download outside the
scrcpy/adb releases the app already fetches).

## Rules

1. **Design first.** Every code change starts as an issue: what the user sees, the
   approach, files touched, what is removed, tests. The maintainer approves it before code
   is written.
2. **The maintainer merges.** Pull requests are opened, never merged, by the assistant.
   Releases are published by GitHub when the maintainer merges a version bump (the
   `release` job in `build.yml`); the assistant never tags or releases by hand.
3. **Independent review.** Each pull request that changes code is reviewed by an agent that
   did not write it. Findings go on the pull request, most severe first, before the
   maintainer reviews. Fixes go in a separate commit that names the findings.
4. **Build on GitHub.** `.github/workflows/build.yml` builds every pull request on Windows
   with the in-box compiler. Nothing merges unless it passes (the maintainer checks; `main`
   has no branch protection).
5. **Replace, do not stack.** When existing code is in the way, change or remove it; do not
   add an override on top.
6. **One change, one purpose.** No pull request mixes features. Commit messages state
   cause, fix and tests.
7. **Diagnose before fixing.** State the cause found in the code or a log; when it cannot
   be found, ask for the exact output needed (one command block) instead of guessing.

## Workflow

Issue (the template sets `type:`) → design approved → branch from `main` (`feat/…`,
`fix/…`, `docs/…`, `chore/…`) → commits → pull request with `Closes #n` → independent
review (code changes) → maintainer tests on Windows and merges; a version bump publishes the
release.

- Before changing a module, read it and correct its section in `docs/architecture.md` in
  the same pull request. The module map names methods, not line numbers.
- `docs/behaviour.md` is the hand-test list. An issue's tests and its pull request name the
  checks they touch (A3, F1, …); a change in behaviour updates its check in the same pull
  request.
- `docs/glossary.md` defines the app's words (Mirror, DeX, layout, the reach steps R1–R6).
- A pull request handed to the maintainer for testing comes with the direct link to its
  build artifact (the run's Artifacts section).
- Every mention of a pull request or issue to the maintainer carries its link and a short
  reminder of what it is about, e.g. "[issue #8](…/issues/8), the saved layout growing at
  each save". Never a bare number.

## Build and check

| Where | Command | Notes |
|---|---|---|
| Windows | `build-gui.bat` | In-box .NET Framework 4 `csc`; continues into `build-msi.bat` when WiX v5 is installed |
| Linux | `bash build-gui.sh` | Mono `mcs` (`mono-devel` or `mono-complete`) |
| GitHub | `build.yml` | Every pull request; exe and MSI as workflow artifacts; lines added and removed in the run summary, for information. After a merge into `main`, the `release` job publishes a new version |

The app runs on Windows, and on Linux with Mono (`README.md`). Runtime tests are the
maintainer's, on the Windows work PC, against the test list in the issue.

## Conventions

- Version: `AppVersion.GuiVersion` in `scrcpy-gui.cs` is the only place; the assembly
  attributes and the window title derive from it. Every change that ships adds a
  `CHANGELOG.md` entry (the release notes; with no entry for the version, nothing is
  published) and updates `README.md` where the user sees a difference.
- Line endings: `scrcpy-gui.cs` is CRLF, `FileExplorer.cs` is LF. Keep each as it is;
  converting one rewrites every line.
- scrcpy flags tied to a setting are passed only when the setting differs from scrcpy's
  default, so older scrcpy versions never see them. There is no version check.
- Commands given to the maintainer are for Windows PowerShell, run from the app folder,
  with `.\adb.exe`. Binary output (screencap) goes through `cmd /c` redirection.
- The work PC has no git, and releases need none: merging a version bump publishes them.
- Every mention of a pull request or issue to the maintainer carries its link and a short
  reminder of what it is about, e.g. "[issue #8](…/issues/8), the saved layout growing at
  each save". Never a bare number.

## Session notes

- GitHub GraphQL is not available from these sessions (checked 2026-12-18): open pull
  requests with `gh api repos/jacques-devOPS/scrcpy-gui/pulls -f title=… -f head=… -f base=main`.
- Creating releases and pushing tags is refused from these sessions ("not permitted for
  this session type", 2026-12-24), and build artifacts cannot be downloaded; the `release`
  job publishes releases on GitHub instead.
