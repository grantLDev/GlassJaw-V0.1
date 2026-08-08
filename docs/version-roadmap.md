# GlassJaw — Version Roadmap (V0.1 → V1.1)

Each version should be a runnable Unity scene. Don't build systems out of
order — later versions depend on earlier ones being solid, especially the
physics-driven punch rig (V0.1) and the first-person camera (V0.7), which
are the two highest-risk systems to get feeling right. The third-person
camera mode (V1.1) is intentionally last — it should only be attempted once
the first-person combat loop is fully proven, since it reuses that same
soft-lock logic from a different rig.

## V0.1 — Movement & Physics Fist Prototype
- WASD ring movement: input drives a target velocity/pose, readable and
  effortless for the player — no momentum or acceleration curve to fight.
  Pacing should read as realistic bare-knuckle footwork, deliberately
  slower and less flashy than an arcade baseline (a rough tuning pass now
  is fine; this gets refined in V0.2 alongside the active ragdoll body).
- Left mouse = left fist, right mouse = right fist.
- Core physics-driven limb rig: mouse-down attaches the fist/arm to a
  physics target (rigidbody + joint, or physics-driven IK) that mouse
  deltas move in real time. **With a rigged Mixamo skeleton available,
  build this directly on the actual hand/forearm bones** (add the
  Rigidbody/joint to the existing bone transforms) rather than a
  separate placeholder — no need to prototype the fist rig on throwaway
  geometry first. No classification step — the limb goes where the mouse
  drives it, at whatever speed the input produces.
- No opponent, no damage, no guard, no active ragdoll body yet — this
  version is scoped to movement + arm physics only. This version exists
  purely to prove the physics-driven strike feels good and controllable
  in isolation — this is the single highest-risk system in the project,
  closely modeled on Half Sword's arm physics.
- Debug HUD: live readout of fist velocity, limb-target distance/tension,
  and current applied force — needed to tune the rig by feel, not just by
  code review.

## V0.2 — Active Ragdoll Body, Guard & Head Movement
This is the second highest-risk system in the project after the fist rig,
and it's easy to underestimate because it reads as one checklist line.
It isn't one step — it's six. **Having a rigged Mixamo skeleton already
removes some of this work** (bone hierarchy, mesh, proportions are done,
and Unity's built-in Ragdoll Wizard can auto-generate colliders/joints
from that hierarchy), but it doesn't remove the hardest part: the wizard
produces a *passive* ragdoll (limp, no self-righting), and this project
needs *active* joints (motorized, self-correcting toward a target pose).
That conversion — and the tuning that comes with it — is still real work.
Build and test the body in ascending order of complexity below; don't
attempt full active-ragdoll tuning in one pass. Each sub-slice should be
independently playable/testable before moving to the next, same as every
other slice in this roadmap.

### V0.2a — Ragdoll Wizard Setup & Passive Verification
- Import the Mixamo rig with **Humanoid** rig type (not Generic) in
  Unity's import settings — this is required for the Ragdoll Wizard and
  keeps the door open for the Animation Rigging package later if needed.
- Run Unity's Ragdoll Wizard (`GameObject > 3D Object > Ragdoll...`) on
  the humanoid bone hierarchy to auto-generate `Rigidbody`s, colliders,
  and `CharacterJoint`s for each bone. Expect to manually fit/resize a
  few auto-generated colliders — Mixamo proportions don't always produce
  clean collider bounds out of the box.
- Verify the **passive** setup before touching any motor/drive code: with
  no joint drives active, dropping the rig from a height or shoving it
  should produce a believable limp collapse/tumble. This confirms mass
  and collider setup is sane before adding the harder active layer on
  top of it.
- **Milestone check:** the passive ragdoll falls and tumbles convincingly
  under gravity and impact — not the active system yet, just proof the
  physical setup (colliders, masses, joint limits) is correct.

### V0.2b — Convert to Active Joints: Torso First
- Replace (or reconfigure) the wizard's `CharacterJoint`s with
  `ConfigurableJoint`s on the torso-to-hip connection specifically, and
  add a joint drive (PD controller) pulling the torso toward an upright
  target rotation. This is the actual new work the Mixamo rig doesn't
  give you for free — the wizard's joints are passive by default.
