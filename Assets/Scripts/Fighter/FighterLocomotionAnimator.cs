using UnityEngine;

namespace GlassJaw
{
    /// <summary>
    /// Placeholder visual layer: feeds the fighter's current speed to an idle/walk blend so the
    /// legs move while you playtest the footwork.
    ///
    /// This is NOT the real system. V0.2c replaces it — there the walk clip becomes the *target
    /// pose source* for the active ragdoll's joint drives rather than a clip played on top of a
    /// kinematic body. Deleting this component and its Animator Controller is the first step of
    /// that slice; nothing else depends on it.
    /// </summary>
    [RequireComponent(typeof(FighterMovement))]
    public class FighterLocomotionAnimator : MonoBehaviour
    {
        [SerializeField] Animator animator;
        [SerializeField] FighterMovement movement;
        [SerializeField] string speedParameter = "Speed";
        [SerializeField] float damping = 0.08f;

        int speedHash;

        void Awake()
        {
            if (movement == null) movement = GetComponent<FighterMovement>();
            if (animator == null) animator = GetComponentInChildren<Animator>();
            speedHash = Animator.StringToHash(speedParameter);
        }

        void Update()
        {
            if (animator == null || movement == null || movement.Tuning == null) return;

            // Normalised against advance speed so the blend reaches full walk on a straight step in.
            float reference = Mathf.Max(0.01f, movement.Tuning.advanceSpeed);
            float normalised = Mathf.Clamp01(movement.Speed / reference);
            animator.SetFloat(speedHash, normalised, damping, Time.deltaTime);
        }
    }
}
