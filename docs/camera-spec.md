# GlassJaw — Camera System Spec

## Overview
A third-person soft-lock camera: it keeps the opponent generally framed
without rigidly hard-locking rotation to them, while letting the player
deliberately drag/aim away from that default framing when precision
matters.

## Reference point
Half Sword's camera: an intuitive soft-lock that keeps the point of
interest generally framed without rigid hard-locking, combined with the
ability to actively drag/aim away from that default framing when
precision matters. GlassJaw's camera applies the same soft-lock
philosophy from a third-person rig instead of a first-person one.

## The core tension to solve
Both the camera and the physics-driven fist rig want to read mouse
motion. These need to be reconciled so they don't fight each other.
Proposed separation:

- **Mouse input while a fist is actively engaged (button held)** is
  consumed by the punch system, driving that fist's physics — see
  `02-punch-system.md`. The camera should not also be reading raw mouse
  delta as orbit/aim input during this window, or the two systems will
  visibly fight over the same input.
- **Camera orientation** updates continuously but more slowly/smoothly —
  it's biased toward keeping the opponent framed (soft-lock) rather than
  being a 1:1 mouse-look camera. Think of the camera as having its own
  "settle toward opponent" behavior that mouse input nudges rather than
  directly drives.
- **A drag threshold** — when mouse motion is large/sustained enough
  outside of an active punch input (i.e. no fist button currently held),
  it overrides the soft-lock bias and orbits the camera freely around the
  fighter, letting the player aim precisely at a zone (e.g. deliberately
  lining up a shot at the temple) before committing to a strike.

In practice this likely means: camera rotation = soft-lock bias +
free-aim orbit offset, where the orbit offset is driven by mouse delta
(when no fist is actively being thrown) and decays back toward zero
(recentering toward the opponent) when the player isn't actively
dragging. This mirrors how Half Sword's camera recenters toward the point
of interest when you're not actively fighting.

## Soft-lock behavior
- Camera continuously rotates toward facing the opponent's center mass (or
  wherever they currently are), but at a limited turn rate — it should
  never feel like it's yanking the view, just gently keeping the fight in
  frame.
- Soft-lock strength could scale with distance (stronger lock at close
  range where framing matters most for landing hits, looser at range).
- Camera position sits behind/above-and-behind the player's fighter
  (classic over-the-shoulder or centered third-person framing — decide
  via playtesting which reads better for a boxing stance specifically).
  The player's own fighter model, guard pose, and physics-driven arms
  need to be fully visible and correctly posed at all times, since —
  unlike a first-person view — the player's own body is on screen for the
  whole fight.

## Free-aim / drag behavior
- Mouse motion beyond a threshold speed/distance, while no fist button is
  held, temporarily overrides or reduces soft-lock strength, orbiting the
  camera around the soft-lock point so the player can point it exactly
  where they want.
- This free-aim offset should decay back toward the soft-lock target once
  the player stops actively dragging, rather than staying wherever it was
  left — this is what makes it feel like "aiming" rather than "turning the
  camera."
- Free-aim direction directly feeds into where the opponent's zones sit
  relative to the player at the moment a strike is thrown — since strikes
  are fully physics-driven (see `02-punch-system.md`), the camera's aim
  effectively sets up the geometry the physics swing then plays out in,
  rather than "selecting" a target zone directly.

## Unity implementation notes
- Keep camera rotation/orbit logic in its own component, separate from
  the `FistController` components — communicate only through a shared "is
  a fist currently active" flag (so the camera knows when to ignore mouse
  delta) rather than both systems directly reading/consuming the same raw
  input each frame.
- Prototype the soft-lock recentering as a `Slerp`/
  `Quaternion.RotateTowards` toward the opponent-facing rotation, with
  free-aim as an additive orbit offset that has its own decay — this is a
  cheap first implementation and likely close to correct for a first
  pass. Cinemachine's target-group, framing transposer, and noise/damping
  features are worth evaluating here rather than hand-rolling everything.
- This system is a high-risk integration point — the camera and the
  physics-driven fist rig both read mouse motion, and they need to be
  reconciled early rather than patched after the fact. Budget real
  playtesting time here; it will not feel right on the first attempt.

## Open tuning questions
- Soft-lock turn rate and whether it scales with range.
- Drag threshold before free-aim overrides soft-lock.
- Decay rate of free-aim offset back to soft-lock target.
- Over-the-shoulder vs. centered third-person framing for a boxing stance.
- Exact rule for handing control between "camera reads mouse" and "fist
  physics reads mouse" — a hard cutoff on button-down/up is the simplest
  starting point, but worth testing whether it needs to be softer (e.g. a
  brief blend window).