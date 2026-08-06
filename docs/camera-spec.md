# GlassJaw — Camera System Spec

## Two modes, two phases
- **First-person soft-lock + free-aim** is the default camera and the
  only camera built through V1.0 (see `01-version-roadmap.md`). This
  section is the primary spec.
- **Third-person soft-lock** is introduced later, in V1.1, once the
  first-person combat loop is fully solid. It reuses the same soft-lock
  targeting concept from a different rig and is documented separately
  below — do not start on it before V1.1 in the roadmap.

Both modes exist to solve the same underlying problem: keep the opponent
generally framed without rigidly locking the camera, while letting the
player deliberately aim precisely when it matters. What differs is the
camera's position relative to the fighter, not the underlying philosophy.

---

## Part 1 — First-person soft-lock + free-aim (V0.7, default mode)

### Reference point
Half Sword's camera: an intuitive soft-lock that keeps the point of
interest generally framed without rigid hard-locking, combined with the
ability to actively drag/aim away from that default framing when precision
matters.

### The core tension to solve
Both the camera and the physics-driven fist rig want to read mouse motion.
These need to be reconciled so they don't fight each other. Proposed
separation:

- **Mouse input while a fist is actively engaged (button held)** is
  consumed by the punch system, driving that fist's physics — see
  `02-punch-system.md`. The camera should not also be reading raw mouse
  delta as look input during this window, or the two systems will visibly
  fight over the same input.
- **Camera orientation** updates continuously but more slowly/smoothly —
  it's biased toward keeping the opponent framed (soft-lock) rather than
  being a 1:1 mouse-look camera. Think of the camera as having its own
  "settle toward opponent" behavior that mouse input nudges rather than
  directly drives.
- **A drag threshold** — when mouse motion is large/sustained enough
  outside of an active punch input (i.e. no fist button currently held),
  it overrides the soft-lock bias and moves the camera freely, letting the
  player aim precisely at a zone (e.g. deliberately aiming at the temple
  instead of center-mass) before committing to a strike.

In practice this likely means: camera rotation = soft-lock bias +
free-look offset, where free-look offset is driven by mouse delta (when
no fist is actively being thrown) and decays back toward zero (recentering
toward the opponent) when the player isn't actively dragging. This is very
similar to how Half Sword's camera recenters toward the point of interest
when you're not actively fighting.

### Soft-lock behavior
- Camera continuously rotates toward facing the opponent's center mass (or
  wherever they currently are), but at a limited turn rate — it should
  never feel like it's yanking the view, just gently keeping the fight in
  frame.
- Soft-lock strength could scale with distance (stronger lock at close
  range where framing matters most for landing hits, looser at range).

### Free-aim / drag behavior
- Mouse motion beyond a threshold speed/distance, while no fist button is
  held, temporarily overrides or reduces soft-lock strength, letting the
  player point the camera exactly where they want.
- This free-aim offset should decay back toward the soft-lock target once
  the player stops actively dragging, rather than staying wherever it was
  left — this is what makes it feel like "aiming" rather than "turning the
  camera."
- Free-aim direction directly feeds into where the opponent's zones are
  positioned relative to the player at the moment a strike is thrown —
  since strikes are fully physics-driven (see `02-punch-system.md`), the
  camera's aim effectively sets up the geometry the physics swing then
  plays out in, rather than "selecting" a target zone directly.

### Unity implementation notes
- Keep first-person camera rotation logic in its own component, separate
  from the `FistController` components — communicate only through a
  shared "is a fist currently active" flag (so the camera knows when to
  ignore mouse delta) rather than both systems directly reading/consuming
  the same raw input each frame.
- Prototype the soft-lock recentering as a `Slerp`/`Quaternion.RotateTowards`
  toward the opponent-facing rotation, with free-aim as an additive local
  offset that has its own decay — this is a cheap first implementation and
  likely close to correct for a first pass. Cinemachine's target-group and
  noise/damping features are worth evaluating here rather than hand-rolling
  everything.
- This system is the highest-risk integration among the first-person
  systems (per the roadmap, it's V0.7 for a reason — everything else
  should be solid before tackling it). Budget real playtesting time here;
  it will not feel right on the first attempt.

### Open tuning questions
- Soft-lock turn rate and whether it scales with range.
- Drag threshold before free-aim overrides soft-lock.
- Decay rate of free-aim offset back to soft-lock target.
- Exact rule for handing control between "camera reads mouse" and "fist
  physics reads mouse" — a hard cutoff on button-down/up is the simplest
  starting point, but worth testing whether it needs to be softer (e.g. a
  brief blend window).

---

## Part 2 — Third-person soft-lock (V1.1, later phase)

### Purpose
Once the core physics-driven combat loop is proven and well-tuned in
first-person, add a third-person camera option that keeps the same
soft-lock philosophy but frames the fighter's whole body from behind/
alongside rather than from their eyes. This is additive, not a
replacement — first-person remains the default per the design pillars in
`00-project-overview.md`.

### What stays the same
- The soft-lock targeting logic (bias toward keeping the opponent framed,
  limited turn rate, distance-scaled strength) is conceptually identical
  to Part 1 — it should reuse the same underlying "aim target" calculation
  rather than being reimplemented from scratch.
- The physics-driven fist rig (`02-punch-system.md`) does not change at
  all based on camera mode. Mouse deltas still drive the fists directly;
  the camera is a presentation layer on top, not an input source for the
  punch system in either mode.
- The same button-held/free rule for when mouse delta goes to the fist rig
  vs. the camera still applies.

### What's different
- **Camera position:** third-person places the camera behind/above-and-
  behind the player's fighter (classic over-the-shoulder or centered
  third-person framing — decide via playtesting which reads better for a
  boxing stance specifically), rather than at the fighter's eyes.
- **Free-aim offset application:** in first-person, free-aim directly
  reorients where the player is looking. In third-person, the same
  free-aim delta should orbit the camera around the soft-lock point
  instead, since the player's own fighter model is now visible in frame
  and shouldn't be reoriented by aim input the way a first-person view
  would be.
- **Visibility of the player's own fighter:** third-person needs the
  player's fighter model, guard pose, and physics-driven arms to be fully
  visible and correctly posed at all times — this may surface animation/
  rig issues that were invisible in first-person (where the player's own
  body was mostly off-screen). Budget time for this during V1.1 rather
  than assuming the first-person rig "just works" unchanged in view.

### Unity implementation notes
- Build the third-person rig as a second camera setup (e.g. a second
  Cinemachine virtual camera) that reads the *same* soft-lock target
  calculation as the first-person rig, rather than duplicating that logic.
  Switching modes should ideally be a camera swap, not a re-implementation.
- Decide whether mode-switching is a runtime toggle (settings menu, live
  swap) or a fixed choice — flagged as an open decision in
  `01-version-roadmap.md`.

### Open tuning questions
- Over-the-shoulder vs. centered third-person framing for a boxing stance.
- Whether free-aim orbit speed/decay needs different tuning values than
  first-person's free-look offset, given the different visual result.
- Whether soft-lock distance-scaling (stronger up close) needs adjusting
  for third-person, where "close" reads differently on screen than in
  first-person.