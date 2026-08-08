using UnityEngine;

namespace GlassJaw
{
    /// <summary>
    /// V0.1 — the physics-driven limb itself: shoulder → elbow → wrist as real Rigidbodies
    /// and ConfigurableJoints on the Mixamo skeleton's own bones, plus a physics target the
    /// fist is pulled toward while the limb is active.
    ///
    /// This is the *limb*, not the input. It exposes Activate/Release and a target point, and
    /// knows nothing about mice — 06-ai-opponent.md needs the AI driving an identical rig
    /// through the same API, so anything that reads a mouse lives in FistController instead.
    ///
    /// There is no punch classification anywhere in here, and no place to put one: the limb
    /// is pulled toward wherever its target currently is, and whatever path it traces getting
    /// there is the punch. See 02-punch-system.md.
    ///
    /// Slice status: this slice builds the rig and the attach/release behaviour. The target
    /// point is currently parked at the guard rest position — the next checklist item is what
    /// moves it from raw mouse delta.
    /// </summary>
    public class FistRig : MonoBehaviour
    {
        public enum FistState { Idle, Active, Recovering }

        [SerializeField] PunchTuning tuning;

        [Header("Chain (shoulder → elbow → wrist), set up by GlassJaw/V0.1/Build Fist Rig")]
        [SerializeField] Rigidbody upperArm;
        [SerializeField] Rigidbody forearm;
        [SerializeField] Rigidbody hand;
        [SerializeField] ConfigurableJoint shoulderJoint;
        [SerializeField] ConfigurableJoint elbowJoint;
        [SerializeField] ConfigurableJoint wristJoint;

        [Tooltip("Where the fist is pulled toward while Active. Parented under the chest, so it " +
                 "travels with the body — footwork momentum reaches the fist through this.")]
        [SerializeField] Transform targetPoint;

        [Tooltip("Colliders the arm must never collide with — its own fighter's body/capsule.")]
        [SerializeField] Collider[] ignoredColliders;

        // Joint-space frames and rest pose, captured once so drive targets can be expressed in
        // ordinary local-rotation terms (V0.2e swaps rest poses per guard stance).
        Quaternion shoulderStart, elbowStart, wristStart;
        Quaternion shoulderRest, elbowRest, wristRest;

        float stateTimer;
        Vector3 lastTargetPosition;
        Vector3 targetVelocity;
        Vector3 appliedForce;
        bool warnedIncomplete;

        // Physics-authoritative pose, held across the Animator's write. See ReclaimBones.
        Rigidbody[] bones;
        Vector3[] bonePositions;
        Quaternion[] boneRotations;
        bool posesCaptured;
        float overwriteReportTimer;
        bool overwriteReported;

        public FistState State { get; private set; }

        /// <summary>Whether input is allowed to start a new strike on this fist right now.</summary>
        public bool CanActivate { get { return State == FistState.Idle; } }

        /// <summary>Fist speed in world space — the number V0.3 resolves impact force from.</summary>
        public Vector3 FistVelocity { get { return hand != null ? hand.linearVelocity : Vector3.zero; } }

        /// <summary>How far the fist is from its physics target: the "tension" in the limb.</summary>
        public float TargetTension
        {
            get
            {
                if (hand == null || targetPoint == null) return 0f;
                return Vector3.Distance(hand.worldCenterOfMass, targetPoint.position);
            }
        }

        /// <summary>Force applied to the fist by the follow controller last physics step.</summary>
        public Vector3 AppliedForce { get { return appliedForce; } }

        public PunchTuning Tuning { get { return tuning; } }
        public Transform TargetPoint { get { return targetPoint; } }
        public Rigidbody Hand { get { return hand; } }

        bool Complete
        {
            get
            {
                return tuning != null && upperArm != null && forearm != null && hand != null &&
                       shoulderJoint != null && elbowJoint != null && wristJoint != null &&
                       targetPoint != null;
            }
        }

        void Awake()
        {
            if (!Complete)
            {
                Warn();
                enabled = false;
                return;
            }

            // The prefab is saved posed in guard, and the arm bones are masked out of the
            // Animator, so whatever the bones are sitting at right now *is* the rest pose.
            // One source of truth: re-pose the prefab and the guard changes, no code edit.
            shoulderStart = shoulderRest = upperArm.transform.localRotation;
            elbowStart = elbowRest = forearm.transform.localRotation;
            wristStart = wristRest = hand.transform.localRotation;

            // Parent-first: restoring a parent's world pose drags its children with it, so the
            // child has to be put back afterwards.
            bones = new[] { upperArm, forearm, hand };
            bonePositions = new Vector3[bones.Length];
            boneRotations = new Quaternion[bones.Length];

            ApplyRestPose();
            ApplyGain(tuning.idleGain);

            if (ignoredColliders != null) IgnoreOwnBody();

            lastTargetPosition = targetPoint.position;
            State = FistState.Idle;
        }

