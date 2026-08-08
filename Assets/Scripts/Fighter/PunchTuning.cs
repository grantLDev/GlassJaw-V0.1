using UnityEngine;

namespace GlassJaw
{
    /// <summary>
    /// Tuning values for the physics-driven fist rig. Per 02-punch-system.md these get
    /// re-tuned constantly by feel, so none of them are constants in code.
    ///
    /// Nothing in here describes a *kind* of punch. There are no per-archetype numbers and
    /// there is deliberately no place to add any — these values describe the limb, not the
    /// strike. What the limb does with them is whatever the player's input produces.
    /// </summary>
    [CreateAssetMenu(menuName = "GlassJaw/Punch Tuning", fileName = "PunchTuning")]
    public class PunchTuning : ScriptableObject
    {
        [Header("Arm chain — joint drives holding the arm together")]
        [Tooltip("Slerp drive spring on the shoulder joint. This is what holds the guard up " +
                 "against gravity. Too low and the arm sags out of guard; too high and the arm " +
                 "is a rigid stick that the fist target cannot bend.")]
        public float shoulderSpring = 3200f;

        [Tooltip("Slerp drive damper on the shoulder joint. Raise to kill oscillation.")]
        public float shoulderDamper = 190f;

        [Tooltip("Elbow spring. Kept below the shoulder so the arm folds at the elbow first — " +
                 "an arm that bends where a real one bends is most of what sells the motion.")]
        public float elbowSpring = 1600f;

        [Tooltip("Elbow damper.")]
        public float elbowDamper = 95f;

        [Tooltip("Wrist spring. Low on purpose — the fist should be able to trail slightly " +
                 "behind the forearm rather than being welded square to it.")]
        public float wristSpring = 450f;

        [Tooltip("Wrist damper.")]
        public float wristDamper = 32f;

        [Tooltip("Ceiling on the force any one joint drive may apply. Acts as the safety valve " +
                 "that stops a bad spring value from launching the rig.")]
        public float jointMaximumForce = 20000f;

        [Tooltip("Joint projection: PhysX snapping a joint back together when the solver leaves " +
                 "it stretched. On, because that is how the arm chain was built and tuned. It is " +
                 "exposed because it was suspected of stealing body momentum — a written, " +
                 "non-simulated chest opens a gap each step that both the solver and projection " +
                 "close, which looked like the arm being paid twice. Measured, it is not: the " +
                 "fist covers 0.97 of the body's ground with projection on and 0.94 with it off. " +
                 "Turn it off if the chain oscillates under a fast swing, and re-run the body " +
                 "momentum test when you do.")]
        public bool jointProjection = true;

        [Header("Arm chain — state multipliers")]
        [Tooltip("Drive gain multiplier while the fist is Idle (holding guard). 1 = the values " +
                 "above as written.")]
        public float idleGain = 1f;

        [Tooltip("Drive gain multiplier while the fist is Active. Below 1 loosens the arm so " +
                 "the fist target can actually pull it out of guard; at 1 the chain fights the " +
                 "target and strikes feel mushy.")]
        [Range(0f, 2f)] public float activeGain = 0.12f;

        [Tooltip("Drive gain multiplier while Recovering. Above idle so the arm snaps back to " +
                 "guard decisively rather than drifting home.")]
        [Range(0f, 3f)] public float recoveryGain = 1.6f;

        [Header("Fist target — the PD controller the mouse will drive")]
        [Tooltip("Spring pulling the fist rigidbody toward its physics target point while " +
                 "Active. This is the single most feel-critical number in the project: too low " +
                 "is floaty and imprecise, too high and the mouse teleports the fist instead of " +
                 "swinging it.")]
        public float fistFollowSpring = 260f;

        [Tooltip("Damping on that pull. Too low and the fist orbits its target instead of " +
                 "arriving at it.")]
        public float fistFollowDamper = 30f;

        [Tooltip("Ceiling on the fist-follow force, in newtons. The arm should be able to fail " +
                 "to reach the target — that failure is what makes a rushed input read as a " +
                 "rushed, sloppy swing rather than a clean one.")]
        public float fistFollowMaxForce = 900f;

