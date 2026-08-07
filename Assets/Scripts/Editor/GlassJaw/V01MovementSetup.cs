using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using GlassJaw;
using GlassJaw.DebugTools;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace GlassJaw.EditorTools
{
    /// <summary>
    /// V0.1 slice 2 — "WASD ring movement drives a target velocity, no physics forces on the body yet."
    ///
    /// Assembles everything the slice needs: the BodyTuning asset, a locomotion Animator
    /// Controller built from the imported Mixamo clips, the Fighter prefab, and the Ring scene.
    /// Re-runnable; it overwrites its own outputs and leaves everything else alone.
    /// </summary>
    public static class V01MovementSetup
    {
        const string FighterModelPrefab = "Assets/Gang members - characters pack/Prefabs/Man_1.prefab";
        const string InputActionsPath = "Assets/InputSystem_Actions.inputactions";

        const string BoxingFbx = "Assets/Animations/Boxing.fbx";
        const string WalkingFbx = "Assets/Animations/Walking.fbx";
        const string MixamoTake = "mixamo.com";

        const string TuningPath = "Assets/ScriptableObjects/BodyTuning.asset";
        const string ControllerPath = "Assets/Animations/FighterLocomotion.controller";
        const string FighterPrefabPath = "Assets/Prefabs/Fighter/Fighter.prefab";
        const string RingScenePath = "Assets/Scenes/Ring.unity";

        const string ReportPath = "Logs/GlassJaw_MovementSetup.txt";
        const string BuildMarker = ".glassjaw/build-v01-movement";
        const string TestMarker = ".glassjaw/run-movement-test";

        static StringBuilder report;
        static List<string> problems;

        [MenuItem("GlassJaw/V0.1/Build Movement Slice")]
        public static void Build()
        {
            report = new StringBuilder();
            problems = new List<string>();

            report.AppendLine("GlassJaw — V0.1 slice 2: WASD ring footwork — build");
            report.AppendLine("Unity " + Application.unityVersion);
            report.AppendLine(new string('=', 72));
            report.AppendLine();

            EnsureFolders();

            var tuning = BuildTuningAsset();
            var idleClip = ConfigureClip(BoxingFbx, "Idle_Boxing", true);
            var walkClip = ConfigureClip(WalkingFbx, "Walk", true);
            var controller = BuildAnimatorController(idleClip, walkClip);
            BuildFighterPrefab(tuning, controller);
            BuildRingScene();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Finish();
        }

        // ------------------------------------------------------------------ folders

        static void EnsureFolders()
        {
            string[] folders =
            {
                "Assets/ScriptableObjects",
                "Assets/Prefabs",
                "Assets/Prefabs/Fighter",
                "Assets/Scenes",
            };
            foreach (var f in folders)
            {
                if (AssetDatabase.IsValidFolder(f)) continue;
                var parent = Path.GetDirectoryName(f).Replace('\\', '/');
                AssetDatabase.CreateFolder(parent, Path.GetFileName(f));
            }
        }

        // ------------------------------------------------------------------ tuning

        static BodyTuning BuildTuningAsset()
        {
            var tuning = AssetDatabase.LoadAssetAtPath<BodyTuning>(TuningPath);
            if (tuning == null)
            {
                tuning = ScriptableObject.CreateInstance<BodyTuning>();
                AssetDatabase.CreateAsset(tuning, TuningPath);
                report.AppendLine("[tuning]     created " + TuningPath);
            }
            else
            {
                report.AppendLine("[tuning]     kept existing " + TuningPath + " (values not overwritten)");
            }

            report.AppendLine("             advance " + tuning.advanceSpeed + "  retreat " + tuning.retreatSpeed +
                              "  lateral " + tuning.lateralSpeed + " m/s");
            report.AppendLine();
            return tuning;
        }

        // ------------------------------------------------------------------ clips

        /// <summary>
        /// Trims each Mixamo FBX down to its single real take, names it, and enables looping.
        /// The exports also carry a ~1-frame "Armature|Armature|mixamo.com|Layer0" stub take that
        /// is not useful and only invites mis-wiring, so it is dropped here.
        /// </summary>
        static AnimationClip ConfigureClip(string fbxPath, string clipName, bool loop)
        {
            var importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
            if (importer == null)
            {
                problems.Add("Model importer not found: " + fbxPath);
                return null;
            }

            var current = importer.clipAnimations;
            bool alreadyCorrect = current.Length == 1 && current[0].name == clipName && current[0].loopTime == loop;

            if (!alreadyCorrect)
            {
                var defaults = importer.defaultClipAnimations;
                var chosen = defaults.FirstOrDefault(c => c.takeName == MixamoTake);
                if (chosen == null) chosen = defaults.OrderByDescending(c => c.lastFrame - c.firstFrame).FirstOrDefault();
                if (chosen == null)
                {
                    problems.Add("No animation take found in " + fbxPath);
                    return null;
                }

                chosen.name = clipName;
                chosen.loopTime = loop;
                importer.clipAnimations = new[] { chosen };
                importer.SaveAndReimport();
                report.AppendLine("[clip]       " + fbxPath + "  ->  '" + clipName + "' (loop=" + loop + ", stub take dropped)");
            }
            else
            {
                report.AppendLine("[clip]       " + fbxPath + "  ->  '" + clipName + "' already configured");
            }

            var clip = AssetDatabase.LoadAllAssetsAtPath(fbxPath)
                .OfType<AnimationClip>()
                .FirstOrDefault(c => !c.name.StartsWith("__preview__"));

            if (clip == null) problems.Add("No AnimationClip produced by " + fbxPath);
            else report.AppendLine("             '" + clip.name + "'  " + clip.length.ToString("0.00") +
                                   "s  loop=" + clip.isLooping + "  human=" + clip.isHumanMotion);

            return clip;
        }

        // ------------------------------------------------------------------ animator

        static AnimatorController BuildAnimatorController(AnimationClip idle, AnimationClip walk)
        {
            report.AppendLine();
            if (idle == null || walk == null)
            {
                problems.Add("Cannot build the locomotion controller without both clips.");
                return null;
            }

            // Rebuilt from scratch each run — it is a placeholder that V0.2c deletes outright.
            AssetDatabase.DeleteAsset(ControllerPath);
            var controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            controller.AddParameter("Speed", AnimatorControllerParameterType.Float);

            BlendTree tree;
            var state = controller.CreateBlendTreeInController("Footwork", out tree);
            tree.blendType = BlendTreeType.Simple1D;
            tree.blendParameter = "Speed";
            tree.useAutomaticThresholds = false;
            tree.AddChild(idle, 0f);
            tree.AddChild(walk, 1f);

            controller.layers[0].stateMachine.defaultState = state;

            EditorUtility.SetDirty(controller);
            report.AppendLine("[animator]   " + ControllerPath + "  (Speed 0 -> '" + idle.name + "', 1 -> '" + walk.name + "')");
            report.AppendLine();
            return controller;
        }

        // ------------------------------------------------------------------ prefab

        static void BuildFighterPrefab(BodyTuning tuning, AnimatorController controller)
        {
            var modelPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(FighterModelPrefab);
            if (modelPrefab == null)
            {
                problems.Add("Fighter model prefab not found: " + FighterModelPrefab);
                return;
            }

            var inputAsset = AssetDatabase.LoadAssetAtPath<InputActionAsset>(InputActionsPath);
            if (inputAsset == null) problems.Add("Input actions asset not found: " + InputActionsPath);

            var root = new GameObject("Fighter");
            try
            {
                var model = (GameObject)PrefabUtility.InstantiatePrefab(modelPrefab);
                model.transform.SetParent(root.transform, false);
                model.transform.localPosition = Vector3.zero;
                model.transform.localRotation = Quaternion.identity;

                // Unpack the character prefab into this one.
                //
                // Left as a nested prefab instance, the Animator's controller has to be stored as a
                // property override on that nested instance — and Unity does not reliably apply that
                // override when the outer prefab is instantiated, so the fighter loads with a null
                // controller and silently never animates. Unpacking makes this prefab own the
                // Animator outright. The character model is static art, so there is nothing to gain
                // from keeping the link.
                PrefabUtility.UnpackPrefabInstance(model, PrefabUnpackMode.Completely,
                                                   InteractionMode.AutomatedAction);

                var animator = model.GetComponentInChildren<Animator>();
                if (animator == null)
                {
                    problems.Add("No Animator on the fighter model prefab.");
                }
                else
                {
                    animator.runtimeAnimatorController = controller;
                    // Movement is code-driven this version; root motion would fight it.
                    animator.applyRootMotion = false;
                    animator.updateMode = AnimatorUpdateMode.Normal;
                    animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                    report.AppendLine("[prefab]     animator avatar: " +
                                      (animator.avatar != null ? animator.avatar.name : "NONE") +
                                      ", rootMotion=off");
                    if (animator.avatar == null || !animator.avatar.isHuman)
                        problems.Add("Fighter animator has no valid humanoid avatar.");
                }

                // Size the capsule from the actual mesh rather than guessing.
                var renderers = root.GetComponentsInChildren<SkinnedMeshRenderer>();
                Bounds bounds = new Bounds(Vector3.zero, Vector3.zero);
                bool first = true;
                foreach (var r in renderers)
                {
                    if (first) { bounds = r.bounds; first = false; }
                    else bounds.Encapsulate(r.bounds);
                }

                float height = first ? 1.8f : Mathf.Clamp(bounds.max.y, 1.2f, 2.2f);
                float radius = first ? 0.25f : Mathf.Clamp(bounds.extents.z, 0.18f, 0.35f);
                report.AppendLine("[prefab]     measured mesh bounds: size " + bounds.size.ToString("0.00") +
                                  "  ->  controller height " + height.ToString("0.00") +
                                  ", radius " + radius.ToString("0.00"));

                var cc = root.AddComponent<CharacterController>();
                cc.height = height;
                cc.radius = radius;
                cc.center = new Vector3(0f, height * 0.5f, 0f);
                cc.slopeLimit = 45f;
                cc.stepOffset = 0.3f;
                cc.skinWidth = 0.02f;
                cc.minMoveDistance = 0f;

                var movement = root.AddComponent<FighterMovement>();
                var mso = new SerializedObject(movement);
                mso.FindProperty("tuning").objectReferenceValue = tuning;
                mso.FindProperty("inputActions").objectReferenceValue = inputAsset;
                mso.ApplyModifiedPropertiesWithoutUndo();

                var loco = root.AddComponent<FighterLocomotionAnimator>();
                var lso = new SerializedObject(loco);
                lso.FindProperty("animator").objectReferenceValue = animator;
                lso.FindProperty("movement").objectReferenceValue = movement;
                lso.ApplyModifiedPropertiesWithoutUndo();

                PrefabUtility.SaveAsPrefabAsset(root, FighterPrefabPath);
                report.AppendLine("[prefab]     " + FighterPrefabPath);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
            report.AppendLine();
        }

        // ------------------------------------------------------------------ scene

        static void BuildRingScene()
        {
            if (File.Exists(RingScenePath))
            {
                RefreshFighterInRingScene();
                return;
            }

            // Built in an additive scratch scene so the scene the user currently has open —
            // and any unsaved work in it — is never touched or prompted about.
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            try
            {
                var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
                floor.name = "Ring Floor";
                floor.transform.localScale = new Vector3(6.1f, 0.2f, 6.1f);
                floor.transform.position = new Vector3(0f, -0.1f, 0f);
                SceneManager.MoveGameObjectToScene(floor, scene);

                var lightGo = new GameObject("Directional Light");
                var light = lightGo.AddComponent<Light>();
                light.type = LightType.Directional;
                light.intensity = 1.1f;
                light.shadows = LightShadows.Soft;
                lightGo.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
                SceneManager.MoveGameObjectToScene(lightGo, scene);

                // Fixed vantage over the ring. The real first-person soft-lock camera is V0.7 —
                // this exists only so the footwork is visible while it is being tuned.
                var camGo = new GameObject("Debug Ring Camera");
                var cam = camGo.AddComponent<Camera>();
                camGo.AddComponent<AudioListener>();
                camGo.tag = "MainCamera";
                camGo.transform.position = new Vector3(0f, 2.6f, -4.5f);
                camGo.transform.LookAt(new Vector3(0f, 1.0f, 0f));
                cam.fieldOfView = 55f;
                SceneManager.MoveGameObjectToScene(camGo, scene);

                var fighterPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(FighterPrefabPath);
                if (fighterPrefab == null)
                {
                    problems.Add("Fighter prefab missing, cannot populate the ring scene.");
                }
                else
                {
                    var fighter = (GameObject)PrefabUtility.InstantiatePrefab(fighterPrefab, scene);
                    fighter.transform.position = Vector3.zero;
                    fighter.transform.rotation = Quaternion.identity;
                }

                EditorSceneManager.SaveScene(scene, RingScenePath);
                report.AppendLine("[scene]      created " + RingScenePath + " (6.1 m floor, fighter at origin)");
            }
            finally
            {
                EditorSceneManager.CloseScene(scene, true);
            }
            report.AppendLine();
        }

        /// <summary>
        /// Replaces the Ring scene's Fighter with a fresh instance of the current prefab.
        ///
        /// Rebuilding the prefab does not reliably refresh an already-instantiated copy — in
        /// particular the Animator Controller, which lives as an override on the nested character
        /// prefab and silently resolves to null on a stale instance. That failure is invisible in
        /// the editor (the model still poses) and only shows up as "nothing is animating" at
        /// runtime, so the instance is re-created outright rather than patched.
        /// </summary>
        static void RefreshFighterInRingScene()
        {
            var fighterPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(FighterPrefabPath);
            if (fighterPrefab == null)
            {
                problems.Add("Fighter prefab missing, cannot refresh the ring scene.");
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
                Vector3 position = Vector3.zero;
                Quaternion rotation = Quaternion.identity;

                foreach (var root in scene.GetRootGameObjects())
                {
                    if (root.GetComponent<FighterMovement>() == null) continue;
                    position = root.transform.position;
                    rotation = root.transform.rotation;
                    UnityEngine.Object.DestroyImmediate(root);
                }

                var fighter = (GameObject)PrefabUtility.InstantiatePrefab(fighterPrefab, scene);
                fighter.transform.SetPositionAndRotation(position, rotation);

                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
                report.AppendLine("[scene]      " + RingScenePath + " — Fighter instance rebuilt from the prefab");
            }
            finally
            {
                if (!alreadyLoaded) EditorSceneManager.CloseScene(scene, true);
            }
            report.AppendLine();
        }

        // ------------------------------------------------------------------ play test

        [MenuItem("GlassJaw/V0.1/Run Movement Smoke Test")]
        public static void RunSmokeTest()
        {
            if (EditorApplication.isPlaying)
            {
                Debug.LogWarning("[GlassJaw] Already in play mode.");
                return;
            }

            var active = SceneManager.GetActiveScene();
            if (active.path != RingScenePath)
            {
                if (active.isDirty)
                {
                    // Never force a modal "save changes?" prompt on the user's open scene.
                    var ring = EditorSceneManager.OpenScene(RingScenePath, OpenSceneMode.Additive);
                    SceneManager.SetActiveScene(ring);
                    Debug.Log("[GlassJaw] '" + active.name + "' has unsaved changes — loaded Ring additively instead.");
                }
                else
                {
                    EditorSceneManager.OpenScene(RingScenePath, OpenSceneMode.Single);
                }
            }

            SessionState.SetBool(MovementSmokeTest.SessionFlag, true);
            EditorApplication.EnterPlaymode();
        }

        // ------------------------------------------------------------------ plumbing

        static void Finish()
        {
            report.AppendLine(new string('=', 72));
            if (problems.Count == 0)
            {
                report.AppendLine("RESULT: PASS — movement slice assets built.");
            }
            else
            {
                report.AppendLine("RESULT: " + problems.Count + " PROBLEM(S)");
                foreach (var p in problems) report.AppendLine("  - " + p);
            }

            string text = report.ToString();
            var dir = Path.GetDirectoryName(Path.GetFullPath(ReportPath));
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(ReportPath, text);

            if (problems.Count == 0) Debug.Log("[GlassJaw] Movement slice build PASS\n" + text);
            else Debug.LogError("[GlassJaw] Movement slice build problems\n" + text);
        }

        // Touched to force a script recompile when a marker needs picking up. Stamp: 7
        [InitializeOnLoadMethod]
        static void RunOnceIfRequested()
        {
            if (File.Exists(BuildMarker))
            {
                EditorApplication.delayCall += () =>
                {
                    try { File.Delete(BuildMarker); } catch (Exception) { }
                    Build();
                };
            }
            else if (File.Exists(TestMarker))
            {
                EditorApplication.delayCall += () =>
                {
                    try { File.Delete(TestMarker); } catch (Exception) { }
                    RunSmokeTest();
                };
            }
        }
    }
}
