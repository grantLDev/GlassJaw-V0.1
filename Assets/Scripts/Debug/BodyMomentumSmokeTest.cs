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
    /// Automated functional check for the V0.1 slice "body-momentum contribution to strike force
    /// from WASD velocity".
    ///
    /// The thing a human genuinely cannot eyeball: whether the fist is actually *travelling* at
    /// the body's speed, or merely being positioned as if it were. Those look identical on
    /// screen and are completely different numbers at the moment of contact, which is what V0.3
    /// resolves damage from. So everything here is measured off rigidbody velocity.
    ///
    /// Drives the real paths — synthetic keyboard events through Player/Move for the footwork,
    /// pointer deltas through FistRig.AddInputDelta for the strike — so nothing is measured on a
    /// shortcut the game does not have.
    ///
    /// Never ships in a scene; spawns itself only when the editor sets the session flag.
    /// </summary>
    public class BodyMomentumSmokeTest : MonoBehaviour
    {
        public const string SessionFlag = "GlassJaw.RunBodyMomentumSmokeTest";
        const string ReportPath = "Logs/GlassJaw_BodyMomentumTest.txt";

        // The fist should cover the same ground the body covers — no more, no less. Under the
        // floor the arm is being left behind by its own fighter; over the ceiling it is gaining
        // speed the body never had, which an attached arm cannot do without the solver inventing
        // energy. This is the one number in the run with an unambiguous correct answer.
        const float MinCarryEfficiency = 0.8f;
        const float MaxCarryEfficiency = 1.25f;

        // A step has to be worth throwing. Advance speed is 1.6 m/s, so anything under a third of
        // that reaching the fist means footwork is decorative.
        const float MinStepContribution = 0.5f;

#if UNITY_EDITOR
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AutoStart()
        {
            if (!UnityEditor.SessionState.GetBool(SessionFlag, false)) return;
            UnityEditor.SessionState.SetBool(SessionFlag, false);

            Debug.Log("[GlassJaw] Body momentum test spawning.");
            var go = new GameObject("__GlassJawBodyMomentumSmokeTest");
            go.AddComponent<BodyMomentumSmokeTest>();
            DontDestroyOnLoad(go);
        }
#endif

        readonly StringBuilder report = new StringBuilder();
        readonly List<string> failures = new List<string>();
        readonly List<string> errorLogs = new List<string>();

        FighterMovement fighter;
        BodyMomentum momentum;
        FistRig[] rigs;
        FistRig rig;
        PunchTuning tuning;
        Keyboard keyboard;
        Key[] heldKeys = new Key[0];

        // The configuration the project ships with, stated here rather than read off the asset:
        // this run sweeps both values, and a previous run that died mid-sweep can leave the
        // ScriptableObject dirty in the editor's memory. Sections 2 and 3 must measure the game
        // as it will actually be played, not as the last aborted test left it.
        const bool ShippingProjection = true;
        const float ShippingBodyCarry = 0f;

        float authoredBodyCarry;
        bool authoredProjection;
        bool tuningStashed;

        Vector3 homePosition;
        int recentres;
        bool leftTheFloor;

        void Start()
        {
            Application.logMessageReceived += OnLog;

            // Written before anything else runs, and re-written after every section. A coroutine
            // that dies mid-yield takes its stack with it and stops play mode without ever
            // reaching Finish(); the file on disk is then the only record of how far it got.
            report.AppendLine("GlassJaw — V0.1 slice 5: body momentum into the fist");
            report.AppendLine("Unity " + Application.unityVersion);
            report.AppendLine(new string('=', 78));
            report.AppendLine();
            report.AppendLine("(run started — if this is all there is, the test died before section 1)");
            Flush();

            StartCoroutine(RunTest());
        }

        void OnDestroy()
        {
            Application.logMessageReceived -= OnLog;
            RestoreTuning();
        }

        void OnLog(string condition, string stackTrace, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
                errorLogs.Add(type + ": " + condition);
        }

        void Update()
        {
            // Re-queued every frame so a "held" key stays held for the whole phase.
            if (keyboard != null)
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(heldKeys));
        }

        IEnumerator RunTest()
        {
            report.Length = 0;
            report.AppendLine("GlassJaw — V0.1 slice 5: body momentum into the fist");
            report.AppendLine("Unity " + Application.unityVersion);
            report.AppendLine(new string('=', 78));
            report.AppendLine();

            yield return null;

            fighter = FindFirstObjectByType<FighterMovement>();
            if (fighter == null || fighter.Tuning == null)
            {
                failures.Add("No FighterMovement (with BodyTuning) in the loaded scene(s).");
                Finish();
                yield break;
            }

            rigs = FindObjectsByType<FistRig>(FindObjectsSortMode.None);
            if (rigs.Length == 0)
            {
                failures.Add("No FistRig in the scene — run GlassJaw/V0.1/Build Fist Rig.");
                Finish();
                yield break;
            }
            rig = rigs[0];
            tuning = rig.Tuning;

            momentum = fighter.GetComponent<BodyMomentum>();
            if (momentum == null)
            {
                failures.Add("Fighter has no BodyMomentum component — run " +
                             "GlassJaw/V0.1/Build Body Momentum.");
                Finish();
                yield break;
            }

            // The mouse releases any fist it is not holding, one frame after this test activates
            // one. Take the input layer out of the loop rather than synthesising mouse buttons.
            foreach (var input in FindObjectsByType<FistController>(FindObjectsSortMode.None))
                input.enabled = false;

            keyboard = InputSystem.GetDevice<Keyboard>();
            if (keyboard == null) keyboard = InputSystem.AddDevice<Keyboard>();

            authoredBodyCarry = tuning.bodyCarry;
            authoredProjection = tuning.jointProjection;
            tuningStashed = true;

            report.AppendLine("Fighter:      " + fighter.name + "   measuring on: " + rig.name);
            report.AppendLine("Footwork:     advance " + F(fighter.Tuning.advanceSpeed) +
                              "  retreat " + F(fighter.Tuning.retreatSpeed) +
                              "  lateral " + F(fighter.Tuning.lateralSpeed) + " m/s" +
                              "   accel " + F(fighter.Tuning.accelerationTime) + "s");
            report.AppendLine("Authored:     bodyCarry " + F(authoredBodyCarry) +
                              "   jointProjection " + authoredProjection);
            report.AppendLine("Shipping:     bodyCarry " + F(ShippingBodyCarry) +
                              "   jointProjection " + ShippingProjection +
                              "   (sections 2 and 3 are measured here)");
            report.AppendLine();

            Flush();
            yield return Hold(new Key[0], 0.8f);
            homePosition = fighter.transform.position;

            yield return SectionCarry();
            Flush();
            yield return SectionStepIntoStrike();
            Flush();
            yield return SectionAlignment();
            Flush();

            RestoreTuning();
            Finish();
        }

        // ------------------------------------------------------------------ [1] carry

        /// <summary>
        /// Walk at a steady speed with the fists in guard and ask the only question that matters:
        /// is the fist rigidbody moving, or is it merely being placed?
        /// </summary>
        IEnumerator SectionCarry()
        {
            report.AppendLine("[1] Carry — fist rigidbody velocity while walking, fists in guard");
            report.AppendLine("    (efficiency 1.0 = the fist is travelling at exactly the body's speed)");
            report.AppendLine();
            report.AppendLine("      projection   bodyCarry   body m/s   fist travel m/s   efficiency   peak inst. m/s");
            report.AppendLine("      " + new string('-', 88));

            float shipping = 0f;

            // projection on/carry 0 = what the rig did before this slice; on/carry 1 = why more
            // impulse was never going to fix it; off/carry 0 = as shipped; off/carry 1 = the trim
            // dial, for reference.
            bool[] projection = { true, true, false, false };
            float[] carries = { 0f, 1f, 0f, 1f };

            for (int c = 0; c < projection.Length; c++)
            {
                Configure(projection[c], carries[c]);
                float carry = carries[c];

                // Fresh start each condition so a leftover velocity from the previous one cannot
                // be read as this one's carry.
                yield return Hold(new Key[0], 0.6f);
                yield return Hold(new[] { Key.W }, 1.0f);

                // Measured once the footwork is at its top speed, and measured as *displacement*
                // over the window rather than as an average of instantaneous velocity. An arm
                // hanging off a walking body swings; its velocity readout swings with it, and
                // averaging that is dominated by the swing rather than by the travel. How far the
                // fist actually got in half a second is the question — a carried fist covers
                // exactly the ground the body covered, whatever it did on the way.
                Vector3 axis = momentum.Velocity.sqrMagnitude > 1e-6f
                    ? momentum.Velocity.normalized
                    : fighter.transform.forward;
                Vector3 fistStart = rig.Hand.worldCenterOfMass;

                float bodySum = 0f, peakInstant = 0f;
                int samples = 0;
                float elapsed = 0f;
                while (elapsed < 0.5f)
                {
                    yield return new WaitForFixedUpdate();
                    elapsed += Time.fixedDeltaTime;

                    bodySum += momentum.Velocity.magnitude;
                    peakInstant = Mathf.Max(peakInstant, Vector3.Dot(rig.FistVelocity, axis));
                    samples++;
                }

                float fistTravel = Vector3.Dot(rig.Hand.worldCenterOfMass - fistStart, axis) /
                                   Mathf.Max(elapsed, 1e-5f);

                yield return Hold(new Key[0], 0.5f);
                Recenter();
                yield return Hold(new Key[0], 0.3f);

                float body = samples > 0 ? bodySum / samples : 0f;
                float efficiency = body > 1e-3f ? fistTravel / body : 0f;
                if (projection[c] == ShippingProjection && carry == ShippingBodyCarry)
                    shipping = efficiency;

                report.AppendLine(string.Format(CultureInfo.InvariantCulture,
                    "      {0,10}   {1,9}   {2,8}   {3,15}   {4,10}   {5,14}",
                    projection[c] ? "on" : "off", F(carry), F(body), F(fistTravel),
                    F(efficiency), F(peakInstant)));
            }

            report.AppendLine();
            if (shipping < MinCarryEfficiency)
                failures.Add(string.Format(CultureInfo.InvariantCulture,
                    "As shipped the fist only travels at {0:0.00} of the body's speed — footwork is " +
                    "positioning the arm without giving it momentum, so a step will not land harder.",
                    shipping));
            if (shipping > MaxCarryEfficiency)
                failures.Add(string.Format(CultureInfo.InvariantCulture,
                    "As shipped the fist travels at {0:0.00} of the body's speed while merely walking " +
                    "in guard — the arm is being credited with the step more than once, so strikes " +
                    "will land harder than the fighter is actually moving.",
                    shipping));

            Configure(ShippingProjection, ShippingBodyCarry);
        }

        /// <summary>Puts the rig into a given tuning configuration, on every fist.</summary>
        void Configure(bool projection, float bodyCarry)
        {
            tuning.jointProjection = projection;
            tuning.bodyCarry = bodyCarry;
            foreach (var r in rigs) r.ApplyTuning();
        }

        // ------------------------------------------------------------------ [2] step into it

        /// <summary>
        /// The same strike, thrown standing still, stepping in and stepping out. This is the
        /// acceptance criterion for the slice.
        /// </summary>
        IEnumerator SectionStepIntoStrike()
        {
            report.AppendLine("[2] Stepping into a strike — identical pointer sweep, three footworks");
            report.AppendLine("    (peak fist speed along the fighter's facing, at the moment of the strike)");
            report.AppendLine();
            report.AppendLine("      projection   footwork       peak fwd m/s   peak total m/s   vs standing");
            report.AppendLine("      " + new string('-', 76));

            float carriedStanding = 0f, carriedForward = 0f, carriedBack = 0f;

            foreach (bool projection in new[] { true, false })
            {
                Configure(projection, ShippingBodyCarry);
                string label = projection ? "on" : "off";

                float standing = 0f, forward = 0f, backward = 0f;

                yield return Strike(new Key[0], v => standing = v, "standing", label, float.NaN);
                yield return Strike(new[] { Key.W }, v => forward = v, "stepping in (W)", label, standing);
                yield return Strike(new[] { Key.S }, v => backward = v, "stepping out (S)", label, standing);

                if (projection == ShippingProjection)
                {
                    carriedStanding = standing;
                    carriedForward = forward;
                    carriedBack = backward;
                }
                report.AppendLine();
            }

            float advance = fighter.Tuning.advanceSpeed;
            float contribution = carriedForward - carriedStanding;

            if (contribution < MinStepContribution)
                failures.Add(string.Format(CultureInfo.InvariantCulture,
                    "Stepping into the strike only added {0:0.000} m/s of fist speed ({1:0.000} -> " +
                    "{2:0.000}) — footwork is not reaching the punch.",
                    contribution, carriedStanding, carriedForward));

            // Deliberately no ceiling on the contribution. A peak above the fighter's own advance
            // speed is not evidence of cheating: the shoulder accelerates, the arm lags and then
            // whips through, and a pendulum's tip legitimately outruns its pivot. The place where
            // "no free energy" is actually checkable is the steady-state carry in section 1,
            // where the correct answer is exactly 1.0 and any excess has nowhere to hide.
            report.AppendLine(string.Format(CultureInfo.InvariantCulture,
                "    stepping in contributed {0:0.000} m/s to a strike, off a {1:0.000} m/s step",
                contribution, advance));

            if (carriedBack >= carriedStanding)
                failures.Add(string.Format(CultureInfo.InvariantCulture,
                    "Stepping away from the strike did not cost anything ({0:0.000} m/s backing out " +
                    "vs {1:0.000} standing) — momentum is being added but never subtracted, which " +
                    "means it is a bonus, not a physics contribution.",
                    carriedBack, carriedStanding));

            Configure(ShippingProjection, ShippingBodyCarry);
        }

        /// <summary>
        /// Holds the given footwork until the body is up to speed, throws one identical sweep,
        /// reports the peak fist speed along the fighter's facing, and walks back toward home.
        /// </summary>
        IEnumerator Strike(Key[] keys, Action<float> result, string label, string condition,
                           float standingReference)
        {
            yield return Hold(new Key[0], 0.5f);
            yield return Hold(keys, 0.7f);   // reach steady footwork speed before the sweep starts

            Vector3 facing = fighter.transform.forward;
            // Negative infinity, not zero: backing out of a strike drives the fist's forward
            // component below zero, and clamping that at zero would hide exactly the case the
            // slice has to prove — that a step away takes speed off.
            float peakForward = float.NegativeInfinity, peakTotal = 0f;

            rig.Activate();
            for (int i = 0; i < 25; i++)
            {
                rig.AddInputDelta(new Vector2(0f, 20f));
                yield return new WaitForFixedUpdate();
                peakForward = Mathf.Max(peakForward, Vector3.Dot(rig.FistVelocity, facing));
                peakTotal = Mathf.Max(peakTotal, rig.FistVelocity.magnitude);
            }
            rig.Release();

            result(peakForward);

            report.AppendLine(string.Format(CultureInfo.InvariantCulture,
                "      {0,10}   {1,-14} {2,12}   {3,14}   {4,11}",
                condition, label, F(peakForward), F(peakTotal),
                float.IsNaN(standingReference) ? "—"
                    : (peakForward - standingReference >= 0f ? "+" : "") +
                      F(peakForward - standingReference)));

            // Unwind: stop pushing, let the arm come home, and undo the ground covered.
            yield return Hold(new Key[0], tuning.recoveryTime + 0.5f);
            Recenter();
            yield return Hold(new Key[0], 0.3f);
        }

        // ------------------------------------------------------------------ [3] alignment

        /// <summary>
        /// Nothing in the code compares the step against the strike. Prove it anyway: sweep the
        /// fist to the fighter's right while circling right, then while circling left. If those
        /// come out equal, the velocities are not really being added.
        /// </summary>
        IEnumerator SectionAlignment()
        {
            report.AppendLine("[3] Alignment — rightward sweep thrown while circling right vs left");
            report.AppendLine("    (no dot product exists in the carry; this is vectors adding and cancelling)");
            report.AppendLine();
            report.AppendLine("      footwork          peak rightward fist m/s");
            report.AppendLine("      " + new string('-', 48));

            Configure(ShippingProjection, ShippingBodyCarry);

            float withStep = 0f, againstStep = 0f;

            yield return LateralStrike(new[] { Key.D }, "circling right (D)", v => withStep = v);
            yield return LateralStrike(new[] { Key.A }, "circling left (A)", v => againstStep = v);

            report.AppendLine();
            if (withStep - againstStep < MinStepContribution)
                failures.Add(string.Format(CultureInfo.InvariantCulture,
                    "A rightward sweep came out at {0:0.000} m/s stepping right and {1:0.000} m/s " +
                    "stepping left — footwork direction barely changes the strike, so circling is " +
                    "not part of throwing a punch.",
                    withStep, againstStep));
        }

        IEnumerator LateralStrike(Key[] keys, string label, Action<float> result)
        {
            yield return Hold(new Key[0], 0.5f);
            yield return Hold(keys, 0.7f);

            Vector3 right = fighter.transform.right;
            float peak = float.NegativeInfinity;

            rig.Activate();
            for (int i = 0; i < 25; i++)
            {
                rig.AddInputDelta(new Vector2(20f, 0f));
                yield return new WaitForFixedUpdate();
                peak = Mathf.Max(peak, Vector3.Dot(rig.FistVelocity, right));
            }
            rig.Release();
            result(peak);

            report.AppendLine(string.Format(CultureInfo.InvariantCulture,
                "      {0,-18} {1,20}", label, F(peak)));

            yield return Hold(new Key[0], tuning.recoveryTime + 0.5f);
            Recenter();
            yield return Hold(new Key[0], 0.3f);
        }

        // ------------------------------------------------------------------ plumbing

        /// <summary>
        /// Walks the fighter back to where it started, without disturbing the rig.
        ///
        /// The ring floor is 6.1 m across and a single test phase covers about 2 m, so a run this
        /// long will otherwise step off the edge and fall — and a falling fighter drags its arms
        /// with it, which reads as fist speed. That is how this test first reported a 2244 m/s
        /// punch. Every rigidbody is offset by the same vector as the root, so the rig lands in
        /// an identical pose at an identical velocity, just somewhere else; nothing about the
        /// measurement survives being moved except its position.
        /// </summary>
        void Recenter()
        {
            Vector3 delta = homePosition - fighter.transform.position;
            delta.y = 0f;
            if (delta.magnitude < 0.5f) return;

            var controller = fighter.GetComponent<CharacterController>();
            if (controller != null) controller.enabled = false;
            fighter.transform.position += delta;
            if (controller != null) controller.enabled = true;

            foreach (var rb in fighter.GetComponentsInChildren<Rigidbody>())
                rb.position += delta;

            Physics.SyncTransforms();
            recentres++;
        }

        static Key[] Opposite(Key[] keys)
        {
            var flipped = new Key[keys.Length];
            for (int i = 0; i < keys.Length; i++)
            {
                switch (keys[i])
                {
                    case Key.W: flipped[i] = Key.S; break;
                    case Key.S: flipped[i] = Key.W; break;
                    case Key.A: flipped[i] = Key.D; break;
                    case Key.D: flipped[i] = Key.A; break;
                    default: flipped[i] = keys[i]; break;
                }
            }
            return flipped;
        }

        IEnumerator Hold(Key[] keys, float duration)
        {
            heldKeys = keys;
            float end = Time.unscaledTime + duration;
            while (Time.unscaledTime < end)
            {
                // Watched continuously rather than sampled: a fighter that has left the floor
                // invalidates every number after it, and it is worth saying so loudly instead of
                // reporting the fall as a very fast punch.
                if (fighter != null && !fighter.IsGrounded) leftTheFloor = true;
                yield return null;
            }
        }

        /// <summary>
        /// Both swept values live on a ScriptableObject *asset*, and an editor keeps a mutated
        /// asset in memory long after play mode ends — leaving the last sweep condition behind
        /// would quietly re-tune the project.
        /// </summary>
        void RestoreTuning()
        {
            if (!tuningStashed || tuning == null) return;
            tuning.bodyCarry = authoredBodyCarry;
            tuning.jointProjection = authoredProjection;
            tuningStashed = false;

            if (rigs != null)
                foreach (var r in rigs) if (r != null) r.ApplyTuning();
        }

        void Finish()
        {
            heldKeys = new Key[0];
            RestoreTuning();

            report.AppendLine();
            report.AppendLine("Ring:         recentred " + recentres + " time(s); fighter " +
                              (leftTheFloor ? "LEFT THE FLOOR at some point" : "stayed grounded throughout"));
            if (leftTheFloor)
                failures.Add("The fighter left the floor during the run — it walked off the ring " +
                             "and fell, and a falling fighter drags its arms with it. Every speed " +
                             "above this line is suspect.");
            report.AppendLine();
            if (errorLogs.Count > 0)
            {
                report.AppendLine("Errors logged during the run:");
                foreach (var e in errorLogs) report.AppendLine("  " + e);
                failures.Add(errorLogs.Count + " error(s) were logged during play mode.");
                report.AppendLine();
            }

            report.AppendLine(new string('=', 78));
            if (failures.Count == 0)
                report.AppendLine("RESULT: PASS — footwork reaches the fist, and adds or subtracts by direction.");
            else
            {
                report.AppendLine("RESULT: " + failures.Count + " FAILURE(S)");
                foreach (var f in failures) report.AppendLine("  - " + f);
            }

            string text = report.ToString();
            Flush();

            if (failures.Count == 0) Debug.Log("[GlassJaw] Body momentum test PASS\n" + text);
            else Debug.LogError("[GlassJaw] Body momentum test FAILED\n" + text);

#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#endif
        }

        void Flush()
        {
            try
            {
                var dir = Path.GetDirectoryName(Path.GetFullPath(ReportPath));
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(ReportPath, report.ToString());
            }
            catch (Exception e)
            {
                Debug.LogWarning("[GlassJaw] Could not write body momentum report: " + e.Message);
            }
        }

        static string F(float v) { return v.ToString("0.000", CultureInfo.InvariantCulture); }
    }
}