        [Header("Input drive — how raw pointer delta moves the fist target")]
        [Tooltip("Metres the fist target travels per pixel of pointer delta. This is the 1:1 " +
                 "'your mouse motion is your arm motion' gain — raise it and small flicks throw " +
                 "wide swings, lower it and the arm needs a full sweep of the mousepad.")]
        public float targetMetresPerPixel = 0.001f;

        [Tooltip("Seconds of low-pass on the pointer *velocity vector*. Long enough that a " +
                 "jittery hand does not read as commitment, short enough that a real sweep " +
                 "extends the arm while it is still happening.")]
        public float inputVelocitySmoothTime = 0.05f;

        [Tooltip("Pointer speed, in pixels/second, at which the arm extends as far as it will " +
                 "go. Below this it extends proportionally — this is the whole of how a " +
                 "committed swing reaches further than a drift, and it knows nothing about what " +
                 "kind of punch is being thrown.")]
        public float extensionInputSpeed = 1200f;

        [Tooltip("How far the arm extends at full pointer speed, as a fraction of its own " +
                 "measured length. 1 would be a fully locked-out arm every time; below that " +
                 "leaves the last of the reach to body momentum and follow-through.")]
        [Range(0f, 1.5f)] public float extensionReach = 0.75f;

        [Tooltip("Hard ceiling on how far from the shoulder the target may be placed, as a " +
                 "fraction of arm length. Past its own reach the target stops being a place the " +
                 "fist could be and becomes a direction the arm is yanked in.")]
        [Range(0.2f, 1.5f)] public float reachLimit = 1f;

        [Tooltip("Seconds for the target to slide back to the guard position once the fist is " +
                 "no longer Active. Cosmetic-ish — no force is applied while Recovering — but it " +
                 "is what the tension readout and the target gizmo show during recovery.")]
        public float targetReturnSmoothTime = 0.1f;

        [Header("Body momentum — how much of the footwork reaches the fist")]
        [Tooltip("Extra body velocity handed to the arm as an impulse, on top of the carry the " +
                 "shoulder already provides. 0 is the physically neutral setting and the default: " +
                 "an arm welded to a moving chest is already carried at exactly the body's speed " +
                 "and needs no help to be. Raise this to " +
                 "exaggerate footwork — the fighter's arm gets thrown ahead of the step — or use " +
                 "it to diagnose a rig where the carry has gone missing. 02-punch-system.md flags " +
                 "the weight of body momentum against pure arm swing as an open playtest " +
                 "question; this is that dial. It stays a vector add either way — nothing " +
                 "multiplies force by 'you stepped into it', so a step across the strike bends " +
                 "it and a step away drains it, out of the same arithmetic.")]
        [Range(0f, 2f)] public float bodyCarry = 0f;

        [Header("Recovery")]
        [Tooltip("Seconds after release before the fist accepts input again. 02-punch-system.md " +
                 "flags this as an open question — it should eventually scale off the measured " +
                 "speed/force of the strike just thrown, never off a punch 'type'.")]
        public float recoveryTime = 0.22f;

        [Header("Bodies")]
        [Tooltip("Mass of the upper arm segment, kg.")]
        public float upperArmMass = 2.2f;

        [Tooltip("Mass of the forearm segment, kg.")]
        public float forearmMass = 1.3f;

        [Tooltip("Mass of the hand/fist, kg. Impact force is read from real physics state in " +
                 "V0.3, so this number is literally the mass behind a punch.")]
        public float handMass = 0.7f;

        [Tooltip("Linear damping on the arm bodies. Small — this is air, not treacle.")]
        public float linearDamping = 0.15f;

        [Tooltip("Angular damping on the arm bodies.")]
        public float angularDamping = 1.2f;

        [Tooltip("Angular velocity ceiling for the arm bodies, rad/s. Unity's default of 7 " +
                 "clamps a real punch, which quietly caps how hard anything can ever be thrown.")]
        public float maxAngularVelocity = 60f;

        [Tooltip("Physics solver iterations for the arm bodies. Higher keeps the joint chain " +
                 "from stretching under a fast swing.")]
        [Range(6, 40)] public int solverIterations = 18;
    }
}