- Tune joint drive strength/damping until a push produces a lean/stumble
  that recovers on its own in a believable amount of time — this single
  joint is where most of the "does this feel floppy or stiff" tuning
  work happens; get it right here before converting the remaining
  joints on top of an unproven baseline.
- Debug HUD: joint deviation angle and time-to-recover readout.
- **Milestone check:** pushing the torso from different angles produces a
  visibly different, physically sensible stumble each time, with zero
  authored animation.

### V0.2c — Legs & Standing Balance
- Convert the hip/knee `CharacterJoint`s to `ConfigurableJoint`s with
  joint drives, same approach as V0.2b, for both legs.
- Extend the target-pose system so the legs step in the direction of WASD
  input. If a matching Mixamo walk-cycle animation is available for this
  rig, it's worth using as the target-pose source here instead of
  building a stepping target from scratch — the joint drives can aim at
  the animated pose each frame rather than a hand-coded one, which is
  less work and likely to look more natural. A simple two-phase
  alternating-step target is a fine fallback if no matching clip is used.
- **Milestone check:** the fighter can walk a full lap around the ring
  under its own physics without falling over, and survives a moderate
  push without collapsing (stumbles and recovers instead).

### V0.2d — Head & Full-Body Assembly
- Convert the remaining `CharacterJoint`s (head, and any arm joints not
  already handled by the V0.1 fist rig) to `ConfigurableJoint`s with
  drives.
- All parts now driven together as one `ActiveRagdollBody` component
  (see `07-unity-project-structure.md`), re-tuned as a whole rather than
  as isolated parts — joints interact with each other once assembled, so
  expect some re-tuning even if each part worked fine in isolation.
- Confirm the V0.1 fist rig and the new torso/leg/head drives don't fight
  each other where the arm joints connect to the torso — this is the
  first point where the two physics systems are actually part of the
  same connected skeleton.
- **Milestone check:** full-body push tests from the front, back, and
  each side all produce a believable stumble-and-recover from a standing
  idle pose. This is the point where "the active ragdoll body" as a
  system is actually done — V0.2e/f below are just input layered on top
  of it.

### V0.2e — Guard Stances
- Guard stances: Philly shell, high guard, low guard. Toggled via keyboard
  (e.g. 1/2/3, or a held key per stance — decide based on playtesting, see

  `03-guard-and-movement.md`).
- Fists now originate from the current guard's hand position, not a
  neutral idle — the fist rig's rest pose changes per stance, so strikes
  thrown from different guards genuinely travel different paths.
- The active ragdoll's torso target pose should visibly change per guard
  too (posture, weight distribution) — this is a target-pose change only,
  it should not require re-tuning the joint drives from V0.2b–d.
- **Milestone check:** switching guard visibly changes posture without
  breaking the balance recovery already proven in V0.2d.

### V0.2f — Head Movement
- Head movement (slip left/right, duck) layered independently of guard
  state, likely via a modifier key + mouse or WASD-adjacent input — needs
  its own decision, flagged in `03-guard-and-movement.md`.
- Implemented as a temporary target-pose change for the head/torso (same
  mechanism as guard stances in V0.2e), with a brief vulnerability/
  commitment window so it can't be spammed.
- **Milestone check:** guard and head-movement input don't fight with
  each other or with the physics-driven fist rig; a slip/duck has real
  physical weight and recovery time rather than snapping instantly.

## V0.3 — Hit Volumes & Damage Model
- Static heavy-bag-style dummy with hit zone colliders: jaw, temple, liver,
  back of head, body, arms.
- Impact force read directly from the fist rigidbody's velocity/mass at
  the moment of collision (Unity's physics collision data), not a derived
  formula — the simulation itself is the force calculation.
- Damage formula: impact force × zone multiplier (critical zones weighted
  heavily above body/arm zones). Output to debug numbers only — no visible
  bar.
- Build the "diminishing capacity" curve now, even against a static dummy,
  so it's tunable before an AI opponent adds noise.

## V0.4 — Fatigue & Feel Systems
- Progressive vignette driven by punch output rate (spam punches → fatigue
  rises → vignette closes in). No numeric stamina exposed anywhere, not
  even in debug — force yourself to tune it by feel.
- Fatigue reduces the physics rig's force output (e.g. lower joint drive
  strength / damping on the limb), creating a natural pacing mechanic
  without a bar.
