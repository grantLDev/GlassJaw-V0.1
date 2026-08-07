using UnityEngine;
using UnityEngine.InputSystem;

namespace GlassJaw
{
    /// <summary>
    /// V0.1 — WASD ring footwork.
    ///
    /// Per 01-version-roadmap.md: "input drives a target velocity/pose, readable and
    /// effortless for the player — no momentum or acceleration curve to fight", and
    /// "no physics forces on the body yet".
    ///
    /// So this is deliberately kinematic: input maps to a target velocity, the current
    /// velocity converges on it over a short tunable window, and the result is handed to a
    /// CharacterController. No Rigidbody, no AddForce, nothing for the physics solver to
    /// push back against. V0.2 replaces the CharacterController with an active ragdoll that
    /// this same target velocity feeds, which is why the target is exposed as a property
    /// rather than kept private — FootworkTargetProvider will read it.
    ///
    /// Movement is stance-relative (W steps the way the fighter faces). There is no rotation
    /// input in V0.1; the camera aiming layer that turns the fighter arrives in V0.7.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class FighterMovement : MonoBehaviour
    {
        [SerializeField] BodyTuning tuning;
        [SerializeField] InputActionAsset inputActions;
        [SerializeField] string moveActionPath = "Player/Move";

        CharacterController controller;
        InputAction moveAction;
        Vector3 horizontalVelocity;
        Vector3 smoothRef;
        float verticalVelocity;
        bool warnedMissingTuning;

        /// <summary>Raw stick/WASD input this frame, clamped to the unit circle.</summary>
        public Vector2 MoveInput { get; private set; }

        /// <summary>Velocity the input is asking for, in world space.</summary>
        public Vector3 TargetVelocity { get; private set; }

        /// <summary>Velocity actually being applied this frame, in world space.</summary>
        public Vector3 CurrentVelocity { get { return horizontalVelocity; } }

        public float Speed { get { return horizontalVelocity.magnitude; } }
        public bool IsGrounded { get { return controller != null && controller.isGrounded; } }
        public BodyTuning Tuning { get { return tuning; } }

        void Awake()
        {
            controller = GetComponent<CharacterController>();
            if (inputActions != null)
                moveAction = inputActions.FindAction(moveActionPath, false);

            if (moveAction == null)
                Debug.LogError("[GlassJaw] FighterMovement could not find input action '" +
                               moveActionPath + "'. WASD will do nothing.", this);
        }

        void OnEnable()
        {
            if (moveAction != null) moveAction.Enable();
        }

        void OnDisable()
        {
            if (moveAction != null) moveAction.Disable();
        }

        void Update()
        {
            if (tuning == null)
            {
                if (!warnedMissingTuning)
                {
                    warnedMissingTuning = true;
                    Debug.LogError("[GlassJaw] FighterMovement has no BodyTuning assigned.", this);
                }
                return;
            }

            Vector2 input = moveAction != null ? moveAction.ReadValue<Vector2>() : Vector2.zero;
            // Clamp rather than normalise so partial stick deflection still reads as a slower step,
            // while a diagonal WASD press (1,1) does not outrun a straight one.
            if (input.sqrMagnitude > 1f) input = input.normalized;
            MoveInput = input;

            // Advancing, retreating and circling are all different speeds — that asymmetry is
            // most of what makes footwork read as boxing rather than as a twin-stick character.
            float forwardSpeed = input.y >= 0f ? tuning.advanceSpeed : tuning.retreatSpeed;
            Vector3 stanceLocal = new Vector3(input.x * tuning.lateralSpeed, 0f, input.y * forwardSpeed);
            TargetVelocity = transform.TransformDirection(stanceLocal);

            float smoothTime = TargetVelocity.sqrMagnitude > horizontalVelocity.sqrMagnitude
                ? tuning.accelerationTime
                : tuning.decelerationTime;

            horizontalVelocity = Vector3.SmoothDamp(
                horizontalVelocity, TargetVelocity, ref smoothRef,
                Mathf.Max(0.0001f, smoothTime), Mathf.Infinity, Time.deltaTime);

            if (controller.isGrounded && verticalVelocity < 0f)
                verticalVelocity = tuning.groundedStick;
            else
                verticalVelocity += tuning.gravity * Time.deltaTime;

            controller.Move((horizontalVelocity + Vector3.up * verticalVelocity) * Time.deltaTime);
        }
    }
}
