using UnityEngine;

namespace GlassJaw
{
    /// <summary>
    /// Tuning values for the fighter's body. Everything here gets re-tuned by feel during
    /// playtesting, so it lives in a ScriptableObject rather than in code.
    ///
    /// V0.1 only needs the footwork block. The active-ragdoll joint drive strengths and
    /// balance-recovery rates described in 07-unity-project-structure.md land here in V0.2,
    /// alongside these values, not in a separate asset.
    /// </summary>
    [CreateAssetMenu(menuName = "GlassJaw/Body Tuning", fileName = "BodyTuning")]
    public class BodyTuning : ScriptableObject
    {
        [Header("Footwork — top speeds (metres/second)")]
        [Tooltip("Forward. Deliberately slower than an arcade brawler — this is bare-knuckle " +
                 "footwork pacing, closer to a real fighter stepping in than a sprint.")]
        public float advanceSpeed = 1.6f;

        [Tooltip("Backward. Retreating is slower than advancing — you cannot simply outrun " +
                 "pressure by holding S.")]
        public float retreatSpeed = 1.2f;

        [Tooltip("Lateral (circling). Sits between advance and retreat.")]
        public float lateralSpeed = 1.35f;

        [Header("Footwork — response (seconds to reach target velocity)")]
        [Tooltip("How quickly the body reaches the velocity the input is asking for. This is " +
                 "NOT a momentum system the player has to manage — it is short on purpose. " +
                 "Raise it for heavier, more committed steps; drop it toward 0 for instant, " +
                 "twitchy footwork.")]
        public float accelerationTime = 0.10f;

        [Tooltip("How quickly the body settles once input stops. Kept shorter than " +
                 "accelerationTime so planting your feet feels decisive.")]
        public float decelerationTime = 0.07f;

        [Header("Grounding")]
        [Tooltip("Gravity applied through the CharacterController. Not a physics force on the " +
                 "body — V0.1 is explicitly kinematic; this only keeps the fighter on the floor.")]
        public float gravity = -18f;

        [Tooltip("Small downward velocity held while grounded so the controller stays seated " +
                 "on the floor collider.")]
        public float groundedStick = -2f;

        [Header("Torso — the solid body the fighter's own arms cannot swing through")]
        [Tooltip("Torso width as a fraction of the fighter's own shoulder span, measured off " +
                 "the skeleton. Below 1 on purpose: the box wants to be the ribcage between " +
                 "the shoulder joints, not a slab as wide as the shoulders themselves, or the " +
                 "arms are held off the body even in guard.")]
        [Range(0.3f, 1.4f)] public float torsoWidth = 0.78f;

        [Tooltip("Torso front-to-back depth as a fraction of its width. A human chest is " +
                 "roughly 0.6 as deep as it is wide. This is the value that decides whether a " +
                 "hook stops against the ribs or slides across them, and it is the one to drop " +
                 "if the guard pose ends up resting inside the box.")]
        [Range(0.2f, 1.2f)] public float torsoDepth = 0.62f;

        [Tooltip("Torso height as a fraction of the measured hips-to-neck distance. Slightly " +
                 "under 1 so the box does not reach up into the chin and block the guard, nor " +
                 "down past the hips where the legs are.")]
        [Range(0.3f, 1.2f)] public float torsoHeight = 0.86f;

        [Tooltip("Bounce the arms get off the torso. Zero: an arm hitting its own ribs should " +
                 "stop dead, not spring away — a springy torso would read as the fighter " +
                 "shoving their own punch back out.")]
        [Range(0f, 1f)] public float torsoBounciness = 0f;

        [Tooltip("Friction between the arms and the torso. Low, so an arm sweeping across the " +
                 "chest slides rather than catching and dragging the whole swing sideways.")]
        [Range(0f, 1f)] public float torsoFriction = 0.15f;
    }
}
