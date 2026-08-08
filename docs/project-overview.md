# GlassJaw — Project Overview

## What this game is
A boxing game, first-person by default, where the player controls each
fist individually by physically swinging punches with the mouse — every
strike is fully physics-driven, no two throws are identical. No health
bars, no stamina bars — combat state is communicated entirely through
feel: screen vignette, movement degradation, and the physical outcome of
hits. A fight ends in a KO. You can restart.

## Engine & Platform
- **Engine:** Unity (URP), C#. Physics-driven limbs are the core of the
  project — budget for iteration on rigidbody/joint tuning early, this is
  not a "get it working once" system.
- **Platform:** PC, keyboard + mouse only. No VR considerations in the
  architecture.

## Design Pillars (do not compromise these)
1. **Snappy, punishing combat, fully physics-driven.** Little room for
   error on offense or defense. Every strike's path, speed, and force
   should be an emergent result of the player's actual mouse motion and
   body momentum — never a canned animation selected from a classified
   "punch type." This is modeled directly on **Half Sword**: the arm/fist
   is a physically simulated limb the player is driving in real time, not
   a state machine playing back a pre-authored swing. This should feel
   closer to bare-knuckle boxing than an arcade brawler — fast,
   consequential, a little unpredictable, a little brutal.
2. **Movement input is free; the body is physically real.** WASD footwork
   is simple to input — the player never manages momentum or acceleration
   directly — but the fighter's actual body (torso, hips, legs, head) is
   an active ragdoll underneath that input: joint motors continuously
   pull it toward wherever WASD says it should be, and real impacts push
   back against that, producing genuine stumbles and off-balance reactions
   with no hand-authored reaction animation. Footwork pacing is
   deliberately slower and less flashy than an arcade brawler — closer to
   real bare-knuckle boxing. See `03-guard-and-movement.md`. Strikes
   layer the same physics philosophy on top: path, speed, extension,
   where they land, and how body momentum (stepping into a punch) adds to
   force — see `02-punch-system.md` for how this mirrors Half Sword's
   momentum model.
3. **No UI bars.** Fatigue, damage capacity, and danger are shown through
   vignette, camera sway, animation, and hit reactions — never a number or
   a bar.
4. **First-person camera with soft-lock + free aim** as the default and
   primary experience, modeled on Half Sword's approach: the camera
   naturally frames the opponent, but the player can drag past a threshold
   to aim precisely at a zone. **A third-person soft-lock camera mode is
   introduced in a later development phase** (see
   `01-version-roadmap.md`) as an additional way to play once the core
   physics-driven combat loop is solid — it reuses the same soft-lock
   targeting logic, just from a different rig. First-person remains the
   default.
5. **Guard and head movement are player-controlled but simple.** Three
   guard stances (Philly shell, high guard, low guard), toggled by keyboard,
   plus head movement (slip/duck) layered independently of guard.

## The core interaction loop (read this before touching punch code)
Punching is not "press button → play punch animation," and it is not
"press button → mouse motion selects a punch archetype → play that
archetype's animation." It is a **continuous physics interaction**:

```
mouse-down (L or R) → the corresponding fist/arm becomes physically driven
  → mouse deltas apply force/torque to that limb in real time (or drive an
    IK/physics target the limb follows), every frame, for the duration of
    the hold
  → body velocity (from WASD movement/stepping) contributes additional
    momentum to the limb, same as Half Sword's "step into the swing"
    behavior
  → the resulting path is whatever the physics simulation produces from
    that input — there is no discrete classification step and no locked
    "archetype." A jab, a hook, and a wild uncontrolled swing are all just
    different points on the same continuous physical input, not different
    animation states
  → on collision, impact force is read directly from the limb's physics
    state at the moment of contact (velocity/mass/impulse), not from a
    pre-computed "force = f(speed, extension, type-multiplier)" formula
```

Because force and path come out of the simulation itself rather than a
classifier, every strike is genuinely different — this is the entire point
of the physics-driven approach and should not be undermined by adding
snapping, animation blending toward "the nearest known punch type," or any
other system that pulls the result back toward a fixed set of outcomes.
See `02-punch-system.md` for the full spec.

## File index
- `01-version-roadmap.md` — V0.1 → V1.0+ milestone breakdown
- `02-punch-system.md` — physics-driven punch input, momentum, and impact
  resolution
- `03-guard-and-movement.md` — WASD movement, guard stances, head movement
- `04-camera-system.md` — first-person soft-lock + drag-aim camera, and the
  later third-person soft-lock mode
- `05-damage-fatigue-ko.md` — damage model, fatigue/vignette, KO conditions
- `06-ai-opponent.md` — AI opponent behavior across versions
- `07-unity-project-structure.md` — suggested scenes, prefabs, components,
  and events