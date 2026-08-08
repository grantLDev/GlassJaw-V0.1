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
    /// Slice status: the target is now driven continuously from raw pointer delta, integrated
    /// 1:1 into the plane the fighter faces, with the *speed* of that motion extending the arm.
    /// Nothing samples the input once and decides what it was; every physics step just moves a
    /// point and lets the PD controller and the joint chain answer for it.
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

        [Tooltip("The basis pointer delta is interpreted in: X is the fighter's right, Y its up, " +
                 "Z the way it faces. The fighter root, not the chest — the chest bone's axes " +
                 "are whatever Mixamo baked into the skeleton. Falls back to transform.root.")]
        [SerializeField] Transform stanceRoot;

        [Tooltip("The fighter's own motion, so footwork is carried through to the arm. Optional: " +
                 "without it the limb simply is not carried by the body.")]
        [SerializeField] BodyMomentum bodyMomentum;

        // Joint-space frames and rest pose, captured once so drive targets can be expressed in
        // ordinary local-rotation terms (V0.2e swaps rest poses per guard stance).
        Quaternion shoulderStart, elbowStart, wristStart;
        Quaternion shoulderRest, elbowRest, wristRest;

        float stateTimer;
        Vector3 lastTargetPosition;
        Vector3 targetVelocity;
        Vector3 appliedForce;
        bool warnedIncomplete;

        // Where the target sits when the fist is in guard, and the frame that rest position and
        // every input-driven offset from it are expressed in.
        Transform targetParent;
        Vector3 restTargetLocal;
        float armLength;

        // Input state. pendingInput accumulates whatever arrived since the last physics step —
        // Update runs at frame rate and FixedUpdate does not, so deltas are banked rather than
        // read, or a fast frame would quietly drop half the player's motion.
        Vector2 pendingInput;
        Vector2 inputVelocity;
        Vector3 targetOffset;
        Vector3 targetOffsetSmoothRef;

        // Body velocity as of the last step that carried the arm. The carry is driven off the
        // *change* since then rather than off an acceleration reading, so every metre/second the
        // body gains is handed to the arm exactly once no matter how the physics steps land
        // inside a frame.
        Vector3 carriedBodyVelocity;
        Vector3 carryDeltaV;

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

        /// <summary>
        /// Where the target currently sits relative to the guard, in stance space (X right,
        /// Y up, Z the way the fighter faces). This is the entire output of the input layer —
        /// there is no other state describing "what is being thrown".
        /// </summary>
        public Vector3 TargetOffset { get { return targetOffset; } }

        /// <summary>Low-passed pointer velocity driving the arm right now, in pixels/second.</summary>
        public Vector2 InputVelocity { get { return inputVelocity; } }

        /// <summary>
        /// Velocity handed to the arm by the body's own motion last physics step, in m/s. Zero
        /// at a standstill and at a constant walk — it is only non-zero while the footwork is
        /// changing speed or direction, which is when a step is actually being put into a punch.
        /// </summary>
        public Vector3 CarryDeltaV { get { return carryDeltaV; } }

        /// <summary>Speed the body is carrying this limb at, in m/s. Debug/HUD readout.</summary>
        public float BodySpeed { get { return bodyMomentum != null ? bodyMomentum.Speed : 0f; } }

        /// <summary>Length of this arm, shoulder to fist, measured off the skeleton at Awake.</summary>
        public float ArmLength { get { return armLength; } }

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

            // The target's parent is the chest, so the guard position rides the body for free —
            // step forward and the fist is carried with you rather than left behind in world
            // space. Input offsets are applied on top of that, never instead of it.
            targetParent = targetPoint.parent != null ? targetPoint.parent : transform;
            restTargetLocal = targetPoint.localPosition;

            if (stanceRoot == null) stanceRoot = transform.root;

            // Measured off the actual skeleton rather than authored: reach and extension are
            // then correct for whatever rig is imported, at whatever scale, with no constant
            // in code to go stale when the fighter model changes.
            armLength = Vector3.Distance(upperArm.transform.position, forearm.transform.position) +
                        Vector3.Distance(forearm.transform.position, hand.transform.position) +
                        Vector3.Distance(hand.transform.position, hand.worldCenterOfMass);

            if (bodyMomentum == null) bodyMomentum = GetComponentInParent<BodyMomentum>();
            carriedBodyVelocity = bodyMomentum != null ? bodyMomentum.Velocity : Vector3.zero;

            ApplyRestPose();
            ApplyGain(tuning.idleGain);
            ApplyProjection();

            if (ignoredColliders != null) IgnoreOwnBody();

            lastTargetPosition = targetPoint.position;
            State = FistState.Idle;
        }

        void OnValidate()
        {
            // Tuning is edited live during playtests; push spring changes through immediately.
            if (Application.isPlaying && Complete) ApplyTuning();
        }

        /// <summary>
        /// Re-reads everything the tuning asset controls on the joints. Called at Awake, when the
        /// inspector is touched mid-play, and by the smoke tests when they sweep a tuning value.
        /// </summary>
        public void ApplyTuning()
        {
            if (!Complete) return;
            ApplyGain(GainForState(State));
            ApplyProjection();
        }

        /// <summary>Mouse-down (or AI equivalent): the limb goes physics-live.</summary>
        public void Activate()
        {
            if (!enabled || !CanActivate) return;
            State = FistState.Active;
            stateTimer = 0f;

            // Every strike starts from the guard: whatever the last one left behind, or a
            // half-finished return, is not part of this one.
            pendingInput = Vector2.zero;
            inputVelocity = Vector2.zero;
            targetOffset = Vector3.zero;
            targetOffsetSmoothRef = Vector3.zero;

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
        /// Feeds one frame of steering input at the limb: a 2D delta in pointer units, X to the
        /// fighter's right and Y up. Ignored unless this fist is Active.
        ///
        /// Deliberately a raw delta and nothing else. It is not a direction, not an intent, not
        /// a target — nothing on this side of the call knows or can ask what the player is
        /// trying to throw, which is what makes 06-ai-opponent.md's AI able to drive an
        /// identical rig by generating the same deltas rather than a parallel force formula.
        ///
        /// Deltas accumulate until the next physics step consumes them, so calling this more
        /// than once between FixedUpdates adds motion rather than replacing it.
        /// </summary>
        public void AddInputDelta(Vector2 delta)
        {
            if (!enabled || State != FistState.Active) return;
            pendingInput += delta;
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

            // Before anything else: the body's motion is the frame this whole limb lives in.
            CarryWithBody();

            // Move the target before anything reads it, so the fist is chasing this step's
            // input rather than last step's.
            UpdateTargetFromInput(dt);

            // The target rides the chest and is also being swept by the player's own input, so
            // its motion has to come out of the damping term — otherwise every step taken and
            // every sweep thrown would read as the fist being yanked backwards.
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
        /// Optional trim on how hard the body throws the arm around, applied every physics step
        /// in every state. Off by default, and the reason it is off is worth keeping written down.
        ///
        /// Carrying the arm is the shoulder constraint's job, not this one's. The arm is welded
        /// to the chest and the chest moves with the footwork, so the only way the constraint can
        /// be satisfied is for the arm to travel at the body's speed — that *is* the
        /// body-momentum contribution, and it arrives without a line of code running. Measured,
        /// the fist covers 0.97 of the ground the body covers while walking in guard, which is
        /// as close to "carried" as a spring-driven limb gets. Adding impulse on top of that
        /// pushed it to 1.05 — past the body, which no attached arm should manage.
        ///
        /// So this stays as a dial rather than a mechanism: raise bodyCarry to exaggerate
        /// footwork past what the body physically imparts. It is still a vector add, so a step
        /// along the strike reinforces it, a step away drains it, and a step across it bends the
        /// path — there is no test anywhere for whether the step "matched" the punch, and nowhere
        /// to put one.
        /// </summary>
        void CarryWithBody()
        {
            if (bodyMomentum == null) { carryDeltaV = Vector3.zero; return; }

            Vector3 bodyVelocity = bodyMomentum.Velocity;
            Vector3 deltaV = (bodyVelocity - carriedBodyVelocity) * tuning.bodyCarry;
            carriedBodyVelocity = bodyVelocity;
            carryDeltaV = deltaV;

            if (deltaV.sqrMagnitude < 1e-10f) return;

            for (int i = 0; i < bones.Length; i++)
                bones[i].AddForce(deltaV, ForceMode.VelocityChange);
        }

        /// <summary>
        /// Turns banked pointer delta into a target position, every physics step, unconditionally.
        ///
        /// Two things happen here and neither of them is a decision:
        ///
        /// 1. The delta is integrated 1:1 into the plane the fighter faces — mouse motion *is*
        ///    arm motion, so the path the player draws is the path the target takes, including
        ///    every hesitation, correction and mid-swing redirection in it.
        ///
        /// 2. The low-passed *speed* of that motion extends the arm forward. Committing to a
        ///    sweep reaches; drifting the mouse around does not. The filter runs on the velocity
        ///    vector rather than its magnitude specifically so that a fast scribble — which
        ///    averages out to nearly no motion — stays a guard adjustment, while a fast
        ///    directed sweep keeps its magnitude and extends. That falls out of the arithmetic;
        ///    nothing here compares the input against a shape or a threshold-with-a-name.
        ///
        /// What kind of punch this is is never asked and could not be answered from anything in
        /// this method. See 02-punch-system.md.
        /// </summary>
        void UpdateTargetFromInput(float dt)
        {
            Vector2 raw = pendingInput;
            pendingInput = Vector2.zero;

            if (State == FistState.Active)
            {
                Vector2 instantaneous = raw / Mathf.Max(dt, 1e-5f);
                float blend = tuning.inputVelocitySmoothTime > 1e-4f
                    ? 1f - Mathf.Exp(-dt / tuning.inputVelocitySmoothTime)
                    : 1f;
                inputVelocity += (instantaneous - inputVelocity) * blend;

                targetOffset.x += raw.x * tuning.targetMetresPerPixel;
                targetOffset.y += raw.y * tuning.targetMetresPerPixel;

                float commitment = tuning.extensionInputSpeed > 1e-4f
                    ? Mathf.Clamp01(inputVelocity.magnitude / tuning.extensionInputSpeed)
                    : 0f;
                targetOffset.z = armLength * tuning.extensionReach * commitment;

                targetOffsetSmoothRef = Vector3.zero;
            }
            else
            {
                // Not being driven: slide the target home so the guard is where the next strike
                // starts from, and so the tension readout means something during recovery.
                inputVelocity = Vector2.zero;
                targetOffset = Vector3.SmoothDamp(targetOffset, Vector3.zero, ref targetOffsetSmoothRef,
                                                  Mathf.Max(1e-4f, tuning.targetReturnSmoothTime),
                                                  Mathf.Infinity, dt);
            }

            Vector3 desired = targetParent.TransformPoint(restTargetLocal) +
                              stanceRoot.rotation * targetOffset;

            // An arm cannot reach past its own length. Clamping the target to that sphere keeps
            // a big sweep from parking it somewhere the fist can never be — past the limit the
            // PD controller stops being a follow and becomes a constant pull in one direction,
            // which is the one way this could start feeling like a fixed force per input.
            Vector3 shoulder = upperArm.transform.position;
            Vector3 fromShoulder = desired - shoulder;
            float limit = armLength * tuning.reachLimit;
            if (fromShoulder.sqrMagnitude > limit * limit)
                desired = shoulder + fromShoulder.normalized * limit;

            targetPoint.position = desired;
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

        /// <summary>
        /// Pushes PunchTuning.jointProjection onto the chain. Lives in tuning rather than in the
        /// joint setup because it is a suspect worth being able to switch off mid-playtest: a
        /// written, non-simulated chest opens a gap at the shoulder every step of footwork, and
        /// projection closing that gap by teleporting is a plausible way for the arm to end up
        /// with momentum nobody paid for. It measured clean either way, so it stays as authored.
        /// </summary>
        void ApplyProjection()
        {
            var mode = tuning.jointProjection
                ? JointProjectionMode.PositionAndRotation
                : JointProjectionMode.None;

            shoulderJoint.projectionMode = mode;
            elbowJoint.projectionMode = mode;
            wristJoint.projectionMode = mode;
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
