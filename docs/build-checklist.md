# GlassJaw — Build Checklist (V0.1 → V1.1)

One pass of the loop = one small feature slice. Check items off as you go.
Keep slices small — don't bundle two systems into one pass.

## The Loop (repeat for every slice)
- [ ] Pick next unbuilt slice from the milestones below
- [ ] Bring slice + relevant doc to Claude (chat) → get scoped Claude Code prompt
- [ ] Run prompt in Claude Code
- [ ] Playtest in Unity against acceptance criteria
- [ ] Broken? → back to same Claude Code session, fix, re-test
- [ ] Feels wrong? → back to Claude (chat), adjust tuning or update doc
- [ ] Works and feels right → commit (`git commit -m "<version>: <slice>"`) → push
- [ ] Check the slice off below
- [ ] Repeat

When all slices in a version are checked, tag the commit (`git tag vX.X`) and
move to the next version.

---

## V0.1 — Movement & Physics Fist Prototype
- [x] Import Mixamo rig with Humanoid rig type; confirm bone mapping is correct
- [x] WASD ring movement drives a target velocity, no physics forces on the body yet
- [x] Physics-driven fist rig built on the actual hand/forearm bones:
      mouse-down attaches fist to a physics target (rigidbody+joint or
      physics-driven IK) — evaluate both approaches per `02-punch-system.md`
      (decision + why: `fist-rig-approach-decision.md`)
- [x] Continuous force/torque application from raw mouse delta (no
      classification step of any kind)
- [x] Body-momentum contribution to strike force from WASD velocity
- [x] Debug HUD: fist velocity, limb-target tension, applied force
      (`FistDebugHud`, built by `GlassJaw/V0.1/Build Debug HUD`; F1 hides it)
- [ ] **Milestone check:** every thrown strike genuinely looks/feels
      different from the last, with zero opponent, zero UI
      — press F1 first, the check asks for an empty screen

## V0.2 — Active Ragdoll Body, Guard & Head Movement
This version is broken into six sub-slices (a–f) instead of one big pass —
see `01-version-roadmap.md` for why. With the Mixamo rig already available,
V0.2a is mostly setup/verification rather than building from scratch —
the real new work starts at V0.2b, converting the wizard's passive joints
to active (motorized) ones. Don't skip ahead to V0.2e/f until V0.2d's
milestone check passes; guard and head movement build directly on the
ragdoll body being solid.

### V0.2a — Ragdoll Wizard Setup & Passive Verification
- [ ] Run Unity's Ragdoll Wizard on the Mixamo humanoid rig to
      auto-generate Rigidbodies, colliders, and CharacterJoints
- [ ] Manually fit/resize any collider bounds that look wrong
- [ ] Verify passive behavior: no joint drives active yet, rig should
      collapse/tumble convincingly under gravity and a debug shove
- [ ] **Milestone check:** passive ragdoll falls and tumbles believably —
      confirms mass/collider/joint-limit setup before any active work

### V0.2b — Convert to Active Joints: Torso First
- [ ] Replace/reconfigure the torso-to-hip CharacterJoint with a
      ConfigurableJoint + joint drive (PD controller) targeting upright
- [ ] Tune joint drive strength/damping for believable lean-and-recover
- [ ] Debug HUD: joint deviation angle + time-to-recover readout
- [ ] **Milestone check:** pushes from different angles produce visibly
      different, physically sensible stumbles

### V0.2c — Legs & Standing Balance
- [ ] Convert hip/knee CharacterJoints to ConfigurableJoints with joint drives
- [ ] Target-pose stepping driven by WASD — use a matching Mixamo walk
      clip as the target-pose source if available, otherwise a simple
      two-phase alternating-step target
- [ ] **Milestone check:** fighter can walk a full lap without falling,
      survives a moderate push without collapsing

### V0.2d — Head & Full-Body Assembly
- [ ] Convert remaining CharacterJoints (head, any arm joints not already
      covered by the V0.1 fist rig) to ConfigurableJoints with drives
- [ ] All parts unified into one `ActiveRagdollBody` component, re-tuned together
- [ ] Confirm V0.1's fist rig doesn't fight the new torso/leg/head drives
      where arm joints connect to the torso
- [ ] **Milestone check:** front/back/side push tests all produce
      believable stumble-and-recover from idle — the ragdoll body system
      itself is done here

### V0.2e — Guard Stances
- [ ] Guard stance toggle (keyboard): Philly shell
- [ ] Guard stance toggle: high guard
- [ ] Guard stance toggle: low guard
- [ ] Fist rig rest pose changes per stance
- [ ] Active ragdoll torso target pose changes per stance (target-pose change only, no joint re-tuning)
- [ ] **Milestone check:** switching guard changes posture without breaking V0.2d's balance recovery

