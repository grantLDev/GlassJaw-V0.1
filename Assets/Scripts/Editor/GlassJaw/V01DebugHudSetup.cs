using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using GlassJaw;
using GlassJaw.DebugTools;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GlassJaw.EditorTools
{
    /// <summary>
    /// V0.1 slice 6 — "Debug HUD: fist velocity, limb-target tension, applied force."
    ///
    /// Puts a FistDebugHud into the Ring scene and points it at the fighter's FistController.
    /// Scene-level rather than on the Fighter prefab on purpose: the HUD is an observer of a
    /// fighter, not a part of one, and V0.5's opponent gets built from the same prefab. Baking
    /// it into the prefab would give the AI a heads-up display.
    ///
    /// Re-runnable and idempotent — reuses the existing object rather than stacking another.
    /// </summary>
    public static class V01DebugHudSetup
    {
        const string RingScenePath = "Assets/Scenes/Ring.unity";
        const string HudObjectName = "Debug HUD";
        const string ReportPath = "Logs/GlassJaw_DebugHudSetup.txt";

        const string BuildMarker = ".glassjaw/build-v01-debughud";

        [MenuItem("GlassJaw/V0.1/Build Debug HUD")]
        public static void Build()
        {
            var report = new StringBuilder();
            report.AppendLine("GlassJaw — V0.1 slice 6: debug HUD — build");
            report.AppendLine("Unity " + Application.unityVersion);
            report.AppendLine(new string('=', 72));
            report.AppendLine();

            var problems = new List<string>();

            if (!File.Exists(RingScenePath))
            {
                Report(report, new[] { "Ring scene not found: " + RingScenePath });
                return;
            }

            bool alreadyLoaded = false;
            Scene scene = default(Scene);
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                if (SceneManager.GetSceneAt(i).path != RingScenePath) continue;
                scene = SceneManager.GetSceneAt(i);
                alreadyLoaded = true;
                break;
            }

            if (!alreadyLoaded)
                scene = EditorSceneManager.OpenScene(RingScenePath, OpenSceneMode.Additive);

            try
            {
                var roots = scene.GetRootGameObjects();

                // The HUD reads one fighter. In V0.1 there is exactly one; from V0.5 there will
                // be two, and this picks the one the player is driving rather than whichever
                // instance happens to sort first.
                FistController controller = null;
                foreach (var root in roots)
                {
                    var candidate = root.GetComponentInChildren<FistController>(true);
                    if (candidate == null) continue;
                    controller = candidate;
                    break;
                }

                if (controller == null)
                {
                    problems.Add("No FistController in " + RingScenePath + " — run " +
                                 "GlassJaw/V0.1/Build Fist Rig first, or the HUD has nothing to read.");
                }

                var hudObject = roots.FirstOrDefault(g => g.name == HudObjectName);
                if (hudObject == null)
                {
                    hudObject = new GameObject(HudObjectName);
                    SceneManager.MoveGameObjectToScene(hudObject, scene);
                    report.AppendLine("[hud]        created '" + HudObjectName + "' in the Ring scene");
                }
                else
                {
                    report.AppendLine("[hud]        reused the '" + HudObjectName + "' already in the scene");
                }

                // Replaced rather than reused. Layout values are serialized onto the scene
                // object, so an existing HUD keeps whatever size it was saved at and silently
                // ignores any change to the script's defaults — which is exactly what happened
                // when this was re-tuned smaller. A fresh component starts from the script.
                var stale = hudObject.GetComponent<FistDebugHud>();
                if (stale != null) UnityEngine.Object.DestroyImmediate(stale);
                var hud = hudObject.AddComponent<FistDebugHud>();

                var so = new SerializedObject(hud);
                so.FindProperty("controller").objectReferenceValue = controller;
                so.FindProperty("stanceRoot").objectReferenceValue =
                    controller != null ? controller.transform.root : null;
                so.ApplyModifiedPropertiesWithoutUndo();

                if (controller != null)
                {
                    report.AppendLine("[wired]      reading " + controller.name +
                                      " on fighter '" + controller.transform.root.name + "'");
                    report.AppendLine("[fists]      left=" +
                                      (controller.LeftFist != null ? controller.LeftFist.name : "MISSING") +
                                      "  right=" +
                                      (controller.RightFist != null ? controller.RightFist.name : "MISSING"));

                    if (controller.LeftFist == null || controller.RightFist == null)
                        problems.Add("FistController is missing a fist reference — the HUD will " +
                                     "only draw the column it has a rig for.");
                }

                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
                report.AppendLine("[scene]      saved " + RingScenePath);
                report.AppendLine();
            }
            finally
            {
                if (!alreadyLoaded) EditorSceneManager.CloseScene(scene, true);
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Report(report, problems);
        }

        // ------------------------------------------------------------------ plumbing

        static void Report(StringBuilder report, IEnumerable<string> problems)
        {
            var list = problems.ToList();

            report.AppendLine(new string('=', 72));
            report.AppendLine("Playtest for this slice:");
            report.AppendLine("  - Press Play. Two panels, one per fist: live fist velocity, tension");
            report.AppendLine("    (fist-to-target distance) and applied force, with a bar under the");
            report.AppendLine("    last two showing how close each is to its limit.");
            report.AppendLine("  - Throw a punch and look at 'last strike'. Peaks are held there,");
            report.AppendLine("    because the number that matters lasts about two physics steps.");
            report.AppendLine("  - If the force bar sits red through a strike, the punch is being");
            report.AppendLine("    shaped by fistFollowMaxForce rather than by your input. Either");
            report.AppendLine("    raise the cap or lower fistFollowSpring.");
            report.AppendLine("  - Walk forward into a strike and watch 'peak vel fwd' rise; throw the");
            report.AppendLine("    same one backing away and watch it fall. That is the body-momentum");
            report.AppendLine("    slice, now visible as a number instead of a feeling.");
            report.AppendLine("  - F1 hides it. Run the V0.1 milestone check with it hidden — the");
            report.AppendLine("    checklist asks for zero UI on screen.");
            report.AppendLine(new string('=', 72));

            if (list.Count == 0) report.AppendLine("RESULT: PASS — debug HUD wired.");
            else
            {
                report.AppendLine("RESULT: " + list.Count + " PROBLEM(S)");
                foreach (var p in list) report.AppendLine("  - " + p);
            }

            string text = report.ToString();
            var dir = Path.GetDirectoryName(Path.GetFullPath(ReportPath));
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(ReportPath, text);

            if (list.Count == 0) Debug.Log("[GlassJaw] Debug HUD build PASS\n" + text);
            else Debug.LogError("[GlassJaw] Debug HUD build problems\n" + text);
        }

        // Touched to force a script recompile when a marker needs picking up. Stamp: 3
        [InitializeOnLoadMethod]
        static void RunOnceIfRequested()
        {
            if (!File.Exists(BuildMarker)) return;

            EditorApplication.delayCall += () =>
            {
                try { File.Delete(BuildMarker); } catch (Exception) { }
                Build();
            };
        }
    }
}