        void OnValidate()
        {
            // Tuning is edited live during playtests; push spring changes through immediately.
            if (Application.isPlaying && Complete) ApplyGain(GainForState(State));
        }

        /// <summary>Mouse-down (or AI equivalent): the limb goes physics-live.</summary>
        public void Activate()
        {
            if (!enabled || !CanActivate) return;
            State = FistState.Active;
            stateTimer = 0f;
            ApplyGain(tuning.activeGain);
        }

        /// <summary>Mouse-up: stop driving the fist and let the chain haul the arm back to guard.</summary>
        public void Release()
        {
            if (!enabled || State != FistState.Active) return;
            State = FistState.Recovering;
            stateTimer = 0f;
            appliedForce = Vector3.zero;
            ApplyGain(tuning.recoveryGain);
        }

        /// <summary>
        /// Moves the physics target. The next checklist item feeds this from raw mouse delta;
        /// until then the target stays parked and the rig is exercised by dragging it in the
        /// scene view during play, or by walking so the body carries it.
        /// </summary>
        public void SetTargetLocalPosition(Vector3 localPosition)
        {
            if (targetPoint != null) targetPoint.localPosition = localPosition;
        }

        /// <summary>
        /// Runs before the Animator evaluates: remember where physics actually put the arm.
        /// </summary>
        void Update()
        {
            CaptureBones();
        }

        /// <summary>
        /// Runs after the Animator has written the skeleton — put the arm back.
        ///
        /// An AvatarMask on the controller's *base* layer does not stop a humanoid Animator
        /// writing the masked bones; it was measured overwriting this arm by ~6.5 degrees a
        /// frame. That write teleports the arm rigidbodies, which zeroes out the joint drives
        /// (they see a body already at its target) and leaves the arm hanging in the animated
        /// pose no matter how stiff the springs are. The mask is still set — it costs nothing
        /// and helps where it does work — but this is what actually keeps physics authoritative.
        /// </summary>
        void LateUpdate()
        {
            ReportOverwriteOnce();
            RestoreBones();
        }

        void CaptureBones()
        {
            for (int i = 0; i < bones.Length; i++)
            {
                bonePositions[i] = bones[i].transform.position;
                boneRotations[i] = bones[i].transform.rotation;
            }
            posesCaptured = true;
        }

        void RestoreBones()
        {
            if (!posesCaptured) return;
            for (int i = 0; i < bones.Length; i++)
                bones[i].transform.SetPositionAndRotation(bonePositions[i], boneRotations[i]);
        }

        void ReportOverwriteOnce()
        {
            if (overwriteReported || !posesCaptured) return;

            overwriteReportTimer += Time.deltaTime;
            if (overwriteReportTimer < 1f) return;
            overwriteReported = true;

            float drift = Quaternion.Angle(boneRotations[0], bones[0].transform.rotation);
            if (drift > 0.5f)
                Debug.Log("[GlassJaw] '" + name + "': the Animator is overwriting this arm by " +
                          drift.ToString("0.0") + " degrees a frame; FistRig is reclaiming it in " +
                          "LateUpdate. Expected — the base-layer avatar mask does not suppress " +
                          "humanoid transform writes.", this);
        }

        void FixedUpdate()
        {
            // The captured pose is interpolated for rendering, not the pose the solver left the
            // body in. Writing it back above dirties the transform, so hand the authoritative
            // pose to the transform before the physics step syncs it — otherwise every step
            // would nudge the body by up to one frame of interpolation and quietly inject energy.
            for (int i = 0; i < bones.Length; i++)
                bones[i].transform.SetPositionAndRotation(bones[i].position, bones[i].rotation);

            float dt = Time.fixedDeltaTime;

            // The target rides the chest, so its own motion has to come out of the damping term
            // or every step the player takes would read as the fist being yanked backwards.
            Vector3 targetNow = targetPoint.position;
            targetVelocity = (targetNow - lastTargetPosition) / Mathf.Max(dt, 1e-5f);
            lastTargetPosition = targetNow;

            stateTimer += dt;

            switch (State)
            {
                case FistState.Active:
                    DriveFistTowardTarget(targetNow);
                    break;

                case FistState.Recovering:
                    appliedForce = Vector3.zero;
                    if (stateTimer >= tuning.recoveryTime)
                    {
                        State = FistState.Idle;
                        stateTimer = 0f;
                        ApplyGain(tuning.idleGain);
                    }
                    break;
            }

        }

