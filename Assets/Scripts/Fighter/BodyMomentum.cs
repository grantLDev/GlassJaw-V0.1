using UnityEngine;

namespace GlassJaw
{
    /// <summary>
    /// V0.1 — the fighter's own motion, published as a velocity the physics limbs can be
    /// carried by.
    ///
    /// The momentum itself reaches the fists through the rig, not through here: the arms are
    /// welded to a chest that travels with the footwork, so the shoulder constraint carries
    /// them. What this component provides is the *reading* — one place that answers "how
    /// fast is this fighter moving, and in which direction", for the debug HUD, for FistRig's
    /// optional bodyCarry trim, and for V0.3 when it wants the body's contribution to an impact
    /// separated from the arm's.
    ///
    /// Nothing here knows about punches, and nothing downstream asks whether a punch was
    /// "stepped into" — aligned motion adds and opposed motion subtracts because they are
    /// vectors, not because anything compares them.
    ///
    /// Deliberately separate from FighterMovement: V0.2 replaces the CharacterController with
    /// an active ragdoll, and V0.6's AI drives the same footwork. Both only have to keep this
    /// component's Velocity meaningful, and the fist rig is unaffected.
    /// </summary>
    public class BodyMomentum : MonoBehaviour
    {
        [Tooltip("Where body velocity is read from. V0.2 swaps the source for the active " +
                 "ragdoll's torso without the limbs noticing.")]
        [SerializeField] FighterMovement movement;

        Vector3 lastVelocity;
        Vector3 acceleration;
        bool warned;

        /// <summary>The fighter's world-space velocity right now — what the limbs get carried by.</summary>
        public Vector3 Velocity
        {
            get { return movement != null ? movement.CurrentVelocity : Vector3.zero; }
        }

        public float Speed { get { return Velocity.magnitude; } }

        /// <summary>
        /// Change in body velocity over the last physics step, per second. Debug readout only —
        /// the carry impulse is driven from the velocity delta itself so that it stays exact
        /// regardless of how many physics steps fall inside a frame.
        /// </summary>
        public Vector3 Acceleration { get { return acceleration; } }

        void Awake()
        {
            if (movement == null) movement = GetComponent<FighterMovement>();
            if (movement == null && !warned)
            {
                warned = true;
                Debug.LogError("[GlassJaw] BodyMomentum on '" + name + "' has no FighterMovement " +
                               "to read velocity from — footwork will not reach the fists.", this);
            }
            lastVelocity = Velocity;
        }

        void FixedUpdate()
        {
            Vector3 now = Velocity;
            acceleration = (now - lastVelocity) / Mathf.Max(Time.fixedDeltaTime, 1e-5f);
            lastVelocity = now;
        }
    }
}
