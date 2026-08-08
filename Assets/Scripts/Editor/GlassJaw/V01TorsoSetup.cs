using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using GlassJaw;
using UnityEditor;
using UnityEngine;

namespace GlassJaw.EditorTools
{
    /// <summary>
    /// V0.1 — gives the fighter a solid torso, so the arms cannot swing through their own body.
    ///
    /// The box is measured off the skeleton rather than authored: width from the fighter's own
    /// shoulder span, height from hips to neck, depth as a fraction of width. Re-import the
    /// model at a different scale, or swap the Mixamo character, and it still fits.
    ///
    /// The hard part is not making the arms stop — it is making them stop *without* breaking the
    /// guard. The guard pose has the forearms held right against the chest, so a torso sized by
    /// eye will very often be resting inside them at frame zero; the joint drives then spend the
    /// whole fight being shoved out of a pose they are trying to hold, which reads as jitter.
    /// So this pass measures the guard pose against the box it just built, shrinks the depth
    /// until the two are clear of each other, and reports what it had to do. Nothing here is
    /// trusted to be right by construction.
    ///
    /// Re-runnable and idempotent. V01FistRigSetup calls Ensure() at the end of its own build,
    /// so rebuilding the rig cannot leave the fighter hollow again.
    /// </summary>
    public static class V01TorsoSetup
    {
        const string FighterPrefabPath = "Assets/Prefabs/Fighter/Fighter.prefab";
        const string BodyTuningPath = "Assets/ScriptableObjects/BodyTuning.asset";
        const string ReportPath = "Logs/GlassJaw_TorsoSetup.txt";
        const string TorsoObjectName = "Torso";

        const string BuildMarker = ".glassjaw/build-v01-torso";

        // How far the depth may be cut back while trying to clear the guard pose, and in what
        // steps. Floored rather than unbounded: a torso thinned to nothing would "pass" this
        // check by no longer being a torso, which is not a fix.
        const float MinDepthFraction = 0.45f;
        const float ShrinkStep = 0.94f;

        // How far the guard pose is allowed to sit inside the torso before this pass calls it a
        // fit problem. Not zero on purpose: a real guard rests the forearms against the ribs,
        // and a torso the arms are never allowed to touch is a torso they float around. What
        // has to be avoided is the arm starting *buried*, where the solver pushes it out hard
        // enough to fight the joint drives holding the guard.
        const float MaxGuardPenetration = 0.012f;

