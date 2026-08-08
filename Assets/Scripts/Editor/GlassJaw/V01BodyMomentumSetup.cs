using System;
using System.IO;
using System.Linq;
using System.Text;
using GlassJaw;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GlassJaw.EditorTools
{
    /// <summary>
    /// V0.1 slice 5 — "Body-momentum contribution to strike force from WASD velocity."
    ///
    /// Tiny compared to the fist rig pass, because the slice is mostly one component and one
    /// impulse: this puts a BodyMomentum on the fighter root, points it at FighterMovement, and
    /// hands it to every FistRig on the prefab so the arms are carried by the footwork.
    ///
    /// Re-runnable, and idempotent — it reuses an existing component rather than stacking
    /// another one. V01FistRigSetup calls Ensure() as part of its own build too, so re-running
    /// the fist rig pass cannot silently drop the wiring.
    /// </summary>
    public static class V01BodyMomentumSetup
    {
        const string FighterPrefabPath = "Assets/Prefabs/Fighter/Fighter.prefab";
        const string ReportPath = "Logs/GlassJaw_BodyMomentumSetup.txt";

        const string BuildMarker = ".glassjaw/build-v01-bodymomentum";
        const string TestMarker = ".glassjaw/test-v01-bodymomentum";
        const string BuildAndTestMarker = ".glassjaw/buildtest-v01-bodymomentum";

        [MenuItem("GlassJaw/V0.1/Build Body Momentum")]
        public static void Build()
        {
            var report = new StringBuilder();
            report.AppendLine("GlassJaw — V0.1 slice 5: body momentum — build");
            report.AppendLine("Unity " + Application.unityVersion);
            report.AppendLine(new string('=', 72));
            report.AppendLine();

            if (!File.Exists(FighterPrefabPath))
            {
                Report(report, new[] { "Fighter prefab not found: " + FighterPrefabPath });
                return;
            }

            var problems = new System.Collections.Generic.List<string>();
            var root = PrefabUtility.LoadPrefabContents(FighterPrefabPath);
            try
            {
                var momentum = Ensure(root, report, problems);
                if (momentum != null)
                    PrefabUtility.SaveAsPrefabAsset(root, FighterPrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            report.AppendLine("[prefab]     saved " + FighterPrefabPath);
            report.AppendLine();

            V01FistRigSetup.RefreshFighterInRingScene(report);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Report(report, problems);
        }

        /// <summary>
        /// Adds (or finds) BodyMomentum on the fighter root and wires every FistRig to it.
        /// Safe to call from inside another pass that already has the prefab contents open.
        /// </summary>
        public static BodyMomentum Ensure(GameObject root, StringBuilder report,
                                          System.Collections.Generic.List<string> problems)
        {
            // An earlier cut of this slice put a BodyAnchor component on the chest; measuring it
            // showed it made the carry worse, so the script is gone and the prefab is left
            // holding a reference to nothing. Clear those out rather than leaving the fighter
            // permanently warning about a missing script.
            int stripped = 0;
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                stripped += GameObjectUtility.RemoveMonoBehavioursWithMissingScript(t.gameObject);
            if (stripped > 0 && report != null)
                report.AppendLine("[cleanup]    removed " + stripped + " missing-script component(s)");

            var movement = root.GetComponent<FighterMovement>();
            if (movement == null)
            {
                problems.Add("Fighter prefab root has no FighterMovement — there is no body " +
                             "velocity to carry the arms with. Run GlassJaw/V0.1/Build Movement " +
                             "Slice first.");
                return null;
            }

            var momentum = root.GetComponent<BodyMomentum>();
            if (momentum == null)
            {
                momentum = root.AddComponent<BodyMomentum>();
                if (report != null) report.AppendLine("[momentum]   added BodyMomentum to " + root.name);
            }
            else if (report != null)
            {
                report.AppendLine("[momentum]   reused the BodyMomentum already on " + root.name);
            }

            var mso = new SerializedObject(momentum);
            mso.FindProperty("movement").objectReferenceValue = movement;
            mso.ApplyModifiedPropertiesWithoutUndo();

            var rigs = root.GetComponentsInChildren<FistRig>(true);
            if (rigs.Length == 0)
                problems.Add("No FistRig on the fighter prefab — run GlassJaw/V0.1/Build Fist Rig " +
                             "first, or footwork has no limb to reach.");

            foreach (var rig in rigs)
            {
                var so = new SerializedObject(rig);
                so.FindProperty("bodyMomentum").objectReferenceValue = momentum;
                so.ApplyModifiedPropertiesWithoutUndo();
                if (report != null)
                    report.AppendLine("[wired]      " + rig.name + " carried by " + momentum.name);
            }

            if (report != null)
            {
                var tuning = AssetDatabase.LoadAssetAtPath<PunchTuning>(
                    "Assets/ScriptableObjects/PunchTuning.asset");
                report.AppendLine("[tuning]     bodyCarry = " +
                                  (tuning != null ? tuning.bodyCarry.ToString("0.00") : "?") +
                                  "  (0 = the shoulder carries the arm on its own, which it does)");
                report.AppendLine();
            }

            return momentum;
        }

        // ------------------------------------------------------------------ play test

        [MenuItem("GlassJaw/V0.1/Run Body Momentum Test")]
        public static void RunSmokeTest()
        {
            if (EditorApplication.isPlaying)
            {
                Debug.LogWarning("[GlassJaw] Already in play mode.");
                return;
            }

            V01FistRigSetup.OpenRingScene();
            SessionState.SetBool(DebugTools.BodyMomentumSmokeTest.SessionFlag, true);
            EditorApplication.EnterPlaymode();
        }

        // ------------------------------------------------------------------ plumbing

        static void Report(StringBuilder report,
                           System.Collections.Generic.IEnumerable<string> problems)
        {
            var list = problems.ToList();

            report.AppendLine(new string('=', 72));
            report.AppendLine("Playtest for this slice:");
            report.AppendLine("  - Stand still and throw a strike, then walk forward into the same");
            report.AppendLine("    strike. The stepped one should visibly carry further and faster.");
            report.AppendLine("  - Throw while backing away (S): the same mouse motion should land");
            report.AppendLine("    softer — the step is taking speed off the fist, not adding none.");
            report.AppendLine("  - Circle right (D) and sweep the fist right: the swing should whip.");
            report.AppendLine("    Circle left through the same sweep and it should feel smothered.");
            report.AppendLine("  - Walk around with both fists in guard: the arms should ride the body");
            report.AppendLine("    steadily, not lag behind and snap forward at each change of pace.");
            report.AppendLine("  - GlassJaw/V0.1/Run Body Momentum Test measures all of the above off");
            report.AppendLine("    rigidbody velocity, which is the part the eye cannot judge.");
            report.AppendLine(new string('=', 72));

            if (list.Count == 0) report.AppendLine("RESULT: PASS — body momentum wired.");
            else
            {
                report.AppendLine("RESULT: " + list.Count + " PROBLEM(S)");
                foreach (var p in list) report.AppendLine("  - " + p);
            }

            string text = report.ToString();
            var dir = Path.GetDirectoryName(Path.GetFullPath(ReportPath));
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(ReportPath, text);

            if (list.Count == 0) Debug.Log("[GlassJaw] Body momentum build PASS\n" + text);
            else Debug.LogError("[GlassJaw] Body momentum build problems\n" + text);
        }

        // Touched to force a script recompile when a marker needs picking up. Stamp: 9
        [InitializeOnLoadMethod]
        static void RunOnceIfRequested()
        {
            if (File.Exists(BuildAndTestMarker))
            {
                EditorApplication.delayCall += () =>
                {
                    Delete(BuildAndTestMarker);
                    Build();
                    // Chained rather than run inline: Build saves assets, and entering play mode
                    // in the same callback races that import.
                    EditorApplication.delayCall += RunSmokeTest;
                };
            }
            else if (File.Exists(BuildMarker))
            {
                EditorApplication.delayCall += () => { Delete(BuildMarker); Build(); };
            }
            else if (File.Exists(TestMarker))
            {
                EditorApplication.delayCall += () => { Delete(TestMarker); RunSmokeTest(); };
            }
        }

        static void Delete(string path)
        {
            try { File.Delete(path); } catch (Exception) { }
        }
    }
}
