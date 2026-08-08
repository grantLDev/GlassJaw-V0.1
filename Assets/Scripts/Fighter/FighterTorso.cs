using UnityEngine;

namespace GlassJaw
{
    /// <summary>
    /// V0.1 — the fighter's own body as something solid, so the arms cannot swing through it.
    ///
    /// Until now the only collider on the fighter was the CharacterController capsule, and the
    /// fist rig was told to ignore it (otherwise the movement capsule, which is as wide as the
    /// fighter's whole stance, would have batted the arms out of the guard). That left nothing
    /// in the middle: a hook thrown across the body passed straight through the chest, and the
    /// arm's own weight could settle inside the ribs while swaying.
    ///
    /// So the torso gets a collider of its own — narrower than the movement capsule, shaped
    /// like a ribcage, and attached to the same kinematic chest Rigidbody the arms already hang
    /// off. Three things fall out of that arrangement, and all three are why it is arranged
    /// this way:
    ///
    /// 1. The upper arms are jointed to the chest body with `enableCollision = false`, so the
    ///    shoulder does not grind against the torso it is attached to.
    /// 2. The forearms and fists are *not* jointed to the chest, so they do collide with it —
    ///    which is exactly the pair that was passing through.
    /// 3. The CharacterController would otherwise collide with this box every single step,
    ///    since the box lives inside the capsule and travels with it. That is what this
    ///    component exists to switch off; there is no inspector setting for it.
    ///
    /// V0.2 replaces the kinematic chest with the active ragdoll torso. This collider is what
    /// that torso inherits, and V0.3 reads it as the body hit zone — so it is deliberately
    /// sized like a real chest rather than to whatever merely stops the arms.
    /// </summary>
    [DisallowMultipleComponent]
    public class FighterTorso : MonoBehaviour
    {
        [Tooltip("The solid torso. Built by GlassJaw/V0.1/Build Torso, sized off the skeleton.")]
        [SerializeField] Collider torso;

        [Tooltip("The fighter's movement capsule. Collision between it and the torso is " +
                 "switched off at Awake — they occupy the same space by design.")]
        [SerializeField] CharacterController capsule;

        [Tooltip("Where the torso's surface properties are read from. Applied at Awake rather " +
                 "than baked into an asset so they stay re-tunable by feel like everything else.")]
        [SerializeField] BodyTuning tuning;

        PhysicsMaterial material;

        /// <summary>The torso collider, for V0.3's body hit zone.</summary>
        public Collider Collider { get { return torso; } }

        void Awake()
        {
            if (torso == null)
            {
                Debug.LogError("[GlassJaw] FighterTorso on '" + name + "' has no collider — the " +
                               "fighter's arms will still pass through their own body. Run " +
                               "GlassJaw/V0.1/Build Torso.", this);
                return;
            }

            ApplySurface();

            if (capsule == null) capsule = GetComponent<CharacterController>();

            // Not fatal when absent: a fighter without a CharacterController (V0.2's ragdoll,
            // V0.6's AI) has no movement capsule for the torso to fight in the first place.
            if (capsule != null) Physics.IgnoreCollision(torso, capsule, true);
        }

        void OnDestroy()
        {
            if (material != null) Destroy(material);
        }

        /// <summary>
        /// The torso is something the fighter's own arm lands on, so it wants to absorb rather
        /// than return: no bounce, and little enough friction that a hook crossing the chest
        /// slides off instead of catching and dragging the swing with it.
        /// </summary>
        void ApplySurface()
        {
            if (tuning == null) return;

            material = new PhysicsMaterial("GlassJaw Torso (runtime)");
            material.bounciness = tuning.torsoBounciness;
            material.dynamicFriction = tuning.torsoFriction;
            material.staticFriction = tuning.torsoFriction;
            material.bounceCombine = PhysicsMaterialCombine.Minimum;
            material.frictionCombine = PhysicsMaterialCombine.Minimum;

            // sharedMaterial, not material: the latter is the "give me my own copy" accessor,
            // and this already is our own copy — going through it would leave a second one
            // behind that nothing ever destroys.
            torso.sharedMaterial = material;
        }
    }
}
