# Decision — how the physics fist rig is built (V0.1)

`02-punch-system.md` leaves the single highest-risk implementation choice in
the project open, and the V0.1 checklist asks for both options to be weighed:

- **(a)** `Rigidbody` on the real hand/forearm bones + `ConfigurableJoint`
  chain, driven by forces.
- **(b)** A kinematic IK target moved by the mouse, an IK solver (Animation
  Rigging) posing the visual arm toward it, and a separate physics proxy
  collider tracking the target closely enough to generate collision
  velocities.

**Decision: (a).** Built in `FistRig.cs` + `V01FistRigSetup.cs`.

## Why

**(b) breaks the guarantee the whole design rests on.** `02-punch-system.md`
§5 says impact force is read "directly from the limb's physics state at the
moment of contact… not from a pre-computed formula", and that this "keeps the
simulation authoritative: if it looks right physically, it resolves right
mechanically, by construction." Under (b) the thing that collides is a proxy
chasing a kinematic target, not the arm you can see. The moment the proxy and
the visible arm disagree — which is exactly when the arm is being asked to
move faster than the IK chain can follow, i.e. during every hard punch — the
hit resolves off a body that isn't the one on screen. That is the same
"looks like one thing, resolves as another" gap the spec rejects classifiers
for, reintroduced one layer down.

**(b) cannot be pushed back.** An IK-solved arm is kinematic: it goes where
the solver puts it. V0.5/V0.6 need an opponent's guard to physically stop a
punch, and V0.3 needs the arm to register what it hit. An arm that cannot be
deflected by what it collides with makes "guard actually matters" a scripted
result rather than a physical one.

**(b) collides with V0.2.** V0.2b–d converts the torso, legs and head to
`ConfigurableJoint` drives. Under (a) the arm is already the same kind of
object as the rest of the body and V0.2d is a tuning pass. Under (b), V0.2d
would have to reconcile an IK-posed arm against a joint-driven torso at the
shoulder — two incompatible control schemes meeting at the exact joint the
roadmap already flags as the risky one.

**Cost.** (b) also needs `com.unity.animation.rigging`, which is not in
`Packages/manifest.json`. (a) needs no new dependency.

**(b)'s real advantage** is that the arm always *looks* like an arm — the IK
solver cannot produce a broken pose. Under (a) that is a tuning problem
(joint drive spring/damper, and the angular limits V0.2a's Ragdoll Wizard
pass will supply), not an architectural one. A tuning problem is the cheaper
kind to have.

The roadmap already leans this way: "**With a rigged Mixamo skeleton
available, build this directly on the actual hand/forearm bones** (add the
Rigidbody/joint to the existing bone transforms)."

## What was actually compared

A written evaluation against the specs above and the V0.2–V0.6 work that
builds on this, not two built prototypes. Building (b) means adding a package
and a second control scheme to compare against something the roadmap already
names as the intended approach. If (a) fails its playtest in a way that is
*architectural* rather than a tuning failure — the arm cannot be made to feel
precise at any spring value, rather than merely feeling wrong at the current
ones — (b) is the fallback and this decision should be reopened before V0.2
builds on top of it.

## Consequences to keep in view

- Physics owns the arm bones; nothing else may pose them. The rest pose is
  whatever the Fighter prefab is saved posed in.
- **An AvatarMask on the base layer does not achieve that.** It was set
  (`FighterArmsPhysics.mask`) and the Animator kept writing the masked arm
  bones anyway — measured at ~6.5 degrees a frame. Because that write
  teleports the arm rigidbodies, every joint drive read as already-at-target
  (zero torque) and the arms hung in the animated pose; a 30x stiffer spring
  changed nothing. `FistRig` now captures the physics pose in `Update` and
  writes it back in `LateUpdate`, after the Animator. The mask is kept because
  it is free, but the reclaim is the load-bearing part. Do not remove it
  thinking the mask covers this.
- Residual guard droop is ~3–6 cm and is **stiffness-independent** (measured
  from x1 to x100 springs). It is a small constant offset, not soft springs,
  so stiffening the drives to chase it only costs punch feel. Left as-is.
- The arm hangs off a **kinematic chest anchor** in V0.1. V0.2d replaces that
  anchor with the active ragdoll torso — that swap is the moment the two
  physics systems first share a skeleton, and is where they can fight.
- Joint angular limits are `Free` for now. The slerp drives are the only
  thing holding the arm in a human shape until V0.2a generates real
  swing/twist limits from this same skeleton.