### V0.2f — Head Movement
- [ ] Head movement input (slip left/right)
- [ ] Head movement input (duck)
- [ ] Vulnerability/commitment window so it can't be spammed
- [ ] **Milestone check:** guard + head movement don't interfere with each other or the fist rig; slip/duck has real recovery weight

## V0.3 — Hit Volumes & Damage Model
- [ ] Static dummy with zone colliders (jaw, temple, liver, back of head, body, arms)
- [ ] Impact force read from physics collision data (velocity/mass/impulse)
      at moment of contact, feeding a zone-multiplier damage formula
- [ ] Debug-only damage output (no visible bar)
- [ ] Diminishing-capacity curve stubbed in
- [ ] **Milestone check:** clean, well-connected hits to critical zones
      clearly outscore glancing/body hits, purely from physics contact
      data — no manual "hit quality" scoring involved

## V0.4 — Fatigue & Feel Systems
- [ ] Fatigue value rises with punch output
- [ ] Progressive vignette tied to fatigue (no bar)
- [ ] Fatigue degrades the physics rig's force output (reduced joint
      drive strength / added damping)
- [ ] Fatigue decays over time when idle
- [ ] Impact feedback: camera shake, hit-stop
- [ ] **Milestone check:** spamming strikes visibly and audibly costs you,
      with zero numbers on screen

## V0.5 — Reactive AI Skeleton
- [ ] AI holds a guard stance
- [ ] AI blocks/absorbs per stance rules
- [ ] AI occasionally shifts stance
- [ ] Hit detection working against moving target via real physics contact
- [ ] **Milestone check:** landing hits on a moving, guarding opponent feels
      consistent with the dummy

## V0.6 — AI Offense
- [ ] `StrikeResolver` shared between player and AI
- [ ] AI range check → guard read → target zone/direction selection loop
- [ ] AI strikes driven through the same physics rig as the player
      (synthesized input, not a separate formula)
- [ ] AI strikes have a visible wind-up/telegraph phase
- [ ] **Milestone check:** you can actually get hit, and guard/head
      movement matter; AI strikes look varied, not like 2–3 canned swings

## V0.7 — First-Person Camera Aiming Layer
- [ ] Soft-lock rotation toward opponent (limited turn rate)
- [ ] Free-aim offset via mouse drag threshold, active only when no fist
      button is currently held
- [ ] Free-aim decay back to soft-lock target
- [ ] Camera and physics fist-rig input reconciled (no fighting over mouse deltas)
- [ ] **Milestone check:** you can aim a strike at a specific zone on purpose

## V0.8 — Critical Hits & KO State
- [ ] KO threshold derived from accumulated damage
- [ ] Critical-zone-only KO trigger (clean, physics-verified hit required)
- [ ] Ragdoll/physics-driven knockout reaction
- [ ] Fight-end state: freeze input
- [ ] **Milestone check:** a KO only happens on a real clean critical shot,
      never from body chip damage alone

## V0.9 — Full Loop & AI Polish
- [ ] AI aggression/pacing variation (weighted state: aggressive/neutral/defensive)
- [ ] AI uses same fatigue/damage system as player
- [ ] Full balancing pass: fatigue curve, damage curve, KO threshold
- [ ] **Milestone check:** two fights in a row feel different from each other

## V1.0 — Playable Loop
- [ ] Restart flow resets damage, fatigue, guard, positions, camera
- [ ] Minimal win/lose feedback (no UI-heavy screen)
- [ ] Full input polish pass across all systems together
- [ ] Scope lock: one fighter, one opponent, one ring, one fight, replayable
- [ ] **Milestone check:** a stranger can sit down, fight, get KO'd or win,
      and restart with no explanation

## V1.1 — Third-Person Soft-Lock Camera Mode
- [ ] `SoftLockTarget` logic extracted/shared between first- and
      third-person cameras
- [ ] Third-person camera rig (position/framing behind or
      over-the-shoulder — decide via playtesting)
- [ ] Free-aim reapplied as camera orbit around soft-lock point
      (rather than reorienting the player, as in first-person)
- [ ] Player fighter model/guard pose fully visible and correctly posed
      in third-person (verify the physics rig reads well on-screen, not
      just from a first-person view)
- [ ] Mode switch decision resolved (menu toggle vs. fixed mode)
- [ ] **Milestone check:** switching camera modes feels like the same
      game viewed differently, not a different game