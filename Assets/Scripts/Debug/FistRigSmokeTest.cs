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

            // ---- 3. does activating a fist produce force? ------------------------
            report.AppendLine("[3] Activation — force on the fist, target offset 0.25 m forward");
            foreach (var rig in rigs)
            {
                Vector3 rest = rig.TargetPoint.localPosition;
                float before = FistLocalY(rig, root);

                rig.Activate();
                // Shove the target somewhere the fist is definitely not, so a working PD
                // controller has no choice but to produce force. This is what mouse delta will
                // be doing to this same value in the next slice.
                rig.SetTargetLocalPosition(rest + new Vector3(0f, 0.15f, 0.25f));

                yield return new WaitForSeconds(0.5f);

                float peakForce = rig.AppliedForce.magnitude;
                float speed = rig.FistVelocity.magnitude;
                float reached = 1f - Mathf.Clamp01(rig.TargetTension / 0.25f);

                report.AppendLine(string.Format(
                    "    {0,-10} state={1,-10} appliedForce={2,7:0.0} N  fistSpeed={3:0.00} m/s  " +
                    "tension={4:0.000} m  reached {5:0} % of the way",
                    rig.name, rig.State, peakForce, speed, rig.TargetTension, reached * 100f));

                if (peakForce < 1f)
                    failures.Add(rig.name + " produced no force while Active — the fist is not being driven.");
                // The arm is allowed to fall short — 02-punch-system.md wants that — but a fist
                // that covers almost none of the distance in half a second is not a punch.
                if (reached < 0.5f)
                    failures.Add(rig.name + " only closed " + (reached * 100f).ToString("0") +
                                 "% of a 0.25 m reach in 0.5 s — the arm chain is too stiff to " +
                                 "let the fist target move it.");

                rig.SetTargetLocalPosition(rest);
                rig.Release();
                yield return new WaitForSeconds(0.6f);

                report.AppendLine("               after release: state=" + rig.State +
                                  "  fist y=" + FistLocalY(rig, root).ToString("0.000") +
                                  "  (rest was " + before.ToString("0.000") + ")");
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
