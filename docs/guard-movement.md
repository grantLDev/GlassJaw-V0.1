# GlassJaw — Movement, Guard & Head Movement Spec

## Two layers: input-driven footwork, physics-reactive body
Movement now has two distinct layers that work together:

1. **Footwork (input layer):** WASD-driven positioning, still simple and
   easy to control — the player never has to manage momentum or
   acceleration directly.
2. **Body (physics layer):** the fighter's torso, hips, and legs are
   driven by an **active ragdoll** — joint motors constantly pulling the
   body toward a target pose (standing guard, mid-footstep) — so that
   getting hit or thrown off balance physically disturbs the body in
   real time, then the body recovers back toward that target pose. This
   is on top of the existing physics-driven arms (`02-punch-system.md`),
   not a replacement for them — the whole fighter is now physically
   reactive, arms and body both.

Practically, this means: **you still need a base footwork/guard animation
(or a simple procedural IK walk cycle) to drive the target pose** — the
physics layer does not eliminate the need for locomotion animation. What
it eliminates is *reaction* animation: stumbles, off-balance staggers,
hit-reaction poses. Those emerge from real impulses hitting the ragdoll
joints rather than being hand-authored. See "Unity implementation notes"
below for the mechanism.

## Ring movement (WASD) — realistic bare-knuckle pacing
- Movement is deliberately **slower and less flashy** than an arcade
  brawler's footwork — closer to real bare-knuckle/boxing pacing than
  fast strafing. This is a pacing/feel decision, not just a number: the
  intent is that positioning feels weighty and consequential, matching
  the "brutal, a little unpredictable" combat pillar rather than reading
  as a twitch-shooter dodge.
- Input drives a **target velocity** for the fighter's root (hips), still
  simple and readable for the player — no momentum or acceleration curve
  the player has to fight, consistent with the original intent. What's
  new is that this target velocity is now what the active ragdoll's root/
  hip joint motor is trying to achieve, rather than directly moving a
  kinematic `CharacterController`. The player's input is still "free" and
  effortless; the physics layer is what makes the resulting motion look
  and react like a real body.
- No stamina cost tied to movement itself. Movement is "free" in terms of
  cost — the only thing that costs the player anything is punching (see
  `05-damage-fatigue-ko.md` for fatigue). Movement velocity still feeds
  into punch force as body momentum, per `02-punch-system.md`.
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
  - The active ragdoll's target pose for the torso/upper body — a
    different guard should visibly change posture (weight distribution,
    shoulder position), not just fist position, since the whole body is
    now physically simulated.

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
  pillar. Mechanically, a slip/duck is just a temporary change to the
  active ragdoll's target pose for the head/torso — the body physically
  moves toward that new target, so a slip has real weight and recovery
  time rather than snapping instantly.

## Balance and off-balance reactions
- Every landed hit applies a real physics impulse to whatever body part
  it struck, via the active ragdoll's joints — this is the mechanism that
  produces stumbles, twists, and staggers without any hand-authored
  reaction animation. See `05-damage-fatigue-ko.md` for how this
  interacts with damage/fatigue, and `07-unity-project-structure.md` for
  the component breakdown.
- Being knocked off-balance should temporarily reduce the player's own
  footwork and strike control proportional to how far the body has
  deviated from its target pose (harder to move cleanly or throw a
  precise strike while physically stumbling) — this is a natural
  consequence of the physics layer, not a separate scripted penalty, but
  it's worth flagging explicitly so it isn't accidentally overridden by
  input handling that ignores current ragdoll deviation.
- This is distinct from the full KO ragdoll transition (`05-damage-fatigue-ko.md`)
  — off-balance reactions are the active ragdoll temporarily losing the
  fight against joint motors trying to recover; a KO is those motors
  releasing entirely.

## Why this split works
Footwork (WASD) stays simple and low-effort for the player to input, and
paced like real bare-knuckle boxing rather than an arcade dodge. Guard
(keyboard toggle) is a deliberate, low-frequency decision — you pick a
stance and live with its trade-offs, including how it repositions both the
fist rig and the body's target pose. Head movement is a reactive,
higher-frequency decision layered on top, now with real physical weight.
Punching (mouse, fully physics-driven) is the highest-skill,
highest-frequency layer. Underneath all of it, the active ragdoll body
means everything the player and AI do has a physically consistent,
reactive result — the input layer stays simple even though what's
happening underneath is a full physics simulation.

## Unity implementation notes
- The fighter's root/hips should be driven by a `Rigidbody` (or a
  `CharacterController` feeding target values into the ragdoll's root
  joint) rather than a purely kinematic controller, so that impacts can
  actually move it.
- Each major body part (torso, upper/lower legs, head) should be a
  `Rigidbody` connected via `ConfigurableJoint`s, each with a joint drive
  (PD controller) continuously pulling toward a target local rotation
  supplied by a base animation or simple IK footwork cycle. **With a
  rigged Mixamo skeleton, generate the starting Rigidbodies/colliders
  via Unity's Ragdoll Wizard on the existing bone hierarchy, then convert
  the wizard's default `CharacterJoint`s to `ConfigurableJoint`s with
  drives** (per `01-version-roadmap.md` V0.2a/b) — don't build the joint
  hierarchy by hand from an empty scene. This is the same underlying
  technique as the physics-driven fist rig in `02-punch-system.md`,
  applied to the whole body — keep the two consistent in approach so
  they don't need two different physics tuning philosophies.
- On impact, apply the collision impulse directly to the struck body
  part's `Rigidbody`; do not intercept it and convert it into a
  triggered animation. Let the joint drives fight the impulse and recover
  naturally — that recovery *is* the reaction animation.
- Keep joint drive strength (how fast the body recovers toward its target
  pose) as a tunable per body part in a `ScriptableObject`, alongside the
  punch tuning values — a torso that recovers too fast will feel like it
  isn't really reacting to hits; too slow will feel floppy and
  uncontrollable. This will need significant playtesting to land.

## Open tuning questions
- Exact key bindings for guard stances and head movement (needs a quick
  hands-on pass — this is really a UX decision, not a design one).
- Toggle vs. hold for guard.
- Whether any stance imposes a minor movement-speed penalty.
- How much a stance's rest pose should differ in reachable strike angles
  from the physics rig, without making a stance feel like it's blocking
  the player's own offense.
- Overall footwork speed/pacing target — how much slower than an arcade
  baseline is "realistic bare-knuckle" without feeling sluggish or
  unresponsive.
- Joint drive recovery strength per body part, and whether it should
  itself degrade with fatigue (a tired fighter recovering balance more
  slowly is realistic, but needs to be tuned so it doesn't compound
  unfairly with existing fatigue penalties on strike output).