using System;
using System.IO;
using System.Linq;
using System.Text;
using GlassJaw;
using UnityEditor;
using UnityEngine;

namespace GlassJaw.EditorTools
{
    /// <summary>
    /// Reads back what the fist rig actually is, rather than what the build pass believed it
    /// built. Two questions it answers: where the arms are resting, and whether any frame of
    /// the boxing clip is a usable guard pose to rest them in.
    /// </summary>
    public static class V01FistRigDiagnostics
    {
        const string FighterPrefabPath = "Assets/Prefabs/Fighter/Fighter.prefab";
        const string GuardPoseFbx = "Assets/Animations/Boxing.fbx";
        const string ReportPath = "Logs/GlassJaw_FistRigDiagnostics.txt";
        const string Marker = ".glassjaw/diagnose-v01-fistrig";

        [MenuItem("GlassJaw/V0.1/Diagnose Fist Rig")]
        public static void Run()
        {
            var report = new StringBuilder();
            report.AppendLine("GlassJaw — fist rig diagnostics");
            report.AppendLine(new string('=', 72));
            report.AppendLine();

            var root = PrefabUtility.LoadPrefabContents(FighterPrefabPath);
            try
            {
                var animator = root.GetComponentInChildren<Animator>();
                if (animator == null || animator.avatar == null)
                {
                    report.AppendLine("No humanoid animator — nothing to measure.");
                    Write(report);
                    return;
                }

                report.AppendLine("[prefab] model root scale: " + root.transform.lossyScale.ToString("0.0000"));
                var hips = animator.GetBoneTransform(HumanBodyBones.Hips);
                var head = animator.GetBoneTransform(HumanBodyBones.Head);
                var chest = animator.GetBoneTransform(HumanBodyBones.Chest);
                report.AppendLine("         hips  y=" + Y(root, hips) +
                                  "   chest y=" + Y(root, chest) +
                                  "   head  y=" + Y(root, head));
                report.AppendLine();

                // ---- as-saved pose ------------------------------------------------
                report.AppendLine("[as saved in the prefab]");
                DumpArm(report, root, animator, true);
                DumpArm(report, root, animator, false);
                report.AppendLine();

                // ---- where the fist targets ended up -------------------------------
                report.AppendLine("[fist targets]");
                foreach (var rig in root.GetComponentsInChildren<FistRig>(true))
                {
                    var so = new SerializedObject(rig);
                    var target = so.FindProperty("targetPoint").objectReferenceValue as Transform;
                    var hand = so.FindProperty("hand").objectReferenceValue as Rigidbody;
                    if (target == null || hand == null) { report.AppendLine("  " + rig.name + ": UNWIRED"); continue; }

                    var handCol = hand.GetComponent<SphereCollider>();
                    Vector3 fist = handCol != null
                        ? hand.transform.TransformPoint(handCol.center)
                        : hand.transform.position;

                    report.AppendLine("  " + rig.name + ": target y=" + Y(root, target) +
                                      "  fist y=" + (fist.y - root.transform.position.y).ToString("0.000") +
                                      "  separation=" +
                                      Vector3.Distance(target.position, fist).ToString("0.0000") + " m");
                }
                report.AppendLine();
                report.AppendLine("  A separation near 0 means the target sits exactly on the resting fist,");
                report.AppendLine("  so activating a fist produces no offset and therefore no force.");
                report.AppendLine();

                // ---- is any frame of the clip a guard? ------------------------------
                report.AppendLine("[boxing clip — fist height per frame, sampled properly]");
                ScanClip(report, root, animator);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            Write(report);
        }

        static void DumpArm(StringBuilder report, GameObject root, Animator animator, bool left)
        {
            var upper = animator.GetBoneTransform(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
            var fore = animator.GetBoneTransform(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
            var hand = animator.GetBoneTransform(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
            if (upper == null || fore == null || hand == null) return;

            // Expressed in the fighter's own frame: +z is the way it faces, +x its left.
            Vector3 local = root.transform.InverseTransformPoint(hand.position);
            float elbowAngle = Vector3.Angle(upper.position - fore.position, hand.position - fore.position);

            report.AppendLine("  " + (left ? "left " : "right") + " hand: y=" + local.y.ToString("0.000") +
                              "  forward=" + local.z.ToString("0.000") +
                              "  side=" + local.x.ToString("0.000") +
                              "   elbow bend=" + elbowAngle.ToString("0") + " deg");
        }

        static void ScanClip(StringBuilder report, GameObject root, Animator animator)
        {
            var clip = AssetDatabase.LoadAllAssetsAtPath(GuardPoseFbx)
                .OfType<AnimationClip>()
                .FirstOrDefault(c => !c.name.StartsWith("__preview__"));

            if (clip == null) { report.AppendLine("  clip not found"); return; }

            var leftHand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
            var rightHand = animator.GetBoneTransform(HumanBodyBones.RightHand);
            var head = animator.GetBoneTransform(HumanBodyBones.Head);
            if (leftHand == null || rightHand == null || head == null) return;

            report.AppendLine("  clip '" + clip.name + "'  " + clip.length.ToString("0.00") + "s");

            // AnimationMode is the only sampling path that retargets a humanoid clip correctly
            // in the editor; a bare SampleAnimation call outside it silently produces a partial
            // pose, which is the most likely reason the baked "guard" came out at hip height.
            AnimationMode.StartAnimationMode();
            try
            {
                const int samples = 24;
                for (int i = 0; i < samples; i++)
                {
                    float t = clip.length * i / (samples - 1f);

                    AnimationMode.BeginSampling();
                    AnimationMode.SampleAnimationClip(animator.gameObject, clip, t);
                    AnimationMode.EndSampling();

                    Vector3 l = root.transform.InverseTransformPoint(leftHand.position);
                    Vector3 r = root.transform.InverseTransformPoint(rightHand.position);
                    float headY = root.transform.InverseTransformPoint(head.position).y;

                    report.AppendLine(string.Format(
                        "   t={0:0.00}s  L(y={1:0.000} fwd={2:0.000})  R(y={3:0.000} fwd={4:0.000})  headY={5:0.000}",
                        t, l.y, l.z, r.y, r.z, headY));
                }
            }
            finally
            {
                AnimationMode.StopAnimationMode();
            }

            report.AppendLine();
            report.AppendLine("  A real guard has both hands high (y close to headY) and slightly forward.");
        }

        static string Y(GameObject root, Transform t)
        {
            if (t == null) return "n/a";
            return (t.position.y - root.transform.position.y).ToString("0.000");
        }

        static void Write(StringBuilder report)
        {
            string text = report.ToString();
            var dir = Path.GetDirectoryName(Path.GetFullPath(ReportPath));
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(ReportPath, text);
            Debug.Log("[GlassJaw] Fist rig diagnostics\n" + text);
        }

        [InitializeOnLoadMethod]
        static void RunOnceIfRequested()
        {
            if (!File.Exists(Marker)) return;
            EditorApplication.delayCall += () =>
            {
                try { File.Delete(Marker); } catch (Exception) { }
                Run();
            };
        }
    }
}
