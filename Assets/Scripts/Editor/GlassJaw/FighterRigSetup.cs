using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace GlassJaw.EditorTools
{
    /// <summary>
    /// V0.1 slice 1 — "Import Mixamo rig with Humanoid rig type; confirm bone mapping is correct."
    ///
    /// Sets every fighter rig FBX to Humanoid, retargets the animation FBXs onto the
    /// fighter's avatar (Copy From Other Avatar), then dumps the resulting humanoid
    /// bone mapping so it can actually be verified rather than assumed.
    ///
    /// Re-runnable and non-destructive: it only writes importer settings that are
    /// already wrong, and it never touches meshes, materials or prefabs.
    /// </summary>
    public static class FighterRigSetup
    {
        // The rig the player/AI fighter prefab is built on. Also the avatar source that
        // every animation clip retargets through.
        const string FighterRigPath = "Assets/Gang members - characters pack/Models/Man_1.fbx";

        // Other rigs from the same pack — same skeleton, kept Humanoid so they stay
        // usable as opponent variants later without a second retarget pass.
        static readonly string[] AdditionalRigPaths =
        {
            "Assets/Gang members - characters pack/Models/Man_2.fbx",
            "Assets/Gang members - characters pack/Models/Man_3.fbx",
        };

        static readonly string[] AnimationPaths =
        {
            "Assets/Animations/Boxing.fbx",
            "Assets/Animations/Walking.fbx",
        };

        const string ReportPath = "Logs/GlassJaw_RigReport.txt";
        const string RunOnceMarker = ".glassjaw/run-rig-setup";

        [MenuItem("GlassJaw/V0.1/Setup and Validate Fighter Rig")]
        public static void Run()
        {
            var report = new StringBuilder();
            var problems = new List<string>();

            report.AppendLine("GlassJaw — V0.1 slice 1: Humanoid rig import + bone mapping check");
            report.AppendLine("Unity " + Application.unityVersion);
            report.AppendLine(new string('=', 72));
            report.AppendLine();

            // ---- 1. Fighter rigs must be Humanoid -------------------------------
            report.AppendLine("[1] Character rigs — rig type");
            var allRigs = new List<string> { FighterRigPath };
            allRigs.AddRange(AdditionalRigPaths);

            foreach (var path in allRigs)
            {
                var importer = AssetImporter.GetAtPath(path) as ModelImporter;
                if (importer == null)
                {
                    problems.Add("Model importer not found: " + path);
                    report.AppendLine("  MISSING  " + path);
                    continue;
                }

                if (importer.animationType != ModelImporterAnimationType.Human)
                {
                    importer.animationType = ModelImporterAnimationType.Human;
                    importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                    importer.SaveAndReimport();
                    report.AppendLine("  CHANGED  " + path + "  ->  Humanoid (create from this model)");
                }
                else
                {
                    report.AppendLine("  OK       " + path + "  Humanoid, avatarSetup=" + importer.avatarSetup);
                }
            }
            report.AppendLine();

            var fighterAvatar = LoadAvatar(FighterRigPath);
            if (fighterAvatar == null)
            {
                problems.Add("No Avatar generated for the fighter rig: " + FighterRigPath);
                Finish(report, problems);
                return;
            }

            // ---- 2. Animation FBXs import as Humanoid in their own right ---------
            // NOT "Copy From Other Avatar": that requires the animation FBX's transform
            // paths to match the fighter rig's exactly, and they don't — the character
            // pack's models sit under an extra root node that the Mixamo animation
            // exports don't have, which produces "Invalid copied Avatar Rig
            // Configuration" and silently drops the clip. Each animation FBX builds its
            // own humanoid avatar from its own skeleton instead; humanoid retargeting is
            // what carries the motion onto the fighter's avatar at runtime.
            report.AppendLine("[2] Animation clips — Humanoid rig type (own avatar, retargeted at runtime)");
            foreach (var path in AnimationPaths)
            {
                var importer = AssetImporter.GetAtPath(path) as ModelImporter;
                if (importer == null)
                {
                    problems.Add("Model importer not found: " + path);
                    report.AppendLine("  MISSING  " + path);
                    continue;
                }

                bool alreadyCorrect =
                    importer.animationType == ModelImporterAnimationType.Human &&
                    importer.avatarSetup == ModelImporterAvatarSetup.CreateFromThisModel &&
                    importer.sourceAvatar == null;

                if (!alreadyCorrect)
                {
                    importer.animationType = ModelImporterAnimationType.Human;
                    importer.sourceAvatar = null;
                    importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                    importer.SaveAndReimport();
                    report.AppendLine("  CHANGED  " + path + "  ->  Humanoid (create from this model)");
                }
                else
                {
                    report.AppendLine("  OK       " + path + "  Humanoid (create from this model)");
                }

                var clipAvatar = LoadAvatar(path);
                if (clipAvatar == null || !clipAvatar.isValid || !clipAvatar.isHuman)
                {
                    problems.Add("Animation FBX did not produce a valid humanoid avatar: " + path);
                    report.AppendLine("             avatar: INVALID");
                }
                else
                {
                    var missing = MissingRequiredBones(clipAvatar);
                    report.AppendLine("             avatar: valid humanoid, missing required bones: " +
                        (missing.Count == 0 ? "none" : string.Join(", ", missing.ToArray())));
                    if (missing.Count > 0)
                        problems.Add("Animation rig missing required bones (" + path + "): " +
                            string.Join(", ", missing.ToArray()));
                }

                foreach (var take in importer.importedTakeInfos)
                {
                    report.AppendLine(string.Format(
                        "             take '{0}'  {1:0.00}s @ {2:0.#}fps",
                        take.name, take.bakeStopTime - take.bakeStartTime, take.sampleRate));
                }

                var clips = AssetDatabase.LoadAllAssetsAtPath(path)
                    .OfType<AnimationClip>()
                    .Where(c => !c.name.StartsWith("__preview__"))
                    .ToArray();

                if (clips.Length == 0)
                    problems.Add("No AnimationClip sub-asset found in " + path);

                foreach (var clip in clips)
                {
                    string state = clip.isHumanMotion ? "human motion" : "NOT human motion";
                    report.AppendLine(string.Format(
                        "             clip '{0}'  {1:0.00}s @ {2:0.#}fps  — {3}",
                        clip.name, clip.length, clip.frameRate, state));
                    if (!clip.isHumanMotion)
                        problems.Add("Clip is not retargeting as human motion: " + path + " :: " + clip.name);
                }
            }
            report.AppendLine();

            // ---- 3. Bone mapping ------------------------------------------------
            report.AppendLine("[3] Humanoid bone mapping — " + FighterRigPath);
            report.AppendLine("  Avatar.isValid = " + fighterAvatar.isValid + ", Avatar.isHuman = " + fighterAvatar.isHuman);
            if (!fighterAvatar.isValid) problems.Add("Fighter avatar is not valid.");
            if (!fighterAvatar.isHuman) problems.Add("Fighter avatar is not configured as human.");
            report.AppendLine();

            var mapping = BuildMapping(fighterAvatar);

            var missingRequired = new List<string>();
            var unmappedOptional = new List<string>();

            for (int i = 0; i < HumanTrait.BoneCount; i++)
            {
                string humanName = HumanTrait.BoneName[i];
                bool required = HumanTrait.RequiredBone(i);
                string mapped;
                bool has = mapping.TryGetValue(humanName, out mapped);

                if (has)
                {
                    report.AppendLine(string.Format("  {0,-24} {1,-10} -> {2}",
                        humanName, required ? "[required]" : "[optional]", mapped));
                }
                else if (required)
                {
                    missingRequired.Add(humanName);
                    report.AppendLine(string.Format("  {0,-24} {1,-10} -> *** UNMAPPED ***", humanName, "[required]"));
                }
                else
                {
                    unmappedOptional.Add(humanName);
                }
            }

            report.AppendLine();
            report.AppendLine("  Mapped bones:            " + mapping.Count + " / " + HumanTrait.BoneCount);
            report.AppendLine("  Missing REQUIRED bones:  " +
                (missingRequired.Count == 0 ? "none" : string.Join(", ", missingRequired.ToArray())));
            report.AppendLine("  Unmapped optional bones: " +
                (unmappedOptional.Count == 0 ? "none" : string.Join(", ", unmappedOptional.ToArray())));

            if (missingRequired.Count > 0)
                problems.Add("Required humanoid bones unmapped: " + string.Join(", ", missingRequired.ToArray()));

            // Bones the fist rig (V0.1) and active ragdoll (V0.2) specifically need.
            report.AppendLine();
            report.AppendLine("[4] Bones required by the V0.1 fist rig / V0.2 ragdoll");
            string[] critical =
            {
                "Hips", "Spine", "Chest", "Neck", "Head",
                "LeftUpperArm", "LeftLowerArm", "LeftHand",
                "RightUpperArm", "RightLowerArm", "RightHand",
                "LeftUpperLeg", "LeftLowerLeg", "LeftFoot",
                "RightUpperLeg", "RightLowerLeg", "RightFoot",
            };
            foreach (var humanName in critical)
            {
                string mapped;
                bool has = mapping.TryGetValue(humanName, out mapped);
                report.AppendLine(string.Format("  {0,-16} {1}", humanName, has ? "-> " + mapped : "*** UNMAPPED ***"));
                if (!has) problems.Add("Bone needed by the fist/ragdoll rig is unmapped: " + humanName);
            }

            Finish(report, problems);
        }

        static Avatar LoadAvatar(string assetPath)
        {
            return AssetDatabase.LoadAllAssetsAtPath(assetPath).OfType<Avatar>().FirstOrDefault();
        }

        static Dictionary<string, string> BuildMapping(Avatar avatar)
        {
            var mapping = new Dictionary<string, string>();
            foreach (var hb in avatar.humanDescription.human)
            {
                if (!string.IsNullOrEmpty(hb.humanName) && !string.IsNullOrEmpty(hb.boneName))
                    mapping[hb.humanName] = hb.boneName;
            }
            return mapping;
        }

        static List<string> MissingRequiredBones(Avatar avatar)
        {
            var mapping = BuildMapping(avatar);
            var missing = new List<string>();
            for (int i = 0; i < HumanTrait.BoneCount; i++)
            {
                if (HumanTrait.RequiredBone(i) && !mapping.ContainsKey(HumanTrait.BoneName[i]))
                    missing.Add(HumanTrait.BoneName[i]);
            }
            return missing;
        }

        static void Finish(StringBuilder report, List<string> problems)
        {
            report.AppendLine();
            report.AppendLine(new string('=', 72));
            if (problems.Count == 0)
            {
                report.AppendLine("RESULT: PASS — rig imports as Humanoid and every required bone is mapped.");
            }
            else
            {
                report.AppendLine("RESULT: " + problems.Count + " PROBLEM(S)");
                foreach (var p in problems) report.AppendLine("  - " + p);
            }

            string full = report.ToString();
            var dir = Path.GetDirectoryName(Path.GetFullPath(ReportPath));
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(ReportPath, full);

            if (problems.Count == 0) Debug.Log("[GlassJaw] Rig setup PASS. Report: " + ReportPath + "\n" + full);
            else Debug.LogError("[GlassJaw] Rig setup found problems. Report: " + ReportPath + "\n" + full);
        }

        // One-shot auto-run: drop the marker file, next domain reload runs the pass once.
        [InitializeOnLoadMethod]
        static void RunOnceIfRequested()
        {
            if (!File.Exists(RunOnceMarker)) return;
            EditorApplication.delayCall += () =>
            {
                try { File.Delete(RunOnceMarker); } catch (Exception) { /* best effort */ }
                Run();
            };
        }
    }
}
