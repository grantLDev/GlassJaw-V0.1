# GlassJaw — Punch System Spec

This is the most important system in the game. Everything else is built
around making this feel snappy, precise, and continuous — and, per the
current direction, **fully physics-driven**: no two strikes should ever be
identical, because no strike is ever "classified" into a fixed type. This
is modeled directly on Half Sword's arm physics.

## Design intent
The player is *physically swinging* a limb, not triggering a punch and not
drawing a gesture that gets classified afterward. There is no discrete
"figure out what kind of punch this is" step anywhere in the pipeline —
the fist's path, speed, and force are a direct, continuous output of the
physics simulation reacting to mouse input and body momentum, frame by
frame. Two "jabs" thrown by the same player can — and should — differ
every time, the same way a real punch never lands exactly the same way
twice.

**Explicitly rejected approach:** classifying motion into archetypes
(straight / hook / uppercut) and locking the fist into a corresponding
animation or force formula once enough motion accumulates. That produces
a fixed menu of outcomes dressed up as a gesture system. The current
direction is the opposite: no archetypes, no locking, no menu of outcomes
— just physics.

## Input mapping
- **Left mouse button** = left fist
- **Right mouse button** = right fist
- Each fist is tracked independently — the player can have both fists doing
  different things simultaneously (e.g. left jab while right is cocking a
  hook), which is core to real boxing rhythm and should not be blocked by
  the implementation.

## The physics model
For each fist, on mouse-down, the corresponding limb becomes actively
physics-driven for the duration of the hold:

1. **Limb activation.** On mouse-down, the fist/forearm (rigidbody, or a
   physics-driven IK chain — see "Unity implementation notes" below)
   switches from its idle/rest pose into an active state where it responds
   directly to player input rather than sitting in a resting animation.

2. **Continuous force application.** Every frame the button is held, the
   raw mouse delta is converted into force/torque (or a target-position
   update, if using a spring-joint/IK-follow approach) applied to the
   limb. This is not sampled once and classified — it's applied
   continuously, exactly like Half Sword's "your mouse motion is your arm
   motion" model. Windup, redirection mid-swing, hesitation, and
   correction are all just more input, not exceptions to handle.

3. **Momentum from body movement.** Velocity from the player's own
   movement (WASD / stepping) contributes additional momentum to the
   limb when it's roughly aligned with the strike direction — stepping
   into a punch should measurably increase its force, same as Half
   Sword's "swinging left while side-stepping left increases the swing's
   momentum" behavior. This is a physics contribution (added
   velocity/impulse), not a scripted bonus multiplier.

4. **Emergent path and "type."** Whatever path the limb traces as a result
   of steps 2–3 *is* the punch. A tight, direct extension reads as a jab
   because that's what the physics produced, not because a classifier
   labeled it one. A looping, wide swing reads as a hook for the same
   reason. There is no code path that tries to identify which "kind" of
   punch this is — target zone and force are resolved from the actual
   physical motion, not from a category.

5. **Impact resolution.** On collision, damage-relevant force is read
   directly from the limb's physics state at the moment of contact —
   velocity, effective mass, and impulse from Unity's collision data —
   not from a pre-computed "force = f(speed, extension, type multiplier)"
   formula. Target zone is whatever collider the fist's hitbox actually
   contacts. This keeps the simulation authoritative: if it looks right
   physically, it resolves right mechanically, by construction.

6. **Release / recovery.** On mouse-up, the limb stops receiving active
   input and transitions toward a recovery/return-to-guard behavior
   (spring back toward rest pose, with some settle time). A `Recovering`
   window where that fist can't immediately be redirected into a new
   strike is worth prototyping early — real boxing has punch recovery
   time, and without it the "little room for error" feel collapses into
   spamming.

## Why physics-driven, not gesture-classified
A classifier — even a well-tuned one — ultimately maps player input onto a
small, fixed set of outcomes. That caps expressiveness and means the
"feel" is really the feel of the classifier's boundaries, not the feel of
throwing a punch. Driving the limb with real physics means speed, force,
path, and precision are all one continuous, unbounded player skill — the
same motion that aims the strike is the motion that powers it, and the
range of possible strikes is as wide as the range of possible mouse
motions. This is also what creates genuine "little room for error": a
rushed, sloppy input produces a physically rushed, sloppy swing — not a
sloppy input that still gets rounded up to "hook" and resolved cleanly.

## Unity implementation notes
- Model each fist as either **(a)** a `Rigidbody` fist/forearm connected
  via a `ConfigurableJoint` (or similar) to the body, with mouse deltas
  applied as forces/torques to that rigidbody each `FixedUpdate`, or
  **(b)** a physics-driven IK target: a kinematic target moved directly by
  mouse deltas, with an IK solver (e.g. Animation Rigging package) driving
  the visual arm toward it, while a separate physics proxy collider
  tracks that target closely enough to generate real collision
  velocities. Prototype both early in V0.1 — this is the single highest-
  risk implementation decision in the project, worth losing time to get
  right before building anything on top of it.
- Keep per-fist state in a small component (`FistController` or similar)
  with clear states (`Idle → Active → Recovering`), not a monolithic
  script — this keeps left/right fists cleanly independent and makes
  tuning each phase easier in isolation.
- Read raw mouse delta via the new Input System's pointer delta (or
  `Mouse.current.delta` each frame) rather than OS cursor position — you
  want unbounded, high-frequency delta data, not something clamped to
  screen space.
- Keep all physics tuning (joint spring/damper values, force-per-delta
  scaling, momentum contribution weight, recovery time) in
  `ScriptableObject` tuning assets, not hardcoded constants — you will be
  re-tuning these constantly during playtesting, exactly like the
  original spec called out.
- A `Recovering` phase after a thrown punch (brief period where that fist
  can't immediately start a new strike) is worth prototyping early,
  including whether the fist is still "live"/hittable while extended and
  recovering — this affects both feel and fairness.

## Open tuning questions to resolve through playtesting (not architecture)
- Joint stiffness / spring-damper values for the physics limb — too loose
  feels floaty and imprecise, too stiff feels like the mouse is teleporting
  the fist.
- How much weight body momentum contributes relative to pure arm-swing
  force.
- What the recovery window is per the *speed* of the physics strike just
  thrown (a real "type" concept never enters this — recovery should scale
  off measured force/speed, not a label), and whether guard availability
  changes during recovery.
- Whether the physics proxy collider needs any smoothing/prediction to
  avoid tunneling through the opponent at high fist velocities (a common
  Unity physics issue at high relative speeds — likely needs continuous
  collision detection on the fist rigidbody/collider).