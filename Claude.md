# CLAUDE.md

## Project
GlassJaw — a boxing game in Unity (C#), first-person by default with a
third-person soft-lock camera mode introduced in a later phase (see
`docs/01-version-roadmap.md`). Player controls each fist individually by
drawing punches with the mouse (left mouse = left fist, right mouse = right
fist). Every strike is fully physics-driven — there is no punch archetype
classification or canned animation selection; the path, speed, and force of
a punch are an emergent result of how the player moves the mouse, exactly
like Half Sword. No health/stamina bars — everything is communicated
through feel (vignette, physics reactions, camera). Fights end in a KO; the
player can restart.

## Before doing anything
1. Read `docs/claude-documents/00-project-overview.md` for the design
   pillars — do not violate these when implementing or suggesting changes.
2. Read `docs/grant-documents/build-checklist.md` to see current progress
   and what the next unbuilt slice is.
3. Read the specific doc relevant to the current task:
   - `docs/claude-documents/02-punch-system.md` — physics-driven punch
     input, force/momentum, impact resolution
   - `docs/claude-documents/03-guard-and-movement.md` — WASD movement,
     guard, head movement
   - `docs/claude-documents/04-camera-system.md` — first-person soft-lock +
     free-aim camera, and the later third-person soft-lock mode
   - `docs/claude-documents/05-damage-fatigue-ko.md` — damage, fatigue, KO
   - `docs/claude-documents/06-ai-opponent.md` — AI opponent behavior
   - `docs/claude-documents/07-unity-project-structure.md` — scene/script
     organization

## Ground rules
- **Work in small slices.** Implement only the specific slice given in the
  prompt, not a whole version at once. Don't build ahead of the current
  milestone in `build-checklist.md`.
- **No UI bars.** Never add a health bar, stamina bar, or numeric HUD
  element to a non-debug build. Fatigue/damage state is shown through
  vignette and physical feedback only.
- **Punches are physics, not animation states.** Never introduce a punch
  "type" classifier that locks a strike into a canned path or a fixed
  force formula. Force and trajectory should come out of the physics
  simulation (rigidbody/joint velocities, mass, drag) reacting to mouse
  input and body momentum — see `02-punch-system.md`.
- **Follow `07-unity-project-structure.md`'s separation of concerns**,
  especially: punch-gesture input (player) and punch resolution (shared
  player/AI) are separate scripts/components; camera logic doesn't
  directly consume the same mouse-delta state the punch system uses.
- **Tuning values go in ScriptableObjects / serialized fields**, not
  hardcoded constants — this project gets re-tuned constantly by feel.
- **If a doc is ambiguous or flags an "open tuning question,"** don't
  silently pick an answer — implement the most reasonable default, but
  call it out clearly in your response so it can be resolved through
  playtesting.
- **Don't touch systems outside the current slice's scope**, even if you
  notice something else that could be improved — flag it instead.

## After making changes
- Summarize what was changed and which slice/checklist item it corresponds
  to.
- Note any new open tuning questions that came up during implementation.
- Do not commit or push to git — that happens manually after playtesting.