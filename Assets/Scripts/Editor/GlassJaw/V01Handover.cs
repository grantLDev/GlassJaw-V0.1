using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace GlassJaw.EditorTools
{
    /// <summary>
    /// Confirms the editor is in a clean, playable state after the V0.1 movement slice:
    /// nothing mid-compile, every asset wired, and the Ring scene loaded and active so
    /// pressing Play just works.
    /// </summary>
    public static class V01Handover
    {
        const string FighterPrefabPath = "Assets/Prefabs/Fighter/Fighter.prefab";
        const string RingScenePath = "Assets/Scenes/Ring.unity";
        const string TuningPath = "Assets/ScriptableObjects/BodyTuning.asset";
        const string ControllerPath = "Assets/Animations/FighterLocomotion.controller";
        const string ReportPath = "Logs/GlassJaw_Handover.txt";
        const string Marker = ".glassjaw/handover-check";

        [MenuItem("GlassJaw/V0.1/Verify Handover State")]
        public static void Verify()
        {
            var report = new StringBuilder();
            var problems = new List<string>();

            report.AppendLine("GlassJaw — V0.1 handover state check");
            report.AppendLine(new string('=', 72));
            report.AppendLine();

            report.AppendLine("[editor]");
            report.AppendLine("  isPlaying:      " + EditorApplication.isPlaying);
            report.AppendLine("  isCompiling:    " + EditorApplication.isCompiling);
            report.AppendLine("  isUpdating:     " + EditorApplication.isUpdating);
            if (EditorApplication.isPlaying) problems.Add("Editor is still in play mode.");
            if (EditorApplication.isCompiling) problems.Add("Editor is still compiling.");
            report.AppendLine();

            // ---- assets ------------------------------------------------------
            report.AppendLine("[assets]");
            foreach (var path in new[] { TuningPath, ControllerPath, FighterPrefabPath, RingScenePath })
            {
                bool exists = !string.IsNullOrEmpty(AssetDatabase.AssetPathToGUID(path));
                report.AppendLine("  " + (exists ? "OK      " : "MISSING ") + path);
                if (!exists) problems.Add("Missing asset: " + path);
            }
            report.AppendLine();

            // ---- prefab wiring -----------------------------------------------
            report.AppendLine("[fighter prefab]");
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(FighterPrefabPath);
            if (prefab == null)
            {
                problems.Add("Fighter prefab could not be loaded.");
            }
            else
            {
                var cc = prefab.GetComponent<CharacterController>();
                var movement = prefab.GetComponent<FighterMovement>();
                var loco = prefab.GetComponent<FighterLocomotionAnimator>();
                var animator = prefab.GetComponentInChildren<Animator>();

                report.AppendLine("  CharacterController:  " + (cc != null
                    ? "height " + cc.height.ToString("0.00") + ", radius " + cc.radius.ToString("0.00") +
                      ", center " + cc.center.ToString("0.00")
                    : "MISSING"));
                if (cc == null) problems.Add("Fighter prefab has no CharacterController.");

                if (movement == null)
                {
                    problems.Add("Fighter prefab has no FighterMovement.");
                }
                else
                {
                    var so = new SerializedObject(movement);
                    var tuning = so.FindProperty("tuning").objectReferenceValue;
                    var actions = so.FindProperty("inputActions").objectReferenceValue;
                    var actionPath = so.FindProperty("moveActionPath").stringValue;

                    report.AppendLine("  FighterMovement:      tuning=" + Name(tuning) +
                                      ", inputActions=" + Name(actions) + ", action='" + actionPath + "'");
                    if (tuning == null) problems.Add("FighterMovement.tuning is not assigned.");
                    if (actions == null) problems.Add("FighterMovement.inputActions is not assigned.");

                    var asset = actions as InputActionAsset;
                    if (asset != null && asset.FindAction(actionPath, false) == null)
                        problems.Add("Input action '" + actionPath + "' does not exist in " + asset.name);
                }

                if (loco == null)
                {
                    problems.Add("Fighter prefab has no FighterLocomotionAnimator.");
                }
                else
                {
                    var so = new SerializedObject(loco);
                    report.AppendLine("  LocomotionAnimator:   animator=" +
                                      Name(so.FindProperty("animator").objectReferenceValue) +
                                      ", movement=" + Name(so.FindProperty("movement").objectReferenceValue));
                }

                if (animator == null)
                {
                    problems.Add("Fighter prefab has no Animator.");
                }
                else
                {
                    report.AppendLine("  Animator:             controller=" +
                                      (animator.runtimeAnimatorController != null ? animator.runtimeAnimatorController.name : "NONE") +
                                      ", avatar=" + (animator.avatar != null ? animator.avatar.name : "NONE") +
                                      ", rootMotion=" + animator.applyRootMotion);
                    if (animator.runtimeAnimatorController == null)
                        problems.Add("Fighter animator has no controller assigned.");
                    if (animator.avatar == null || !animator.avatar.isHuman)
                        problems.Add("Fighter animator avatar is not a valid humanoid.");
                    if (animator.applyRootMotion)
                        problems.Add("Fighter animator has root motion enabled.");
                }
            }
            report.AppendLine();

            // ---- scenes ------------------------------------------------------
            report.AppendLine("[scenes loaded]");
            Scene ring = default(Scene);
            bool ringLoaded = false;
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var s = SceneManager.GetSceneAt(i);
                report.AppendLine("  " + s.name + "  (" + (string.IsNullOrEmpty(s.path) ? "unsaved" : s.path) + ")" +
                                  (s.isDirty ? "  [UNSAVED CHANGES]" : "") +
                                  (s == SceneManager.GetActiveScene() ? "  <- active" : ""));
                if (s.path == RingScenePath) { ring = s; ringLoaded = true; }
            }

            if (ringLoaded && SceneManager.GetActiveScene() != ring)
            {
                SceneManager.SetActiveScene(ring);
                report.AppendLine("  -> made Ring the active scene");
            }

            if (ringLoaded)
            {
                var roots = ring.GetRootGameObjects();
                report.AppendLine("  Ring contents: " + string.Join(", ", roots.Select(r => r.name).ToArray()));
                if (!roots.Any(r => r.GetComponent<FighterMovement>() != null))
                    problems.Add("Ring scene has no Fighter with FighterMovement.");
                if (!roots.Any(r => r.GetComponentInChildren<Camera>() != null))
                    problems.Add("Ring scene has no camera.");
                if (ring.isDirty)
                {
                    EditorSceneManager.SaveScene(ring);
                    report.AppendLine("  -> saved Ring scene");
                }
            }
            else
            {
                report.AppendLine("  NOTE: Ring is not currently loaded — open " + RingScenePath + " to play.");
            }
            report.AppendLine();

            AssetDatabase.SaveAssets();

            report.AppendLine(new string('=', 72));
            if (problems.Count == 0)
                report.AppendLine("RESULT: PASS — project is in a clean, playable state.");
            else
            {
                report.AppendLine("RESULT: " + problems.Count + " PROBLEM(S)");
                foreach (var p in problems) report.AppendLine("  - " + p);
            }

            string text = report.ToString();
            var dir = Path.GetDirectoryName(Path.GetFullPath(ReportPath));
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(ReportPath, text);

            if (problems.Count == 0) Debug.Log("[GlassJaw] Handover PASS\n" + text);
            else Debug.LogError("[GlassJaw] Handover problems\n" + text);
        }

        static string Name(UnityEngine.Object o) { return o != null ? o.name : "NULL"; }

        [InitializeOnLoadMethod]
        static void RunOnceIfRequested()
        {
            if (!File.Exists(Marker)) return;
            EditorApplication.delayCall += () =>
            {
                try { File.Delete(Marker); } catch (Exception) { }
                Verify();
            };
        }
    }
}
