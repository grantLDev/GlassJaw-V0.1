# GlassJaw — AI Opponent Spec

## Scope reminder
V1.0 needs "a small, but playable game where you and an AI opponent
fight." The AI does not need to be sophisticated — it needs to be
non-static, readable, and threatening enough to make guard/head movement
matter. Do not over-invest here relative to the physics-driven punch and
camera systems, which are the actual point of the project.

## Progression across versions (see `01-version-roadmap.md` for full context)
- **V0.5 — Reactive skeleton.** Holds a guard stance, reacts to incoming
  punches by absorbing/blocking per-stance, does not attack. Occasionally
  shifts guard stance. This alone is enough to stress-test the hit/zone
  system against a moving target and real physics contact.
- **V0.6 — Basic offense.** Adds a simple decision loop:
  1. Check range to player.
  2. Read player's current guard stance.
  3. Choose a rough target zone and strike direction that's plausible
     given range (e.g. no long, looping strikes at close range) and
     ideally targets a zone left open by the player's guard.
  4. Drive the **same physics-based fist rig** the player uses toward that
     target — via synthesized input to the same `FistController`
     component, or direct force/torque application that mirrors what
     player mouse input would produce — so the game's physics and damage
     rules apply identically to both fighters. Don't build a separate "AI
     damage system," and don't give the AI a shortcut that computes
     force/type directly instead of going through the physics rig.

  Because there's no punch "type" to select in this system (see
  `02-punch-system.md`), the AI's decision loop should think in terms of
  target zone and rough strike direction/intensity, then let the same
  physics simulation that governs the player's strikes produce the actual
  path and force. This keeps the AI's punches genuinely variable too,
  rather than looking like the same three canned swings on repeat.
- **V0.9 — Variation pass.** AI varies aggression/pacing (e.g. alternating
  between pressing forward and circling, occasional feints or pauses)
  enough that fights don't feel like the same script every time. This can
  be as simple as a weighted random state machine (aggressive / neutral /
  defensive) that shifts based on the AI's own fatigue/damage — reusing
  the same fatigue/damage system as the player is both simpler to build
  and thematically correct (the AI should get tired and hittable too).

## AI should use the same rules — and the same physics — as the player
The AI fighter should be a `Fighter` (see `07-unity-project-structure.md`)
with the same damage/fatigue/KO systems as the player, and its strikes
should be produced by the same physics-driven fist rig — the only
difference is what drives that rig's input (a decision loop instead of
mouse deltas). This keeps balancing sane: you're tuning one physics-based
combat system, not two parallel ones (a player physics system and a
separate AI formula system) that can drift out of sync.

## Minimum viable AI "strike generation"
The AI doesn't need to simulate a mouse gesture pixel-for-pixel. It can
directly select:
- A target zone
- A rough strike direction/approach vector
- An intensity value (how hard it's committing to the strike)

...and feed those as synthesized input into the same `FistController`
pipeline the player's mouse input drives, so the resulting path, speed,
and impact force come out of the identical physics simulation. This keeps
the AI cheap to build while guaranteeing consistent rules and genuinely
variable-looking strikes.

## Difficulty/telegraphing
Since the player has "little room for error" on defense, the AI's strikes
should be at least somewhat readable/telegraphed (a visible windup phase
before the physics rig accelerates toward the target) so defense feels
skill-based rather than random — this is a tuning lever, not a fixed
number, but flag it explicitly during implementation so it doesn't get
skipped.