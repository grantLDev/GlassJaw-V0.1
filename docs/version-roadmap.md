# GlassJaw — Version Roadmap (V0.1 → V1.1)

Each version should be a runnable Unity scene. Don't build systems out of
order — later versions depend on earlier ones being solid, especially the
physics-driven punch rig (V0.1) and the first-person camera (V0.7), which
are the two highest-risk systems to get feeling right. The third-person
camera mode (V1.1) is intentionally last — it should only be attempted once
the first-person combat loop is fully proven, since it reuses that same
soft-lock logic from a different rig.

## V0.1 — Movement & Physics Fist Prototype
- WASD ring movement: kinematic `CharacterController`, no physics forces,
  no momentum the player has to manage. Instant, readable, simple.
- Left mouse = left fist, right mouse = right fist.
- Core physics-driven limb rig: mouse-down attaches the fist/arm to a
  physics target (rigidbody + joint, or physics-driven IK) that mouse
  deltas move in real time. No classification step — the limb goes where
  the mouse drives it, at whatever speed the input produces.
- No opponent, no damage, no guard. This version exists purely to prove
  the physics-driven strike feels good and controllable in isolation —
  this is the single highest-risk system in the project, closely modeled
  on Half Sword's arm physics.
- Debug HUD: live readout of fist velocity, limb-target distance/tension,
  and current applied force — needed to tune the rig by feel, not just by
  code review.

## V0.2 — Guard & Head Movement
- Guard stances: Philly shell, high guard, low guard. Toggled via keyboard
  (e.g. 1/2/3, or a held key per stance — decide based on playtesting, see
  `03-guard-and-movement.md`).
- Head movement (slip left/right, duck) layered independently of guard
  state, likely via a modifier key + mouse or WASD-adjacent input — needs
  its own decision, flagged in `03-guard-and-movement.md`.
- Fists now originate from the current guard's hand position, not a
  neutral idle — the physics rig's rest pose changes per stance, so
  strikes thrown from different guards genuinely travel different paths.
- Still no opponent. Validate that guard/head-movement inputs don't fight
  with the physics-driven fist rig.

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
- Ragdoll or physics-driven knockout reaction on KO trigger — the same
  physics rig used for striking should make the knockout reaction feel
  consistent with everything else in the game.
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