- First pass on impact feedback: camera shake, hit-stop, breathing sway at
  high fatigue.

## V0.5 — Reactive AI Skeleton
- AI opponent holds a guard stance and reacts to incoming punches (block
  absorption per stance) but does not attack.
- Real hit detection against a moving, guarding target rather than a static
  dummy — stress-tests the zone/force system against genuine physics
  contact, not idealized dummy hits.
- AI occasionally shifts guard, which should meaningfully change what zones
  are open.

## V0.6 — AI Offense
- AI throws punches by driving the same physics rig the player uses,
  through synthesized "virtual mouse" input or direct force/torque
  application — not a separate scripted swing animation. This keeps the
  AI's punches obeying identical physics rules to the player's.
- Basic AI decision loop: range check → read player's guard → select a
  target zone and approximate strike direction → drive the rig toward it.
- Player must now actually defend — this is the first version where guard
  and head movement matter for survival, not just posture.

## V0.7 — First-Person Camera Aiming Layer
- Soft-lock: camera biases toward keeping the opponent framed without
  hard-locking rotation.
- Free aim: mouse movement past a drag threshold breaks soft-lock,
  letting the player aim precisely at a specific zone.
- This is the highest-risk integration point among the first-person
  systems — the camera and the physics-driven fist rig both read mouse
  motion, and they need to be reconciled so aiming and punching don't
  fight each other. See `04-camera-system.md` for the proposed separation
  of concerns.

## V0.8 — Critical Hits & KO State
- Critical-zone hits check against a KO threshold that factors in
  cumulative damage/fatigue (a fresh fighter needs a cleaner hit; a
  worn-down fighter goes down easier).
- Knockout reaction: release the active ragdoll's joint drives (the same
  ones maintaining balance/guard throughout the fight, per
  `03-guard-and-movement.md`) rather than triggering a separate ragdoll
  system — since the body has been physically simulated the whole fight,
  the KO reaction falls out of the existing system rather than being a
  new one.
- Fight-end state machine: freeze input, trigger KO sequence.

## V0.9 — Full Loop & AI Polish
- AI varies pacing/aggression enough to avoid feeling like a fixed script —
  doesn't need to be sophisticated, just non-static.
- Balancing pass across fatigue curve, damage curve, and KO thresholds,
  now that a full fight can happen start to finish.
- Guard and head movement tuned against a live, attacking AI.

## V1.0 — Playable Loop
- Restart flow: reset positions, fatigue, guard state, camera.
- Minimal win/lose feedback — the KO moment itself is the payoff, not a UI
  screen.
- Full input polish pass: physics-driven punches, first-person camera,
  guard, and head movement all need to feel like one coherent system by
  this point.
- Scope check: one fighter, one opponent, one ring, one fight, replayable.
  Resist adding content — V1.0 is about the loop feeling right, not about
  breadth.

## V1.1 — Third-Person Soft-Lock Camera Mode
- Only start this once V1.0's first-person loop is solid and well-tuned —
  this version reuses that soft-lock targeting logic, so a shaky
  first-person foundation will just carry its problems into a second
  camera mode.
- Add a third-person camera rig with the same soft-lock behavior as the
  first-person camera (biases toward keeping the opponent framed, drag
  threshold for free-aim override), positioned and framed appropriately
  for a third-person view of the fighter.
- The physics-driven fist rig should not need to change — mouse input
  still drives the same limb physics regardless of which camera mode is
  active. What changes is camera placement/framing and how free-aim
  offset is applied relative to that framing.
- Decide whether this is a player-facing toggle (menu/settings option) or
  a fixed mode for a specific context — flag as an open decision to
  resolve via playtesting.
- **Milestone check:** switching between first-person and third-person
  soft-lock feels like the same combat system viewed differently, not two
  different games.