        /// <summary>
        /// A PD controller pulling the fist rigidbody toward the target point. Force is capped,
        /// so the arm is allowed to fail to keep up — that shortfall is what makes a rushed
        /// input produce a physically rushed swing instead of a clean one.
        /// </summary>
        void DriveFistTowardTarget(Vector3 target)
        {
            Vector3 offset = target - hand.worldCenterOfMass;
            Vector3 relativeVelocity = hand.linearVelocity - targetVelocity;

            Vector3 force = offset * tuning.fistFollowSpring - relativeVelocity * tuning.fistFollowDamper;
            appliedForce = Vector3.ClampMagnitude(force, tuning.fistFollowMaxForce);

            hand.AddForce(appliedForce, ForceMode.Force);
        }

        void ApplyRestPose()
        {
            SetJointTargetLocalRotation(shoulderJoint, shoulderRest, shoulderStart);
            SetJointTargetLocalRotation(elbowJoint, elbowRest, elbowStart);
            SetJointTargetLocalRotation(wristJoint, wristRest, wristStart);
        }

        float GainForState(FistState state)
        {
            switch (state)
            {
                case FistState.Active: return tuning.activeGain;
                case FistState.Recovering: return tuning.recoveryGain;
                default: return tuning.idleGain;
            }
        }

        void ApplyGain(float gain)
        {
            SetSlerpDrive(shoulderJoint, tuning.shoulderSpring * gain, tuning.shoulderDamper * gain);
            SetSlerpDrive(elbowJoint, tuning.elbowSpring * gain, tuning.elbowDamper * gain);
            SetSlerpDrive(wristJoint, tuning.wristSpring * gain, tuning.wristDamper * gain);
        }

        void SetSlerpDrive(ConfigurableJoint joint, float spring, float damper)
        {
            var drive = joint.slerpDrive;
            drive.positionSpring = spring;
            drive.positionDamper = damper;
            drive.maximumForce = tuning.jointMaximumForce;
            joint.slerpDrive = drive;
        }

        void IgnoreOwnBody()
        {
            var mine = GetComponentsInChildren<Collider>();
            foreach (var other in ignoredColliders)
            {
                if (other == null) continue;
                foreach (var c in mine)
                {
                    if (c == null || c == other) continue;
                    Physics.IgnoreCollision(c, other, true);
                }
            }
        }

        void Warn()
        {
            if (warnedIncomplete) return;
            warnedIncomplete = true;
            Debug.LogError("[GlassJaw] FistRig on '" + name + "' is not fully wired. Run " +
                           "GlassJaw/V0.1/Build Fist Rig.", this);
        }

        /// <summary>
        /// ConfigurableJoint.targetRotation lives in the joint's own axis frame and is measured
        /// from the pose the joint was created in, not from the bone's local rotation — so a
        /// desired local rotation has to be converted before it means anything. Wrapped here so
        /// callers (and V0.2e's per-stance rest poses) can think in plain local rotations.
        /// </summary>
        static void SetJointTargetLocalRotation(ConfigurableJoint joint, Quaternion targetLocal,
                                                Quaternion startLocal)
        {
            Vector3 right = joint.axis;
            Vector3 forward = Vector3.Cross(joint.axis, joint.secondaryAxis).normalized;
            Vector3 up = Vector3.Cross(forward, right).normalized;

            Quaternion worldToJointSpace = Quaternion.LookRotation(forward, up);
            Quaternion result = Quaternion.Inverse(worldToJointSpace);
            result *= Quaternion.Inverse(targetLocal) * startLocal;
            result *= worldToJointSpace;

            joint.targetRotation = result;
        }

#if UNITY_EDITOR
        void OnDrawGizmos()
        {
            if (targetPoint == null) return;

            Gizmos.color = State == FistState.Active ? Color.red
                         : State == FistState.Recovering ? new Color(1f, 0.6f, 0f)
                         : Color.gray;
            Gizmos.DrawWireSphere(targetPoint.position, 0.05f);

            if (hand == null) return;
            Gizmos.DrawLine(hand.worldCenterOfMass, targetPoint.position);
        }
#endif
    }
}
