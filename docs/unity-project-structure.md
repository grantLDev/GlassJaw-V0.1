# GlassJaw — Suggested Unity Project Structure

This is a starting point, not a mandate — adjust as the project grows, but
keep the separation of concerns below, since the punch-physics/camera
interaction (see `04-camera-system.md`) specifically depends on these
systems not directly coupling to each other, and the later third-person
camera mode (V1.1) depends on the physics rig having no camera-mode
awareness at all.

## Top-level folders
```
Assets/
  Models/
    Fighter/
      FighterRig.fbx          # Mixamo humanoid rig (import as Humanoid, not Generic)
      Animations/              # any matching Mixamo clips used as active-ragdoll
                                # target poses (idle, walk) — see 03-guard-and-movement.md
  Scenes/
    Ring.unity              # the fight environment scene
    Fighter.prefab           # shared fighter prefab (used for both player & AI)
  Prefabs/
    Fighter/
      Fighter.prefab
      FistRig_Left.prefab
      FistRig_Right.prefab
      BodyRig_ActiveRagdoll.prefab   # built on the Mixamo skeleton via Unity's Ragdoll
                                      # Wizard, with CharacterJoints converted to
                                      # ConfigurableJoints + drives (see 01-version-roadmap.md
                                      # V0.2a/b) — not built from placeholder geometry
    UI/
      VignetteOverlay.prefab
      KO_RestartScreen.prefab   # minimal
  Scripts/
    Fighter/
      Fighter.cs                # base fighter: damage, fatigue, KO state
      GuardState.cs              # guard stance logic
      FistController.cs          # per-fist physics-driven input handler (player)
      ActiveRagdollBody.cs        # joint drives (PD controllers) pulling torso/hips/legs/
                                   # head toward a target pose; absorbs impact impulses and
                                   # recovers, per 03-guard-and-movement.md
      FootworkTargetProvider.cs   # supplies ActiveRagdollBody's target pose from WASD input
                                   # + a base locomotion animation/IK cycle
      StrikeResolver.cs          # shared impact resolution: physics contact -> damage
      AIController.cs            # AI decision loop, drives FistController-equivalent input
    Camera/
      FirstPersonCombatCamera.cs # first-person soft-lock + free-aim (V0.7)
      ThirdPersonCombatCamera.cs # third-person soft-lock (V1.1, added later)
      SoftLockTarget.cs          # shared soft-lock targeting logic used by both cameras
    Systems/
      FatigueVignette.cs         # reads Fighter.Fatigue, drives vignette shader/UI
      KOManager.cs                # fight-end state machine
  ScriptableObjects/
    PunchTuning.asset            # exported physics tuning values (joint spring/damper,
                                  # force-per-delta, momentum weight, recovery timing)
    BodyTuning.asset             # per-body-part joint drive strength/damping for the
                                  # active ragdoll, footwork speed/pacing, balance recovery
                                  # rate (and its degradation under fatigue)
    CameraTuning.asset           # soft-lock turn rate, drag threshold, decay rates
  Autoloads/                     # (Unity has no true autoload; use a persistent
                                  # bootstrap scene or a singleton MonoBehaviour)
    FightState.cs                # global fight state, restart logic
```

## Why `StrikeResolver.cs` is separate from `FistController.cs`
`FistController.cs` is specifically about turning *player mouse input*
into physics forces/torques applied to a fist rigidbody or IK target —
see `02-punch-system.md`. `StrikeResolver.cs` is the shared back-end that
reacts to physics collision events (from *either* the player's rig or the
AI's driven rig) and applies their consequences — damage calc from
impact velocity/mass, zone identification, fatigue cost. This is what lets
`06-ai-opponent.md`'s AI skip literal mouse-input simulation while still
producing strikes that resolve through identical physics and identical
damage rules to the player's.

## Why `ActiveRagdollBody.cs` is separate from `FootworkTargetProvider.cs`
`FootworkTargetProvider.cs` turns WASD input (plus a base locomotion
animation/IK cycle) into a target pose — where the body *should* be right
now if nothing were disturbing it. `ActiveRagdollBody.cs` is the physics
layer that continuously tries to pull the real, physically simulated body
toward that target via joint drives, and which impacts/impulses actually
act on. Keeping these separate means the target pose (footwork/animation
concern) and the physics response to that target (simulation concern)
can be tuned and debugged independently — see `03-guard-and-movement.md`.

## Fighter as a shared base
Both the player and the AI opponent should instance the same `Fighter`
prefab/script, differing only in what drives their guard/head-movement/
punch inputs (player: mouse + keyboard via `FistController`; AI: 
`AIController` driving the equivalent physics input). This keeps
`05-damage-fatigue-ko.md`'s damage/fatigue/KO logic in one place, and
keeps both fighters' strikes running through the same physics simulation.

## Events (suggested, not exhaustive)
Use C# events/`UnityEvent`s (or a lightweight event bus, depending on team
preference) rather than tight references between systems:
- `Fighter.OnStrikeLanded(zone, impactVelocity, damage)` — for hit-reaction
  animation, camera shake, sound.
- `Fighter.OnFatigueChanged(value)` — consumed by `FatigueVignette.cs`.
- `Fighter.OnKnockedOut()` — consumed by `KOManager.cs` to freeze input and
  trigger the fight-end sequence.
- `FightState.OnFightRestarted()` — for resetting positions, fatigue, and
  guard state on restart.

## `FightState.cs` (persistent bootstrap / singleton)
Holds the restart flow (V1.0) — resets both fighters' `AccumulatedDamage`,
`Fatigue`, guard stance, and ring positions, and re-enables input. Keep
restart logic centralized here rather than scattered across fighter
scripts, since restart needs to touch both fighters and whichever camera
mode (first- or third-person) is currently active.

## A note on tuning values
Almost every number in this project (physics joint values, force-per-
delta scaling, momentum contribution weight, zone multipliers, fatigue
rise/decay rates, KO thresholds, soft-lock turn rate, drag threshold) is
going to be re-tuned repeatedly during playtesting. Put them in
`ScriptableObject` assets (`PunchTuning.asset`, `CameraTuning.asset`, etc.)
rather than hardcoding constants in scripts, so they can be adjusted in
the Inspector without touching code and can be swapped per-build if needed
(e.g. an "easy mode" tuning asset). This matters more for this project
than most, given how much of the design explicitly depends on physics
"feel" over fixed rules.