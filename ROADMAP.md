# Roadmap

The plan for scrcpy GUI, in order. The plan itself is
[issue #13](https://github.com/jacques-devOPS/scrcpy-gui/issues/13); open work and its
status live in the [GitHub issues](https://github.com/jacques-devOPS/scrcpy-gui/issues).
Method: `CLAUDE.md`.

**Feature freeze** until phase 4 is done. Bug fixes only, and only on approved designs.

1. **Repository and process.** Working method, templates, build on GitHub.
2. **Document, no code.** Behaviour list, module map, glossary. The maintainer marks every
   check in `docs/behaviour.md`; wrong and unsure ones become issues.
3. **Cleanup.** Items from `docs/architecture.md`, "Found while reading": remove unused and
   unreachable code and the stale header; every empty `catch { }` logs or says why it is
   safe.
4. **Refactor.** One seam per pull request, no behaviour change, each tested against
   `docs/behaviour.md`: one way to run adb and scrcpy, replacing the five; split
   `scrcpy-gui.cs` by area, with Windows-only calls behind one interface; break up the
   methods over 60 lines.

Bugs that wait for the cleaned code stay open as issues until phase 4 is done.
