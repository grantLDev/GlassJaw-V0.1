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
    }
}
