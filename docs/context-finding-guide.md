# GlassJaw — Context-Finding Guide (for Claude Code)

This repo has enough docs, scripts, and editor tooling that reading
everything before starting a task wastes context and slows the actual
work down. This doc is a lookup table: figure out what kind of task this
is, read only what that row says, then stop and start working.

If a task spans two rows, read both — but still not the rest.

## Always read first, every session
- `CLAUDE.md` (repo root) — ground rules and the "before doing anything"
  list. Small, load-bearing, never skip it.
- `docs/build-checklist.md` — current progress. Find the next unchecked
  item before reading anything else; it tells you which doc row below
  actually applies right now.

Everything past this point is task-dependent. Don't read a doc "just in
case" — if the checklist item doesn't point at it, it's not relevant yet.

## By task type

| You're about to... | Read | Skip |
|---|---|---|
| Implement the next checklist slice | The one spec doc the slice belongs to (see table below) | Every other spec doc, `version-roadmap.md`'s other versions |
| Fix a bug in existing code | The script itself + its one spec doc | Roadmap, unrelated system docs |
| Re-tune a system by feel | That system's spec doc, specifically its "Open tuning questions" section | Everything else — tuning is ScriptableObject values, not architecture |
| Decide scope/ordering for a whole version | `version-roadmap.md`, just that version's section | Individual spec docs until you've picked a slice |
| Understand *why* something is built a certain way | `project-overview.md` (design pillars) or a `*-decision.md` doc if one exists for that system | Spec docs — those describe *what*, not *why* |
| Wire a new script into the project | `unity-project-structure.md` — separation-of-concerns section only | Full folder listing if you already know where your script goes |
| Diagnose "why doesn't this build/setup pass work" | The specific `Assets/Scripts/Editor/GlassJaw/*.cs` pass involved, and its own report in `Logs/` | Other editor passes — they're independent and re-runnable |

## Spec doc → system map
Pick exactly one (or two, if the slice explicitly touches both):

| Doc | Covers | Don't read it for |
|---|---|---|
| `punch-system.md` | Physics-driven fist rig, force/momentum, impact resolution | Movement, camera, AI |
| `guard-movement.md` | WASD footwork, guard stances, head movement, active ragdoll | Punch physics, damage |
| `camera-spec.md` | First-person soft-lock + free-aim, later third-person mode | Anything not camera-related |
| `damage-fatigue.md` | Damage model, fatigue, KO | Punch mechanics themselves (that's `punch-system.md`) |
| `ai-opponent.md` | AI decision loop, guard/strike behavior | Player input handling |
| `unity-project-structure.md` | Folder layout, separation of concerns, event conventions | System-specific design intent |
| `feel-mech.md` | Cross-cutting "why physics not animation-state" philosophy | Implementation specifics of any one system |

## Decision docs
Files named `*-decision.md` (e.g. `fist-rig-approach-decision.md`) record
a specific architectural choice that was evaluated and closed — read one
only when you're touching the exact system it covers, or reopening the
decision because its stated "reopen if..." condition triggered. They are
not general background reading.

## What NOT to do
- Don't read `version-roadmap.md` end-to-end for a single-slice task —
  it's for planning a version, not implementing one checklist line.
- Don't read every doc in `docs/` "to be safe." If the checklist item and
  its one mapped doc don't mention something, it's out of scope for the
  current slice by design — `CLAUDE.md` says not to build ahead of the
  current milestone.
- Don't re-derive project history from git log when a `*-decision.md` doc
  already states the decision and its reasoning.
- Don't open `Logs/*.txt` reports from unrelated editor passes — each
  pass's report only describes that pass's own last run.

## When this guide itself might be wrong
Docs drift from code. If a doc's description of a script contradicts what
you read in the actual `.cs` file, trust the code and flag the mismatch —
don't silently follow a stale doc.
