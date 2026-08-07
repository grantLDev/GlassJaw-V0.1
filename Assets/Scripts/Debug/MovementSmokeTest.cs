using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace GlassJaw.DebugTools
{
    /// <summary>
    /// Automated functional check for the V0.1 footwork slice.
    ///
    /// Drives the real input path — synthetic keyboard events are queued into the Input System,
    /// so the Player/Move action, FighterMovement and the CharacterController are all exercised
    /// exactly as they are when a human plays. Measures what actually happened to the fighter's
    /// transform and writes a pass/fail report.
    ///
    /// This never ships in a scene. It spawns itself only when the editor sets the session flag
    /// below, immediately clears the flag, and stops play mode when finished.
    /// </summary>
    public class MovementSmokeTest : MonoBehaviour
    {
        public const string SessionFlag = "GlassJaw.RunMovementSmokeTest";
        const string ReportPath = "Logs/GlassJaw_MovementTest.txt";

#if UNITY_EDITOR
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AutoStart()
        {
            if (!UnityEditor.SessionState.GetBool(SessionFlag, false)) return;
            UnityEditor.SessionState.SetBool(SessionFlag, false);

            var go = new GameObject("__GlassJawMovementSmokeTest");
            go.AddComponent<MovementSmokeTest>();
            DontDestroyOnLoad(go);
        }
#endif

        readonly StringBuilder report = new StringBuilder();
        readonly List<string> failures = new List<string>();
        readonly List<string> errorLogs = new List<string>();

        FighterMovement fighter;
        Animator animator;
        Keyboard keyboard;
        Key[] heldKeys = new Key[0];

        float peakSpeed, peakInputMagnitude, maxVerticalDrift;
        bool sawUngrounded;
        float baseY;

        float peakAnimatorSpeed, animatorCycles, lastNormalizedTime;

        float lastPeakSpeed;
        float maxVerticalDriftTotal;
        bool sawUngroundedTotal;

        void Start()
        {
            Application.logMessageReceived += OnLog;
            StartCoroutine(RunTest());
        }

        void OnDestroy() { Application.logMessageReceived -= OnLog; }

        void OnLog(string condition, string stackTrace, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
                errorLogs.Add(type + ": " + condition);
        }

        void Update()
        {
            // Re-queue every frame so the "held" state persists for the whole phase.
            if (keyboard != null)
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(heldKeys));

            if (fighter == null) return;

            peakSpeed = Mathf.Max(peakSpeed, fighter.Speed);
            peakInputMagnitude = Mathf.Max(peakInputMagnitude, fighter.MoveInput.magnitude);
            maxVerticalDrift = Mathf.Max(maxVerticalDrift, Mathf.Abs(fighter.transform.position.y - baseY));
            if (!fighter.IsGrounded) sawUngrounded = true;

            if (animator != null && animator.runtimeAnimatorController != null)
            {
                peakAnimatorSpeed = Mathf.Max(peakAnimatorSpeed, animator.GetFloat("Speed"));
                var info = animator.GetCurrentAnimatorStateInfo(0);
                if (info.normalizedTime > lastNormalizedTime)
                    animatorCycles += info.normalizedTime - lastNormalizedTime;
                lastNormalizedTime = info.normalizedTime;
            }
        }

        IEnumerator RunTest()
        {
            report.AppendLine("GlassJaw — V0.1 slice 2: WASD ring footwork — automated functional check");
            report.AppendLine("Unity " + Application.unityVersion);
            report.AppendLine(new string('=', 72));
            report.AppendLine();

            yield return null;

            fighter = FindFirstObjectByType<FighterMovement>();
            if (fighter == null) { failures.Add("No FighterMovement found in the loaded scene(s)."); Finish(); yield break; }
            if (fighter.Tuning == null) { failures.Add("FighterMovement has no BodyTuning assigned."); Finish(); yield break; }

            animator = fighter.GetComponentInChildren<Animator>();

            keyboard = InputSystem.GetDevice<Keyboard>();
            if (keyboard == null) keyboard = InputSystem.AddDevice<Keyboard>();

            var t = fighter.Tuning;
            baseY = fighter.transform.position.y;

            report.AppendLine("Fighter:     " + fighter.name);
            report.AppendLine("Tuning:      advance " + F(t.advanceSpeed) + "  retreat " + F(t.retreatSpeed) +
                              "  lateral " + F(t.lateralSpeed) + " m/s");
            report.AppendLine("Response:    accel " + F(t.accelerationTime) + "s  decel " + F(t.decelerationTime) + "s");
            report.AppendLine("Start pos:   " + V(fighter.transform.position));
            report.AppendLine();

            // Let gravity seat the controller on the floor before measuring anything.
            yield return Hold(new Key[0], 0.6f);

            report.AppendLine("Phase                      peak m/s   expected   local displacement (x,y,z)");
            report.AppendLine(new string('-', 72));

            yield return Phase("idle (no input)", new Key[0], 0.4f, 0f, Vector3.zero, false);
            yield return Phase("W — advance", new[] { Key.W }, 1.2f, t.advanceSpeed, new Vector3(0, 0, 1), true);
            yield return Phase("release", new Key[0], 0.5f, 0f, Vector3.zero, false);
            yield return Phase("S — retreat", new[] { Key.S }, 1.2f, t.retreatSpeed, new Vector3(0, 0, -1), true);
            yield return Phase("release", new Key[0], 0.5f, 0f, Vector3.zero, false);
            yield return Phase("D — circle right", new[] { Key.D }, 1.2f, t.lateralSpeed, new Vector3(1, 0, 0), true);
            yield return Phase("release", new Key[0], 0.5f, 0f, Vector3.zero, false);
            yield return Phase("A — circle left", new[] { Key.A }, 1.2f, t.lateralSpeed, new Vector3(-1, 0, 0), true);
            yield return Phase("release", new Key[0], 0.5f, 0f, Vector3.zero, false);

            // Diagonal must not outrun a straight step — the classic twin-stick bug.
            float diagonalCeiling = Mathf.Max(t.advanceSpeed, t.lateralSpeed);
            yield return Phase("W+D — diagonal", new[] { Key.W, Key.D }, 1.2f, -1f, new Vector3(1, 0, 1), true);
            if (lastPeakSpeed > diagonalCeiling * 1.02f)
                failures.Add(string.Format(CultureInfo.InvariantCulture,
                    "Diagonal input outruns a straight step: peak {0:0.000} m/s > ceiling {1:0.000} m/s",
                    lastPeakSpeed, diagonalCeiling));

            yield return Phase("release", new Key[0], 0.5f, 0f, Vector3.zero, false);

            report.AppendLine();
            report.AppendLine("Locomotion animator (placeholder layer, replaced in V0.2c):");
            if (animator == null || animator.runtimeAnimatorController == null)
            {
                report.AppendLine("  no Animator Controller on the fighter");
                failures.Add("Fighter has no Animator Controller — the idle/walk blend will not play.");
            }
            else
            {
                report.AppendLine("  controller:            " + animator.runtimeAnimatorController.name);
                report.AppendLine("  avatar:                " + (animator.avatar != null ? animator.avatar.name : "NONE") +
                                  " (human=" + (animator.avatar != null && animator.avatar.isHuman) + ")");
                report.AppendLine("  peak 'Speed' param:    " + F(peakAnimatorSpeed) + "  (1.0 = full walk blend)");
                report.AppendLine("  clip cycles played:    " + F(animatorCycles));
                report.AppendLine("  root motion applied:   " + animator.applyRootMotion);

                if (peakAnimatorSpeed < 0.8f)
                    failures.Add("Animator 'Speed' only reached " + F(peakAnimatorSpeed) + " — the walk blend never engaged.");
                if (animatorCycles < 0.5f)
                    failures.Add("Animator clip time barely advanced (" + F(animatorCycles) + " cycles) — animation is not playing.");
                if (animator.applyRootMotion)
                    failures.Add("Root motion is enabled — it will fight the code-driven movement.");
            }

            report.AppendLine();
            report.AppendLine("Grounding:   max vertical drift " + F(maxVerticalDriftTotal) +
                              " m, left ground: " + (sawUngroundedTotal ? "YES" : "no"));
            if (maxVerticalDriftTotal > 0.08f)
                failures.Add("Fighter drifted vertically by " + F(maxVerticalDriftTotal) + " m.");
            if (sawUngroundedTotal)
                failures.Add("CharacterController reported not-grounded during flat-floor movement.");

            report.AppendLine("End pos:     " + V(fighter.transform.position));
            Finish();
        }

        IEnumerator Phase(string label, Key[] keys, float duration, float expectedSpeed,
                          Vector3 expectedLocalDirection, bool expectMotion)
        {
            Vector3 startPos = fighter.transform.position;

            yield return Hold(keys, duration);

            Vector3 localDelta = fighter.transform.InverseTransformDirection(fighter.transform.position - startPos);
            lastPeakSpeed = peakSpeed;

            maxVerticalDriftTotal = Mathf.Max(maxVerticalDriftTotal, maxVerticalDrift);
            sawUngroundedTotal |= sawUngrounded;

            report.AppendLine(string.Format(CultureInfo.InvariantCulture,
                "  {0,-24} {1,8}   {2,8}   ({3:0.000}, {4:0.000}, {5:0.000})",
                label, F(peakSpeed), expectedSpeed < 0f ? "   (n/a)" : F(expectedSpeed),
                localDelta.x, localDelta.y, localDelta.z));

            if (expectMotion)
            {
                if (peakInputMagnitude < 0.5f)
                    failures.Add(label + ": synthetic input never reached the Move action — the input path is broken.");

                if (expectedSpeed > 0f)
                {
                    float low = expectedSpeed * 0.92f, high = expectedSpeed * 1.05f;
                    if (peakSpeed < low || peakSpeed > high)
                        failures.Add(string.Format(CultureInfo.InvariantCulture,
                            "{0}: peak speed {1:0.000} m/s outside expected {2:0.000}–{3:0.000} m/s",
                            label, peakSpeed, low, high));
                }

                Vector3 flat = new Vector3(localDelta.x, 0f, localDelta.z);
                if (flat.magnitude < 0.15f)
                    failures.Add(label + ": fighter barely moved (" + F(flat.magnitude) + " m).");
                else if (Vector3.Dot(flat.normalized, expectedLocalDirection.normalized) < 0.95f)
                    failures.Add(label + ": moved the wrong way relative to " + expectedLocalDirection);
            }
            else
            {
                // Coming to rest is not instant on purpose — decelerationTime gives the step a
                // little weight. What matters is that the glide is bounded by that tuning value and
                // that the fighter genuinely stops. A critically damped settle covers about v*T.
                Vector3 flat = new Vector3(localDelta.x, 0f, localDelta.z);
                float settleBudget = Mathf.Max(0.03f, peakSpeed * fighter.Tuning.decelerationTime * 2f);

                report.AppendLine(string.Format(CultureInfo.InvariantCulture,
                    "  {0,-24} settled in {1:0.000} m (budget {2:0.000} m), residual {3:0.000} m/s",
                    "", flat.magnitude, settleBudget, fighter.Speed));

                if (flat.magnitude > settleBudget)
                    failures.Add(string.Format(CultureInfo.InvariantCulture,
                        "{0}: glide of {1:0.000} m exceeds the {2:0.000} m implied by decelerationTime.",
                        label, flat.magnitude, settleBudget));
                if (fighter.Speed > 0.05f)
                    failures.Add(label + ": residual speed " + F(fighter.Speed) + " m/s after input released.");
            }
        }

        IEnumerator Hold(Key[] keys, float duration)
        {
            heldKeys = keys;
            peakSpeed = 0f; peakInputMagnitude = 0f; maxVerticalDrift = 0f; sawUngrounded = false;

            float end = Time.unscaledTime + duration;
            while (Time.unscaledTime < end) yield return null;
        }

        void Finish()
        {
            heldKeys = new Key[0];

            report.AppendLine();
            if (errorLogs.Count > 0)
            {
                report.AppendLine("Errors logged during the run:");
                foreach (var e in errorLogs) report.AppendLine("  " + e);
                failures.Add(errorLogs.Count + " error(s) were logged during play mode.");
                report.AppendLine();
            }

            report.AppendLine(new string('=', 72));
            if (failures.Count == 0)
                report.AppendLine("RESULT: PASS — WASD drives the fighter at the tuned target velocities.");
            else
            {
                report.AppendLine("RESULT: " + failures.Count + " FAILURE(S)");
                foreach (var f in failures) report.AppendLine("  - " + f);
            }

            string text = report.ToString();
            try
            {
                var dir = Path.GetDirectoryName(Path.GetFullPath(ReportPath));
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(ReportPath, text);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[GlassJaw] Could not write movement report: " + e.Message);
            }

            if (failures.Count == 0) Debug.Log("[GlassJaw] Movement smoke test PASS\n" + text);
            else Debug.LogWarning("[GlassJaw] Movement smoke test FAILED\n" + text);

#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#endif
        }

        static string F(float v) { return v.ToString("0.000", CultureInfo.InvariantCulture); }
        static string V(Vector3 v)
        {
            return string.Format(CultureInfo.InvariantCulture, "({0:0.000}, {1:0.000}, {2:0.000})", v.x, v.y, v.z);
        }
    }
}
