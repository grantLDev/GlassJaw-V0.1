# GlassJaw — Damage, Fatigue & KO Spec

## No bars, ever
Health and stamina are never shown as numbers or bars, in the final build
or in any UI the player sees. Debug numbers are fine during development
(see V0.1–V0.4 in the roadmap) but should be stripped or hidden by the time
a version is meant to feel like "the game."

## Damage model
- Damage is computed per-hit from **impact force × zone multiplier**.
- Impact force comes directly from the physics-driven fist rig's state at
  the moment of collision — velocity, effective mass, and Unity's
  collision impulse data — not from a pre-derived formula based on speed,
  extension, or punch type (see `02-punch-system.md`: there is no punch
  "type" in this system, by design). The physics simulation is the force
  calculation.
- Zone multiplier: critical zones (jaw, temple, back of head, liver) score
  much higher than body/arm zones. Getting the multiplier gaps right is a
  balancing task, not an architecture task — start with a rough 3–5x gap
  between critical and non-critical zones and tune from playtesting.
- Damage accumulates per-fighter as an internal value (not shown to the
  player) representing cumulative punishment taken.

## Diminishing capacity over time
- As accumulated damage rises, a fighter's effective "toughness" drops —
  they can absorb less force before triggering a KO check. This is what
  makes a fight feel like it's *building toward* a finish rather than
  being a coin-flip at any moment.
- This should be a smooth curve, not a hard threshold — e.g. KO
  probability/threshold shifts gradually as accumulated damage rises,
  rather than the fighter being "fine" until a cliff edge.

## Balance (separate from damage and fatigue)
- With the whole body now an active ragdoll (see `03-guard-and-movement.md`),
  every landed hit applies a physics impulse to the struck body part, which
  the body's joint motors then fight to recover from. This produces
  stumbles, twists, and off-balance staggers automatically — there is no
  separate "trigger a stumble animation" system to build or maintain.
- Track a lightweight `balance_deviation` value per fighter — how far the
  active ragdoll currently is from its target pose — purely as a signal
  other systems can read (e.g. reduced strike/footwork control while
  badly off-balance, per `03-guard-and-movement.md`). This is a read-only
  reflection of the physics state, not a value that itself drives the
  reaction — the physics is the reaction; this is just exposing it for
  other systems to react to.
- Balance recovery (joint drive strength) should degrade somewhat with
  fatigue, matching real boxing — a tired fighter stays off-balance
  longer after being hit. Tune this carefully against the existing
  fatigue-to-force degradation so the two don't compound into an
  unrecoverable spiral too early in a fight.

## Fatigue (separate from damage)
- Fatigue rises from the fighter's own punch output — throwing a lot of
  punches in a short window raises fatigue, independent of whether those
  punches land.
- Fatigue is shown entirely via **progressive vignette** closing in on the
  screen as fatigue rises. No number, no bar — the vignette *is* the
  stamina bar, just diegetic.
- Fatigue should also degrade the physics rig's force output (e.g. reduced
  joint drive strength, added damping/drag on the limb) so a tired
  fighter's identical mouse input produces a physically weaker strike —
  this naturally discourages spam without needing an explicit stamina gate
  on input, since the degradation is a physics property, not a scripted
  penalty applied after the fact.
- Fatigue should recover slowly over time when not punching (standard
  boxing pacing logic — rest to recover).

## KO condition
- A KO check triggers specifically on a **clean critical-zone hit**
  (jaw, temple, back of head, liver), not from cumulative body damage
  alone. Cumulative damage lowers the threshold a critical hit needs to
  clear, but body/arm damage should not be able to KO on its own — this
  matches the brief that "a real KO requires some kind of clean strike to
  a critical area."
- "Clean" is a physics property here, not a gesture-quality score: a
  glancing hit produces low relative impact velocity/impulse at the
  contact point, while a solid, well-connected hit produces high impact
  velocity — the simulation itself distinguishes clean from glancing, the
  same way it distinguishes every other aspect of a strike.
- On KO trigger: freeze input, **release the active ragdoll's joint
  drives** (the same joints that were fighting to maintain balance and
  guard pose throughout the fight) rather than triggering a separate
  ragdoll system — the fighter simply stops actively holding themselves
  up, and gravity/existing momentum takes over. Because the body was
  already a live physics simulation throughout the fight, the KO reaction
  is continuous with everything that led up to it by construction, not a
  separate system bolted on at the end. Transition to fight-end state
  (see roadmap V0.8).

## Suggested internal values per fighter (not shown to player)
- `accumulated_damage: float` — rises with every landed hit, weighted by
  zone and physics-derived impact force.
- `fatigue: float` — rises with punch output, decays over time when idle.
- `ko_threshold: float` — derived from `accumulated_damage`; the impact
  force a critical hit needs to exceed to trigger a KO, shrinking as
  damage rises.
- `balance_deviation: float` — read-only signal reflecting how far the
  active ragdoll currently is from its target pose; consumed by
  `03-guard-and-movement.md`'s footwork/strike-control degradation, not
  authoritative over the physics itself.

Keep these as serialized fields on the fighter's `MonoBehaviour`/
`ScriptableObject` data so they're easy to tune live during playtesting
without touching the physics rig code in `02-punch-system.md`.