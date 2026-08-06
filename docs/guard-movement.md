# GlassJaw — Movement, Guard & Head Movement Spec

## Ring movement (WASD)
- Unity `CharacterController`, kinematic — no momentum, no acceleration
  curves the player has to fight. Move at a fixed speed in the input
  direction, relative to camera facing.
- No stamina cost tied to movement itself. Movement is "free" — the only
  thing that costs the player anything is punching (see
  `05-damage-fatigue-ko.md` for fatigue). Movement velocity does,
  however, feed into punch force as body momentum — see
  `02-punch-system.md` — so movement is "free" in terms of cost, but not
  irrelevant to combat.
- Movement should remain available during guard stances and head movement
  without restriction, unless playtesting shows a specific stance should
  slow movement slightly for balance (e.g. Philly shell being more
  stationary/reactive by nature). Treat this as a tunable, not a rule.

## Guard system
**Decision: guard is toggled by keyboard**, not mouse — this keeps both
mouse buttons free and dedicated to driving the physics-based fists at all
times, which is important since the punch system already uses 100% of
mouse input.

- Three stances: **Philly shell**, **high guard**, **low guard**.
- Bind to three keys (e.g. `1`, `2`, `3`, or `Q`/`E`/`Shift` — pick
  whatever's reachable alongside WASD without hand-repositioning; this is
  worth a quick playtest before committing).
- Consider whether guard is a **toggle** (press once, stays until changed)
  or a **hold** (must hold the key to maintain the stance, releases to a
  neutral/tired default). A toggle is simpler and matches "guard is your
  resting state," which fits the fatigue design (see below) — recommended
  default, but flag as a tuning decision.
- Each stance should meaningfully change:
  - Which zones are protected vs. exposed (Philly shell shoulder-rolls
    straights but is weaker to body shots, high guard protects
    head/jaw but opens the body, low guard protects the body but opens
    the head — standard boxing logic, adjust to taste).
  - Where the physics rig's rest pose places the fists, which changes the
    starting position — and therefore the available travel and angle — of
    the next strike (see `02-punch-system.md`: because strikes are fully
    physics-driven, a different starting pose genuinely changes what paths
    are reachable, not just what animation plays).

## Head movement
- Layered independently of guard — a player should be able to slip or duck
  regardless of current stance.
- Suggested input: since WASD is movement and both mouse buttons drive the
  physics fists, head movement likely needs its own key(s) — e.g. holding a
  modifier (`Ctrl`/`Alt`) + a directional key for slip left/right, or a
  dedicated duck key. Avoid overloading WASD itself (e.g. don't make
  "tap A twice" mean slip-left — too fiddly given how much is already
  happening with the mouse).
- Head movement should have a brief window of vulnerability/commitment
  (can't spam-slip infinitely) so it's a real decision, not a free
  dodge-everything button — consistent with the "little room for error"
  pillar.

## Why this split works
Movement (WASD) stays completely free of cognitive load — it's just
positioning, though its velocity quietly feeds punch momentum. Guard
(keyboard toggle) is a deliberate, low-frequency decision — you pick a
stance and live with its trade-offs, including how it repositions the
physics rig's rest pose. Head movement is a reactive, higher-frequency
decision layered on top. Punching (mouse, fully physics-driven) is the
highest-skill, highest-frequency layer. Each input channel maps to a
different decision cadence, which is what keeps the overall control scheme
simple despite having a lot of systems running at once.

## Open tuning questions
- Exact key bindings for guard stances and head movement (needs a quick
  hands-on pass — this is really a UX decision, not a design one).
- Toggle vs. hold for guard.
- Whether any stance imposes a minor movement-speed penalty.
- How much a stance's rest pose should differ in reachable strike angles
  from the physics rig, without making a stance feel like it's blocking
  the player's own offense.