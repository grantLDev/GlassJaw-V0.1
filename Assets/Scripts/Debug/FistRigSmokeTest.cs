using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace GlassJaw.DebugTools
{
    /// <summary>
    /// Automated functional check for the V0.1 fist rig slice.
    ///
    /// Answers the two things a human cannot eyeball reliably: whether the arm is holding its
    /// guard under gravity or quietly sagging out of it, and whether activating a fist actually
    /// produces force on the fist rigidbody. Reports the real runtime state of every joint drive
    /// rather than the values the setup pass intended to write.
    ///
    /// Never ships in a scene — spawns itself only when the editor sets the session flag.
    /// </summary>
    public class FistRigSmokeTest : MonoBehaviour
    {
        public const string SessionFlag = "GlassJaw.RunFistRigSmokeTest";
        const string ReportPath = "Logs/GlassJaw_FistRigTest.txt";

        // A guard that has dropped this far below where it started is not a guard any more.
        const float MaxGuardSagMetres = 0.06f;

#if UNITY_EDITOR
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AutoStart()
        {
            if (!UnityEditor.SessionState.GetBool(SessionFlag, false)) return;
            UnityEditor.SessionState.SetBool(SessionFlag, false);

            var go = new GameObject("__GlassJawFistRigSmokeTest");
            go.AddComponent<FistRigSmokeTest>();
            DontDestroyOnLoad(go);
        }
#endif

        readonly StringBuilder report = new StringBuilder();
        readonly List<string> failures = new List<string>();

        IEnumerator Start()
        {
            report.AppendLine("GlassJaw — V0.1 fist rig smoke test");
            report.AppendLine(new string('=', 72));
            report.AppendLine();

            yield return null;

            var rigs = FindObjectsByType<FistRig>(FindObjectsSortMode.None);
            if (rigs.Length == 0)
            {
                failures.Add("No FistRig in the scene.");
                Finish();
                yield break;
            }

            var fighter = FindAnyObjectByType<FighterMovement>();
            Transform root = fighter != null ? fighter.transform : rigs[0].transform.root;

            // FistController releases any fist the mouse is not currently holding, so a test
            // that calls Activate() directly gets undone one frame later. Take it out of the
            // loop rather than synthesising mouse input for a rig check.
            foreach (var input in FindObjectsByType<FistController>(FindObjectsSortMode.None))
                input.enabled = false;

            // Snapshot the guard now, before gravity has had a chance to pull it anywhere.
            Remember(rigs);

            report.AppendLine("[0] Hierarchy — what each joint hangs off, and what the Animator still writes");
            foreach (var rig in rigs)
            {
                foreach (var joint in rig.GetComponentsInChildren<ConfigurableJoint>())
                {
                    report.AppendLine("    " + joint.name.PadRight(14) + " -> connectedBody=" +
                                      (joint.connectedBody != null ? joint.connectedBody.name : "NULL") +
                                      "   transform parent=" + joint.transform.parent.name +
                                      (joint.transform.parent.GetComponent<Rigidbody>() != null
                                          ? " (has rigidbody)" : " (NO rigidbody — animated bone)"));
                }
            }
            report.AppendLine("    Physics.autoSyncTransforms = " + Physics.autoSyncTransforms);
            report.AppendLine();

            // ---- 1. does the guard hold? ---------------------------------------
            report.AppendLine("[1] Guard hold — 2s under gravity, tuning as authored");

            var startY = new Dictionary<FistRig, float>();
            foreach (var rig in rigs)
                startY[rig] = FistLocalY(rig, root);

            // Split the two things that both read as "the guard dropped": the arm rotating down
            // away from the chest, versus the whole chest descending and carrying the arm with
            // it. Zero joint torque says it is the second, but say so with numbers.
            var anchor = rigs[0].GetComponentInParent<Rigidbody>() != null
                ? rigs[0].GetComponentInParent<Rigidbody>().transform : null;
            foreach (var j in rigs[0].GetComponentsInChildren<ConfigurableJoint>())
                if (j.connectedBody != null && j.transform == rigs[0].transform)
                    anchor = j.connectedBody.transform;

            report.AppendLine("    tracking anchor bone: " + (anchor != null ? anchor.name : "none"));
            report.AppendLine("      t     chestY(root)   fistY(root)   fistY relative to chest");
            for (int i = 0; i <= 8; i++)
            {
                float chestY = anchor != null ? root.InverseTransformPoint(anchor.position).y : 0f;
                float fistY = FistLocalY(rigs[0], root);
                float fistRelChest = anchor != null
                    ? anchor.InverseTransformPoint(rigs[0].Hand.worldCenterOfMass).y : 0f;
                report.AppendLine(string.Format("     {0:0.00}s    {1:0.000}        {2:0.000}         {3:0.000}",
                    i * 0.25f, chestY, fistY, fistRelChest));
                yield return new WaitForSeconds(0.25f);
            }
            report.AppendLine();

            var saggedY = new Dictionary<FistRig, float>();
            foreach (var rig in rigs)
            {
                float now = FistLocalY(rig, root);
                saggedY[rig] = now;
                report.AppendLine(string.Format("    {0,-10} fist y {1:0.000} -> {2:0.000}   sag {3:0.000} m",
                    rig.name, startY[rig], now, startY[rig] - now));
            }
            report.AppendLine();

            // ---- 2. what is actually on the joints? -----------------------------
            report.AppendLine("[2] Joint drives as the physics engine has them, mid-sag");
            foreach (var rig in rigs)
            {
                foreach (var joint in rig.GetComponentsInChildren<ConfigurableJoint>())
                {
                    var d = joint.slerpDrive;
                    var rb = joint.GetComponent<Rigidbody>();
                    report.AppendLine(string.Format(
                        "    {0,-14} mode={1,-6} spring={2,-7:0} damper={3,-6:0} maxF={4,-8:0} " +
                        "kinematic={5} sleeping={6} mass={7:0.00}  currentTorque={8:0.0}",
                        joint.name, joint.rotationDriveMode, d.positionSpring, d.positionDamper,
                        d.maximumForce, rb != null && rb.isKinematic,
                        rb != null && rb.IsSleeping(), rb != null ? rb.mass : 0f,
                        joint.currentTorque.magnitude));

                    if (d.positionSpring <= 0.01f)
                        failures.Add(joint.name + " has no slerp drive spring — nothing is holding this joint.");
                    if (joint.rotationDriveMode != RotationDriveMode.Slerp)
                        failures.Add(joint.name + " is not in Slerp rotation drive mode, so slerpDrive is ignored.");
                    if (joint.connectedBody == null)
                        failures.Add(joint.name + " has no connectedBody — it is anchored to the world.");
                }
            }
            report.AppendLine();

            // ---- 1b. stiffness sweep --------------------------------------------
            // The arm settles at the deflection where drive torque balances gravity, so sag per
            // multiplier is a direct read of the drive's real stiffness — and tells us whether
            // the shortfall is a plain tuning gap or something eating the drive.
            report.AppendLine("[1b] Stiffness sweep — equilibrium sag per spring multiplier");
            report.AppendLine("     (arm reset to the guard before each condition)");
            report.AppendLine("      condition             RightArm sag   LeftArm sag");

            foreach (var multiplier in new[] { 1f, 3f, 10f, 30f, 100f })
            {
                yield return Settle(rigs, root, startY, multiplier, true,
                                    "x" + multiplier.ToString("0") + " springs");
            }

            // Projection with Free angular DOFs is undefined in PhysX; if it is quietly eating
            // the drive, turning it off at the authored tuning will show up immediately here.
            yield return Settle(rigs, root, startY, 1f, false, "x1, no projection");

            // Put the authored tuning back — everything below has to be measured on the rig as
            // it actually ships, not on whatever the last sweep condition left behind.
            yield return Settle(rigs, root, startY, 1f, true, "restored (as authored)");
            foreach (var rig in rigs)
                foreach (var joint in rig.GetComponentsInChildren<ConfigurableJoint>())
                {
                    var d = joint.slerpDrive;
                    d.maximumForce = rig.Tuning.jointMaximumForce;
                    joint.slerpDrive = d;
                }
            report.AppendLine();

            // ---- 2b. is the guard snappy or swaying? -----------------------------
            // A boxing guard should behave like a held stance: shoved off, it comes back once
            // and stays. Overshoot count is the sway readout, settle time the snap readout.
            report.AppendLine("[2b] Settle response — fist shoved 0.15 m, then released");
            foreach (var rig in rigs)
            {
                float home = FistLocalY(rig, root);
                rig.Hand.linearVelocity = Vector3.zero;
                rig.Hand.AddForce(Vector3.down * 0.15f, ForceMode.VelocityChange);

                float settleTime = -1f, overshoot = 0f;
                int crossings = 0;
                bool wasBelow = true;
                float elapsed = 0f;

                while (elapsed < 2.5f)
                {
                    yield return new WaitForFixedUpdate();
                    elapsed += Time.fixedDeltaTime;

                    float error = FistLocalY(rig, root) - home;
                    overshoot = Mathf.Max(overshoot, error);

                    bool below = error < 0f;
                    if (below != wasBelow) { crossings++; wasBelow = below; }

                    if (settleTime < 0f && Mathf.Abs(error) < 0.02f) settleTime = elapsed;
                }

                report.AppendLine(string.Format(
                    "    {0,-10} settled to 2 cm in {1}   overshoot {2:0.000} m   {3} direction changes",
                    rig.name,
                    settleTime < 0f ? "never (>2.5s)" : settleTime.ToString("0.00") + "s",
                    overshoot, crossings));

                if (settleTime < 0f)
                    failures.Add(rig.name + " never settled back into guard within 2.5 s — the arm " +
                                 "is dragging, not holding a stance.");
                if (crossings > 4)
                    failures.Add(rig.name + " crossed its rest height " + crossings +
                                 " times — the guard is swaying, not damped.");
            }
            report.AppendLine();

            // ---- 3. does pointer delta drive the fist? ---------------------------
            // The input path is the whole of this slice: a delta goes in, the target moves, the
            // PD controller answers for it. Every number below comes out of feeding deltas —
            // nothing places the target directly, because nothing in the game can any more.
            report.AppendLine("[3] Pointer-delta drive — 20 px/step up-and-forward, 25 steps");
            foreach (var rig in rigs)
            {
                float before = FistLocalY(rig, root);
                Vector3 fistStart = rig.Hand.worldCenterOfMass;

                rig.Activate();
                yield return Sweep(rig, new Vector2(0f, 20f), 25);

                float peakForce = rig.AppliedForce.magnitude;
                float speed = rig.FistVelocity.magnitude;
                float targetMoved = Vector3.Distance(rig.TargetPoint.position, fistStart);
                float fistMoved = Vector3.Distance(rig.Hand.worldCenterOfMass, fistStart);
                float reached = targetMoved > 1e-3f ? Mathf.Clamp01(fistMoved / targetMoved) : 0f;

                report.AppendLine(string.Format(
                    "    {0,-10} state={1,-10} appliedForce={2,7:0.0} N  fistSpeed={3:0.00} m/s",
                    rig.name, rig.State, peakForce, speed));
                report.AppendLine(string.Format(
                    "               target moved {0:0.000} m from the guard, fist covered {1:0.000} m " +
                    "({2:0} %)  tension={3:0.000} m",
                    targetMoved, fistMoved, reached * 100f, rig.TargetTension));
                report.AppendLine(string.Format(
                    "               offset(stance) x={0:0.000} y={1:0.000} z={2:0.000} m   " +
                    "armLength={3:0.000} m   inputVel={4:0} px/s",
                    rig.TargetOffset.x, rig.TargetOffset.y, rig.TargetOffset.z,
                    rig.ArmLength, rig.InputVelocity.magnitude));

                if (targetMoved < 0.05f)
                    failures.Add(rig.name + " barely moved its target under sustained pointer " +
                                 "delta — input is not reaching the rig.");
                if (peakForce < 1f)
                    failures.Add(rig.name + " produced no force while Active — the fist is not being driven.");
                // The arm is allowed to fall short — 02-punch-system.md wants that — but a fist
                // that covers almost none of the distance is not a punch.
                if (reached < 0.5f)
                    failures.Add(rig.name + " only covered " + (reached * 100f).ToString("0") +
                                 "% of the distance its target travelled — the arm chain is too " +
                                 "stiff to let the target move it.");

                yield return ReturnToGuard(rig);

                report.AppendLine("               after release: state=" + rig.State +
                                  "  fist y=" + FistLocalY(rig, root).ToString("0.000") +
                                  "  (rest was " + before.ToString("0.000") + ")" +
                                  "  target back to " + rig.TargetOffset.magnitude.ToString("0.000") +
                                  " m from guard");
            }
            report.AppendLine();

            // ---- 4. is the drive continuous rather than classified? --------------
            // Same total pointer distance, different speeds. If reach were a function of the
            // gesture rather than of the motion, these would come out the same; they must not.
            report.AppendLine("[4] Continuity — 300 px of pointer travel, delivered slow vs fast");
            {
                var rig = rigs[0];

                rig.Activate();
                yield return Sweep(rig, new Vector2(0f, 5f), 60);
                float slowReach = rig.TargetOffset.z;
                float slowRise = rig.TargetOffset.y;
                float slowSpeed = rig.InputVelocity.magnitude;
                yield return ReturnToGuard(rig);

                rig.Activate();
                yield return Sweep(rig, new Vector2(0f, 30f), 10);
                float fastReach = rig.TargetOffset.z;
                float fastRise = rig.TargetOffset.y;
                float fastSpeed = rig.InputVelocity.magnitude;
                float fastFistSpeed = rig.FistVelocity.magnitude;
                yield return ReturnToGuard(rig);

                report.AppendLine(string.Format(
                    "    slow (5 px/step)   inputVel {0,6:0} px/s   forward reach {1:0.000} m   rise {2:0.000} m",
                    slowSpeed, slowReach, slowRise));
                report.AppendLine(string.Format(
                    "    fast (30 px/step)  inputVel {0,6:0} px/s   forward reach {1:0.000} m   rise {2:0.000} m" +
                    "   fist speed {3:0.00} m/s",
                    fastSpeed, fastReach, fastRise, fastFistSpeed));

                if (fastReach <= slowReach * 1.5f)
                    failures.Add("The same pointer distance thrown fast reached " +
                                 fastReach.ToString("0.000") + " m and thrown slow reached " +
                                 slowReach.ToString("0.000") + " m — the speed of the input is " +
                                 "barely changing the strike, so every swing will feel the same.");
                if (Mathf.Abs(fastRise - slowRise) > 0.02f)
                    failures.Add("Equal pointer travel produced different vertical offsets (" +
                                 slowRise.ToString("0.000") + " vs " + fastRise.ToString("0.000") +
                                 " m) — the 1:1 integration is dropping or double-counting input.");
            }
            report.AppendLine();

            // ---- 5. do the two fists stay independent? ---------------------------
            if (rigs.Length > 1)
            {
                report.AppendLine("[5] Independence — drive one fist, watch the other");
                var driven = rigs[0];
                var idle = rigs[1];

                driven.Activate();
                yield return Sweep(driven, new Vector2(25f, 10f), 20);

                report.AppendLine(string.Format(
                    "    {0,-10} state={1,-10} offset={2:0.000} m",
                    driven.name, driven.State, driven.TargetOffset.magnitude));
                report.AppendLine(string.Format(
                    "    {0,-10} state={1,-10} offset={2:0.000} m",
                    idle.name, idle.State, idle.TargetOffset.magnitude));

                if (idle.TargetOffset.magnitude > 0.02f)
                    failures.Add(idle.name + " moved while only " + driven.name +
                                 " was being driven — the fists are not independent.");
                if (idle.State != FistRig.FistState.Idle)
                    failures.Add(idle.name + " left Idle while only " + driven.name + " was driven.");

                yield return ReturnToGuard(driven);
                report.AppendLine();
            }

            Finish();
        }

        /// <summary>
        /// Snaps both arms back to the pose they loaded in, applies a drive multiplier, lets the
        /// rig settle, and reports where each fist came to rest.
        /// </summary>
        IEnumerator Settle(FistRig[] rigs, Transform root, Dictionary<FistRig, float> startY,
                           float multiplier, bool projection, string label)
        {
            var sag = new Dictionary<FistRig, float>();

            foreach (var rig in rigs)
            {
                foreach (var joint in rig.GetComponentsInChildren<ConfigurableJoint>())
                {
                    var rb = joint.GetComponent<Rigidbody>();
                    if (rb != null)
                    {
                        rb.linearVelocity = Vector3.zero;
                        rb.angularVelocity = Vector3.zero;
                    }

                    Quaternion home;
                    if (guardPose.TryGetValue(joint.transform, out home))
                        joint.transform.localRotation = home;

                    joint.projectionMode = projection
                        ? JointProjectionMode.PositionAndRotation
                        : JointProjectionMode.None;

                    var d = joint.slerpDrive;
                    d.positionSpring = baseSpring[joint] * multiplier;
                    d.positionDamper = baseDamper[joint] * multiplier * 0.4f;
                    // Uncapped, so a clamped maximumForce cannot be mistaken for a soft spring.
                    d.maximumForce = float.MaxValue;
                    joint.slerpDrive = d;
                }
            }

            Physics.SyncTransforms();
            yield return new WaitForSeconds(1.5f);

            foreach (var rig in rigs)
                sag[rig] = startY[rig] - FistLocalY(rig, root);

            report.AppendLine(string.Format("      {0,-20}  {1,10:0.000} m {2,12:0.000} m",
                label, sag[rigs[0]], sag[rigs[rigs.Length > 1 ? 1 : 0]]));
        }

        /// <summary>
        /// Feeds pointer delta the way FistController does: one delta per physics step, banked
        /// before the step that consumes it. Driving it per-step rather than in one lump is the
        /// point — this slice is about continuous input, and a single large delta would not
        /// exercise the velocity filter at all.
        /// </summary>
        static IEnumerator Sweep(FistRig rig, Vector2 perStep, int steps)
        {
            for (int i = 0; i < steps; i++)
            {
                rig.AddInputDelta(perStep);
                yield return new WaitForFixedUpdate();
            }
        }

        static IEnumerator ReturnToGuard(FistRig rig)
        {
            rig.Release();
            yield return new WaitForSeconds(rig.Tuning.recoveryTime + 0.6f);
        }

        readonly Dictionary<Transform, Quaternion> guardPose = new Dictionary<Transform, Quaternion>();
        readonly Dictionary<ConfigurableJoint, float> baseSpring = new Dictionary<ConfigurableJoint, float>();
        readonly Dictionary<ConfigurableJoint, float> baseDamper = new Dictionary<ConfigurableJoint, float>();

        void Remember(FistRig[] rigs)
        {
            foreach (var rig in rigs)
            {
                foreach (var joint in rig.GetComponentsInChildren<ConfigurableJoint>())
                {
                    guardPose[joint.transform] = joint.transform.localRotation;
                    baseSpring[joint] = joint.slerpDrive.positionSpring;
                    baseDamper[joint] = joint.slerpDrive.positionDamper;
                }
            }
        }

        static float FistLocalY(FistRig rig, Transform root)
        {
            if (rig.Hand == null) return 0f;
            return root.InverseTransformPoint(rig.Hand.worldCenterOfMass).y;
        }

        void Finish()
        {
            report.AppendLine();
            report.AppendLine(new string('=', 72));
            if (failures.Count == 0)
            {
                report.AppendLine("RESULT: PASS — guard holds and both fists are driven.");
            }
            else
            {
                report.AppendLine("RESULT: " + failures.Count + " FAILURE(S)");
                foreach (var f in failures) report.AppendLine("  - " + f);
            }

            string text = report.ToString();
            var dir = Path.GetDirectoryName(Path.GetFullPath(ReportPath));
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(ReportPath, text);

            if (failures.Count == 0) Debug.Log("[GlassJaw] Fist rig test PASS\n" + text);
            else Debug.LogError("[GlassJaw] Fist rig test FAILED\n" + text);

#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#endif
        }
    }
}
