# Working on scrcpy GUI

Instructions for the assistant working in this repository. The same method as
jacques-devOPS/rmfakecloud (`docs/rebuild-plan.md` there).

scrcpy GUI is a personal project used on a work PC in a production environment: no
homelab hostnames or addresses in code, docs, issues or commits; nothing that an endpoint
or security policy would flag (no new runtime, no listening port, no download outside the
scrcpy/adb releases the app already fetches).

## Rules

1. **Design first.** Every change starts as an issue: what the user sees, the approach,
   files touched, what is removed, line budget, tests. The maintainer approves it before
   code is written.
2. **The maintainer merges.** Pull requests are opened, never merged, by the assistant.
   Releases and tags are made by the maintainer.
3. **Line budget.** Each design states a budget for added lines in `*.cs` (docs not
   counted). A pull request over budget is stopped, the design revised and the maintainer
   asked to approve the new budget. Consolidation must remove more lines than it adds.
4. **Independent review.** Each pull request is reviewed by an agent that did not write it.
   Findings go on the pull request, most severe first, before the maintainer reviews.
   Fixes go in a separate commit that names the findings.
5. **Build on GitHub.** `.github/workflows/build.yml` builds every pull request on Windows
   with the in-box compiler. Nothing merges unless it passes (the maintainer checks; `main`
   has no branch protection).
6. **Stop rule.** If a fix needs a workaround (a special case, a timing delay, a retry
   loop, waiting for a window as a timing guard), stop and revise the design instead.
   Reading window titles to list sessions is the app's design, not a workaround.
7. **Replace, do not stack.** When existing code is in the way, change or remove it; do not
   add an override on top.
8. **One change, one purpose.** No pull request mixes features. Commit messages state
   cause, fix and tests.

## Workflow

Idea → issue (template sets `type:`; add one `area:` label) → design approved → branch from `main`
(`feat/…`, `fix/…`, `docs/…`, `chore/…`) → commits → pull request with `Closes #n` →
independent review → maintainer tests on Windows and merges → maintainer releases.

- Before code, read the modules involved and add or correct their section in
  `docs/architecture.md` in the same pull request, with the commit read at.
- Diagnose before fixing. State the cause found in the code or a log; when it cannot be
  found, ask for the exact output needed (one command block) instead of guessing.
- Track work in `ROADMAP.md`: every item is an issue.
- Use the words in `docs/glossary.md`, with those meanings, in code comments, docs, issues
  and replies. A new term is added there first.
- `docs/behaviour.md` is the hand-test list. A pull request names the checks it touches;
  a change in behaviour updates the check in the same pull request.

## Build and check

| Where | Command | Notes |
|---|---|---|
| Windows | `build-gui.bat` | In-box .NET Framework 4 `csc`; continues into `build-msi.bat` when WiX v5 is installed |
| Linux | `bash build-gui.sh` | Mono `mcs` (`mono-devel` or `mono-complete`); compile check only |
| GitHub | `build.yml` | Every pull request; exe and MSI as workflow artifacts; added-line count in the run summary, compared with the budget by hand |

The app itself only runs on Windows. Runtime tests are the maintainer's, on the work PC,
against the test list in the issue.

## Conventions

- Version: `AppVersion.GuiVersion` in `scrcpy-gui.cs` is the only place; the assembly
  attributes and the window title derive from it. Every change that ships adds a
  `CHANGELOG.md` entry and updates `README.md` where the user sees a difference.
- Line endings: `scrcpy-gui.cs` is CRLF, `FileExplorer.cs` is LF. Keep each as it is;
  converting one rewrites every line and breaks the line count.
- scrcpy flags tied to a setting are passed only when the setting differs from scrcpy's
  default, so older scrcpy versions never see them. There is no version check.
- Commands given to the maintainer are for Windows PowerShell, run from the app folder,
  with `.\adb.exe`. Binary output (screencap) goes through `cmd /c` redirection.
- The work PC has no git: release steps go through the GitHub website.

## Session notes

- GitHub GraphQL is not available from these sessions: open pull requests with
  `gh api repos/jacques-devOPS/scrcpy-gui/pulls -f title=… -f head=… -f base=main`.
- Creating releases and pushing tags is refused from these sessions.