        [MenuItem("GlassJaw/V0.1/Build Torso")]
        public static void Build()
        {
            var report = new StringBuilder();
            report.AppendLine("GlassJaw — V0.1: solid torso — build");
            report.AppendLine("Unity " + Application.unityVersion);
            report.AppendLine(new string('=', 72));
            report.AppendLine();

            var problems = new List<string>();

            if (!File.Exists(FighterPrefabPath))
            {
                Report(report, new[] { "Fighter prefab not found: " + FighterPrefabPath });
                return;
            }

            var root = PrefabUtility.LoadPrefabContents(FighterPrefabPath);
            try
            {
                if (Ensure(root, report, problems) != null)
                    PrefabUtility.SaveAsPrefabAsset(root, FighterPrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            V01FistRigSetup.RefreshFighterInRingScene(report);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Report(report, problems);
        }

        /// <summary>
        /// Builds (or rebuilds) the torso collider on an already-open prefab-contents root.
        /// Safe to call from inside another pass.
        /// </summary>
        public static BoxCollider Ensure(GameObject root, StringBuilder report, List<string> problems)
        {
            var animator = root.GetComponentInChildren<Animator>();
            if (animator == null || animator.avatar == null || !animator.avatar.isHuman)
            {
                problems.Add("Fighter prefab has no humanoid Animator to measure a torso from.");
                return null;
            }

            var tuning = AssetDatabase.LoadAssetAtPath<BodyTuning>(BodyTuningPath);
            if (tuning == null)
            {
                problems.Add("BodyTuning not found: " + BodyTuningPath);
                return null;
            }

            var chest = V01FistRigSetup.FindBone(animator, HumanBodyBones.Chest)
                     ?? V01FistRigSetup.FindBone(animator, HumanBodyBones.Spine);
            var hips = V01FistRigSetup.FindBone(animator, HumanBodyBones.Hips);
            var neck = V01FistRigSetup.FindBone(animator, HumanBodyBones.Neck)
                    ?? V01FistRigSetup.FindBone(animator, HumanBodyBones.Head);
            var leftArm = V01FistRigSetup.FindBone(animator, HumanBodyBones.LeftUpperArm);
            var rightArm = V01FistRigSetup.FindBone(animator, HumanBodyBones.RightUpperArm);

            if (chest == null || hips == null || neck == null || leftArm == null || rightArm == null)
            {
                problems.Add("Torso needs chest, hips, neck and both upper-arm bones; the rig is " +
                             "missing at least one of them.");
                return null;
            }

            // A previous run's torso, removed before measuring so re-running cannot stack boxes
            // or measure the guard against last time's geometry.
            foreach (var old in root.GetComponentsInChildren<Transform>(true)
                                    .Where(t => t.name == TorsoObjectName).ToList())
                UnityEngine.Object.DestroyImmediate(old.gameObject);

            float shoulderSpan = Vector3.Distance(leftArm.position, rightArm.position);
            float hipsToNeck = Vector3.Distance(hips.position, neck.position);

            float width = shoulderSpan * tuning.torsoWidth;
            float height = hipsToNeck * tuning.torsoHeight;
            float depth = width * tuning.torsoDepth;

            report.AppendLine("[measured]   shoulder span " + shoulderSpan.ToString("0.000") +
                              " m, hips->neck " + hipsToNeck.ToString("0.000") + " m");

            // Centred between hips and neck, then carried by the chest. Parented to the chest
            // rather than the root so it travels with the torso the arms are attached to —
            // which is what V0.2's ragdoll will be moving independently of the fighter's feet.
            var torsoGo = new GameObject(TorsoObjectName);
            torsoGo.transform.SetParent(chest, false);
            torsoGo.transform.position = Vector3.Lerp(hips.position, neck.position, 0.5f);

            // The fighter's own axes, not the chest bone's: Mixamo bakes arbitrary orientations
            // into the skeleton, and a box aligned to those would sit across the body at an
            // angle. X is the fighter's right, Y up, Z the way it faces.
            torsoGo.transform.rotation = root.transform.rotation;

            var box = torsoGo.AddComponent<BoxCollider>();
            SetWorldSize(box, width, height, depth);

            // ---- does the guard pose fit outside it? ---------------------------------------
            var armColliders = CollectArmColliders(root);
            report.AppendLine("[guard]      checking " + armColliders.Count +
                              " arm collider(s) against the box in the baked guard pose");

            if (armColliders.Count == 0)
                problems.Add("No forearm/fist colliders found, so the guard pose was never " +
                             "actually checked against the torso. Run GlassJaw/V0.1/Build Fist " +
                             "Rig first.");

            // The fit check runs on a prefab-contents root, which lives in a preview scene the
            // physics engine is not simulating. ComputePenetration is documented as a stateless
            // query, but if it ever stopped answering here the loop below would quietly report
            // a perfect fit every time and never shrink anything — a check that cannot fail is
            // worse than no check. So: prove the query works by asking it something whose answer
            // is not in doubt. A box fully overlaps itself.
            Vector3 selfDirection;
            float selfDepth;
            bool queryWorks = Physics.ComputePenetration(
                box, box.transform.position, box.transform.rotation,
                box, box.transform.position, box.transform.rotation,
                out selfDirection, out selfDepth);

            if (!queryWorks)
                problems.Add("Physics.ComputePenetration is not answering on the prefab preview " +
                             "scene, so the guard-pose fit check below is meaningless. Treat the " +
                             "torso size as unverified and check the guard by eye in play mode.");

            int shrinks = 0;
            float overlap;
            string worst;
            while (Penetrates(box, armColliders, out overlap, out worst))
            {
                float next = depth * ShrinkStep;
                if (next < width * MinDepthFraction)
                {
                    problems.Add("The guard pose still rests " + overlap.ToString("0.000") +
                                 " m inside the torso (" + worst + ") at the minimum depth this " +
                                 "pass will go to. Lower BodyTuning.torsoWidth, or re-bake the " +
                                 "guard with the fists further off the chest — do not just " +
                                 "shrink the torso further, or the arms will pass through it.");
                    break;
                }

                depth = next;
                shrinks++;
                SetWorldSize(box, width, height, depth);
            }

            if (shrinks > 0)
                report.AppendLine("[fit]        depth pulled in " + shrinks + " step(s) to " +
                                  depth.ToString("0.000") + " m (" +
                                  (depth / width).ToString("0.00") + " of width) to clear the guard");
            else
                report.AppendLine("[fit]        guard pose already clear of the torso as measured");

            report.AppendLine("[box]        " + width.ToString("0.000") + " w x " +
                              height.ToString("0.000") + " h x " + depth.ToString("0.000") +
                              " d (metres, world scale)");

            // ---- the runtime component --------------------------------------------------
            var torso = root.GetComponent<FighterTorso>();
            if (torso == null) torso = root.AddComponent<FighterTorso>();

            var capsule = root.GetComponent<CharacterController>();
            if (capsule == null)
                problems.Add("No CharacterController on the fighter root — nothing to exclude " +
                             "the torso from, so the movement capsule will collide with it.");

            var so = new SerializedObject(torso);
            so.FindProperty("torso").objectReferenceValue = box;
            so.FindProperty("capsule").objectReferenceValue = capsule;
            so.FindProperty("tuning").objectReferenceValue = tuning;
            so.ApplyModifiedPropertiesWithoutUndo();

            report.AppendLine("[runtime]    FighterTorso wired (ignores the movement capsule, " +
                              "applies friction " + tuning.torsoFriction.ToString("0.00") +
                              " / bounce " + tuning.torsoBounciness.ToString("0.00") + ")");
            report.AppendLine();

            return box;
        }

        /// <summary>
        /// Sets a BoxCollider's size in metres, undoing whatever scale the skeleton carries.
        /// Mixamo rigs are routinely imported at 0.01, and a box authored in local units on one
        /// would be a hundred times the intended size.
        /// </summary>
        static void SetWorldSize(BoxCollider box, float width, float height, float depth)
        {
            Vector3 scale = box.transform.lossyScale;
            box.center = Vector3.zero;
            box.size = new Vector3(
                width / Mathf.Max(1e-4f, Mathf.Abs(scale.x)),
                height / Mathf.Max(1e-4f, Mathf.Abs(scale.y)),
                depth / Mathf.Max(1e-4f, Mathf.Abs(scale.z)));
        }

        /// <summary>
        /// The colliders that actually have to clear the torso: forearms and fists. Upper arms
        /// are excluded because they are jointed to the chest with enableCollision off — they
        /// are supposed to be inside the shoulder, and testing them would shrink the box to
        /// nothing chasing an overlap that never generates a contact.
        /// </summary>
        static List<Collider> CollectArmColliders(GameObject root)
        {
            var found = new List<Collider>();
            foreach (var rig in root.GetComponentsInChildren<FistRig>(true))
            {
                var so = new SerializedObject(rig);
                foreach (var field in new[] { "forearm", "hand" })
                {
                    var body = so.FindProperty(field).objectReferenceValue as Rigidbody;
                    if (body == null) continue;
                    found.AddRange(body.GetComponents<Collider>());
                }
            }
            return found;
        }

        /// <summary>
        /// True while any guard-pose arm collider is inside the torso. Uses the same penetration
        /// query the solver does, so "clear" here means clear to PhysX, not clear to the eye.
        /// </summary>
        static bool Penetrates(BoxCollider box, List<Collider> arms, out float worstDepth,
                               out string worstName)
        {
            worstDepth = 0f;
            worstName = null;

            foreach (var arm in arms)
            {
                if (arm == null) continue;

                Vector3 direction;
                float distance;
                bool hit = Physics.ComputePenetration(
                    box, box.transform.position, box.transform.rotation,
                    arm, arm.transform.position, arm.transform.rotation,
                    out direction, out distance);

                if (!hit && distance <= 0f) continue;
                if (distance <= worstDepth) continue;

                worstDepth = distance;
                worstName = arm.transform.name;
            }

            return worstDepth > MaxGuardPenetration;
        }

        // ------------------------------------------------------------------ plumbing

        static void Report(StringBuilder report, IEnumerable<string> problems)
        {
            var list = problems.ToList();

            report.AppendLine(new string('=', 72));
            report.AppendLine("Playtest for this pass:");
            report.AppendLine("  - Hold a fist button and drag the mouse hard across your body.");
            report.AppendLine("    The arm should stop against the chest and slide along it,");
            report.AppendLine("    not disappear into it and come out the far side.");
            report.AppendLine("  - Let both arms hang in guard and sway with A/D. They should");
            report.AppendLine("    rest against the body, not sink into it as the body moves.");
            report.AppendLine("  - Watch the guard at rest for a few seconds. If the arms buzz or");
            report.AppendLine("    creep outward, the box is resting inside them — drop");
            report.AppendLine("    BodyTuning.torsoDepth and re-run this pass.");
            report.AppendLine("  - Select Fighter > (chest bone) > Torso to see the box in the");
            report.AppendLine("    scene view; the size is live-editable there for a quick feel");
            report.AppendLine("    check, but re-running this pass re-measures it from scratch.");
            report.AppendLine(new string('=', 72));

            if (list.Count == 0) report.AppendLine("RESULT: PASS — torso is solid.");
            else
            {
                report.AppendLine("RESULT: " + list.Count + " PROBLEM(S)");
                foreach (var p in list) report.AppendLine("  - " + p);
            }

            string text = report.ToString();
            var dir = Path.GetDirectoryName(Path.GetFullPath(ReportPath));
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(ReportPath, text);

            if (list.Count == 0) Debug.Log("[GlassJaw] Torso build PASS\n" + text);
            else Debug.LogError("[GlassJaw] Torso build problems\n" + text);
        }

        // Touched to force a script recompile when a marker needs picking up. Stamp: 1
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
