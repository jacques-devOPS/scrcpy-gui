# Roadmap

Work planned for scrcpy GUI. Every item is a GitHub issue; the issue is where details and
decisions live. One branch and one pull request per issue; the pull request says `Closes #n`,
so merging it closes the issue. Method: `CLAUDE.md`.

**Feature freeze** until phase 4 is done (#13). Bug fixes only, and only on approved designs.

## Phase 1. Repository and process

| Item | Status |
|---|---|
| Working method, templates, build on GitHub, module notes | done (PR #5) |
| Link and describe every pull request or issue mentioned | #10 open |

## Phase 2. Document, no code

| Item | Status |
|---|---|
| Behaviour list, module map, glossary | #14 (this pull request) |
| Maintainer marks every check in `docs/behaviour.md`; wrong and unsure ones become issues | after merge |

## Phase 3. Cleanup

Each pull request removes more lines than it adds. Items from `docs/architecture.md`,
"Found while reading".

| Item | Status |
|---|---|
| Remove unused and unreachable code; stale header | to design |
| Every empty `catch { }` logs or says why it is safe | to design |

## Phase 4. Refactor

One seam per pull request, no behaviour change, each tested against `docs/behaviour.md`.

| Item | Status |
|---|---|
| One way to run adb and scrcpy, replacing the five | to design |
| Split `scrcpy-gui.cs` by area; Windows-only calls behind one interface | to design |
| Break up the methods over 60 lines | to design |

## Bugs waiting for the cleaned code

| Item | Status |
|---|---|
| DeX does not open after Save layout when Flex is on | #11 (PR #12 on hold) |
| Saved layout grows a little at each save and reopen | #8 |

## Done before the plan

| Item | Status |
|---|---|
| Crop region drawn on a screenshot | done (PR #2) |
| Saved layout for DeX windows | done (PR #6) |
| Files opens at once and reaches the phone like Mirror does | done (PR #7) |
