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
- [ ] Kinematic WASD ring movement, no physics forces on the body
- [ ] Physics-driven fist rig prototype: mouse-down attaches fist to a
      physics target (rigidbody+joint or physics-driven IK) — evaluate
      both approaches per `02-punch-system.md`
- [ ] Continuous force/torque application from raw mouse delta (no
      classification step of any kind)
- [ ] Body-momentum contribution to strike force from WASD velocity
- [ ] Debug HUD: fist velocity, limb-target tension, applied force
- [ ] **Milestone check:** every thrown strike genuinely looks/feels
      different from the last, with zero opponent, zero UI

## V0.2 — Guard & Head Movement
- [ ] Guard stance toggle (keyboard): Philly shell
- [ ] Guard stance toggle: high guard
- [ ] Guard stance toggle: low guard
- [ ] Physics rig rest pose changes per stance (fists start from
      different positions/angles per guard)
- [ ] Head movement input (slip left/right)
- [ ] Head movement input (duck)
- [ ] **Milestone check:** guard + head movement don't interfere with the
      physics-driven fist rig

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