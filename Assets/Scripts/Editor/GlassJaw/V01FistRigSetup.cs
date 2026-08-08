using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using GlassJaw;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GlassJaw.EditorTools
{
    /// <summary>
    /// V0.1 slice 3 — "Physics-driven fist rig built on the actual hand/forearm bones."
    ///
    /// Adds Rigidbodies, colliders and ConfigurableJoints to the Mixamo skeleton's own
    /// shoulder/elbow/wrist bones, hangs a physics target off the chest for each fist, and
    /// masks both arms out of the locomotion Animator so physics — not the clip — owns them.
    ///
    /// Runs against the existing Fighter prefab rather than rebuilding it, so it composes with
    /// slice 2 instead of duplicating it. Re-runnable: it strips its own previous output first.
    /// Note the ordering — "Build Movement Slice" rebuilds the prefab from scratch and will
    /// drop the fist rig, so re-run this pass after ever running that one.
    /// </summary>
    public static class V01FistRigSetup
    {
        const string FighterPrefabPath = "Assets/Prefabs/Fighter/Fighter.prefab";
        const string RingScenePath = "Assets/Scenes/Ring.unity";
        const string TuningPath = "Assets/ScriptableObjects/PunchTuning.asset";
        const string ControllerPath = "Assets/Animations/FighterLocomotion.controller";
        const string MaskPath = "Assets/Animations/FighterArmsPhysics.mask";
        const string GuardPoseFbx = "Assets/Animations/Boxing.fbx";

        const string ReportPath = "Logs/GlassJaw_FistRigSetup.txt";
        const string BuildMarker = ".glassjaw/build-v01-fistrig";
        const string TestMarker = ".glassjaw/test-v01-fistrig";

        const string LeftTargetName = "FistTarget_L";
        const string RightTargetName = "FistTarget_R";

        static StringBuilder report;
        static List<string> problems;

        [MenuItem("GlassJaw/V0.1/Build Fist Rig")]
        public static void Build()
        {
            report = new StringBuilder();
            problems = new List<string>();

            report.AppendLine("GlassJaw — V0.1 slice 3: physics-driven fist rig — build");
            report.AppendLine("Unity " + Application.unityVersion);
            report.AppendLine(new string('=', 72));
            report.AppendLine();

            var tuning = LoadOrCreateTuning();
            var mask = BuildArmMask();
            ApplyMaskToController(mask);

            if (!File.Exists(FighterPrefabPath))
            {
                problems.Add("Fighter prefab not found: " + FighterPrefabPath +
                             " — run GlassJaw/V0.1/Build Movement Slice first.");
                Finish();
                return;
            }

            var root = PrefabUtility.LoadPrefabContents(FighterPrefabPath);
            try
            {
                BuildRigOnPrefab(root, tuning);
                PrefabUtility.SaveAsPrefabAsset(root, FighterPrefabPath);
                report.AppendLine("[prefab]     saved " + FighterPrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
            report.AppendLine();

            RefreshFighterInRingScene();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Finish();
        }

        // ------------------------------------------------------------------ tuning

        static PunchTuning LoadOrCreateTuning()
        {
            var tuning = AssetDatabase.LoadAssetAtPath<PunchTuning>(TuningPath);
            if (tuning == null)
            {
                tuning = ScriptableObject.CreateInstance<PunchTuning>();
                AssetDatabase.CreateAsset(tuning, TuningPath);
                report.AppendLine("[tuning]     created " + TuningPath);
            }
            else
            {
                report.AppendLine("[tuning]     kept existing " + TuningPath + " (values not overwritten)");
            }

            report.AppendLine("             shoulder " + tuning.shoulderSpring + "/" + tuning.shoulderDamper +
                              "  elbow " + tuning.elbowSpring + "/" + tuning.elbowDamper +
                              "  fist-follow " + tuning.fistFollowSpring + "/" + tuning.fistFollowDamper);
            report.AppendLine();
            return tuning;
        }

        // ------------------------------------------------------------------ animator mask

        /// <summary>
        /// The arms have to stop being animated before they can be simulated: a clip writing the
        /// bone transforms every Update teleports the arm rigidbodies and destroys the
        /// simulation. Fingers stay animated — they carry no physics and keep the fist closed.
        ///
        /// This mask is NOT sufficient on its own. A mask on the controller's *base* layer does
        /// not stop a humanoid Animator writing the masked bones — measured overwriting the arm
        /// by ~6.5 degrees a frame, which pinned the arms in the animated pose and left every
        /// joint drive reporting zero torque. FistRig reclaims the bones in LateUpdate; that is
        /// what actually keeps physics authoritative. The mask stays because it costs nothing.
        /// </summary>
        static AvatarMask BuildArmMask()
        {
            var mask = AssetDatabase.LoadAssetAtPath<AvatarMask>(MaskPath);
            if (mask == null)
            {
                mask = new AvatarMask();
                AssetDatabase.CreateAsset(mask, MaskPath);
                report.AppendLine("[mask]       created " + MaskPath);
            }

            foreach (AvatarMaskBodyPart part in Enum.GetValues(typeof(AvatarMaskBodyPart)))
            {
                if (part == AvatarMaskBodyPart.LastBodyPart) continue;
                bool physicsDriven =
                    part == AvatarMaskBodyPart.LeftArm || part == AvatarMaskBodyPart.RightArm ||
                    part == AvatarMaskBodyPart.LeftHandIK || part == AvatarMaskBodyPart.RightHandIK;
                mask.SetHumanoidBodyPartActive(part, !physicsDriven);
            }

            EditorUtility.SetDirty(mask);
            report.AppendLine("[mask]       arms + hand IK masked off, everything else animated");
            report.AppendLine();
            return mask;
        }

        static void ApplyMaskToController(AvatarMask mask)
        {
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            if (controller == null)
            {
                problems.Add("Animator controller not found: " + ControllerPath);
                return;
            }

            // controller.layers hands back a copy — mutating it in place does nothing.
            var layers = controller.layers;
            layers[0].avatarMask = mask;
            controller.layers = layers;

            EditorUtility.SetDirty(controller);
            report.AppendLine("[animator]   '" + layers[0].name + "' layer mask -> " + mask.name);
            report.AppendLine();
        }

        // ------------------------------------------------------------------ the rig

        static void BuildRigOnPrefab(GameObject root, PunchTuning tuning)
        {
            var animator = root.GetComponentInChildren<Animator>();
            if (animator == null || animator.avatar == null || !animator.avatar.isHuman)
            {
                problems.Add("Fighter prefab has no humanoid Animator to read bones from.");
                return;
            }

            var chest = Bone(animator, HumanBodyBones.Chest) ?? Bone(animator, HumanBodyBones.Spine);
            var bones = new Dictionary<HumanBodyBones, Transform>();
            foreach (var b in new[]
            {
                HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand,
                HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand,
            })
            {
                var t = Bone(animator, b);
                if (t == null) problems.Add("Bone not found on the rig: " + b);
                else bones[b] = t;
            }

            if (chest == null || bones.Count < 6) return;

            report.AppendLine("[bones]      chest=" + chest.name +
                              "  L=" + bones[HumanBodyBones.LeftUpperArm].name + "/" +
                              bones[HumanBodyBones.LeftLowerArm].name + "/" +
                              bones[HumanBodyBones.LeftHand].name +
                              "  R=" + bones[HumanBodyBones.RightUpperArm].name + "/" +
                              bones[HumanBodyBones.RightLowerArm].name + "/" +
                              bones[HumanBodyBones.RightHand].name);

            StripPreviousRig(root, chest, bones.Values);
            BakeGuardPose(root, animator, bones.Values);

            // Everything upstream of the shoulder is still kinematic in V0.1 — the active
            // ragdoll body arrives in V0.2. The chest is the immovable thing the arms hang off
            // until then, and it is exactly the joint V0.2d has to reconcile the two systems at.
            var chestAnchor = chest.gameObject.AddComponent<Rigidbody>();
            chestAnchor.isKinematic = true;
            chestAnchor.useGravity = false;
            chestAnchor.mass = 30f;
            report.AppendLine("[anchor]     kinematic Rigidbody on " + chest.name +
                              " (V0.2 replaces this with the active ragdoll torso)");
            report.AppendLine();

            var characterCollider = root.GetComponent<CharacterController>();
            var ignored = characterCollider != null
                ? new Collider[] { characterCollider }
                : new Collider[0];
            if (characterCollider == null)
                problems.Add("No CharacterController found to exclude from arm collisions.");

            var left = BuildArm(root, chest, chestAnchor, tuning, ignored, "left",
                                bones[HumanBodyBones.LeftUpperArm],
                                bones[HumanBodyBones.LeftLowerArm],
                                bones[HumanBodyBones.LeftHand],
                                Bone(animator, HumanBodyBones.LeftMiddleProximal), LeftTargetName);

            var right = BuildArm(root, chest, chestAnchor, tuning, ignored, "right",
                                 bones[HumanBodyBones.RightUpperArm],
                                 bones[HumanBodyBones.RightLowerArm],
                                 bones[HumanBodyBones.RightHand],
                                 Bone(animator, HumanBodyBones.RightMiddleProximal), RightTargetName);

            // Slice 5's wiring, done here as well as in its own pass: this method destroys and
            // rebuilds both FistRigs, so a rebuild would otherwise silently un-carry the arms.
            V01BodyMomentumSetup.Ensure(root, report, problems);

            // Likewise the torso, and it has to come after the arms rather than before: the fit
            // check measures the box against the guard-pose forearm and fist colliders, which
            // only exist once BuildArm has run.
            V01TorsoSetup.Ensure(root, report, problems);

            var controller = root.GetComponent<FistController>();
            if (controller == null) controller = root.AddComponent<FistController>();
            var cso = new SerializedObject(controller);
            cso.FindProperty("leftFist").objectReferenceValue = left;
            cso.FindProperty("rightFist").objectReferenceValue = right;
            cso.ApplyModifiedPropertiesWithoutUndo();
            report.AppendLine("[input]      FistController wired: LMB -> left rig, RMB -> right rig");
        }

        /// <summary>Bone lookup for the other V0.1 passes — same fallback behaviour as Bone.</summary>
        internal static Transform FindBone(Animator animator, HumanBodyBones bone)
        {
            return Bone(animator, bone);
        }

        static Transform Bone(Animator animator, HumanBodyBones bone)
        {
            var t = animator.GetBoneTransform(bone);
            if (t != null) return t;

            // GetBoneTransform can come back null on a prefab-contents instance whose Animator
            // was never initialised; fall back to the avatar's own humanName -> boneName table.
            var human = animator.avatar.humanDescription.human
                .FirstOrDefault(h => h.humanName == HumanTrait.BoneName[(int)bone]);
            if (string.IsNullOrEmpty(human.boneName)) return null;

            return animator.GetComponentsInChildren<Transform>(true)
                .FirstOrDefault(x => x.name == human.boneName);
        }

        /// <summary>Removes what a previous run of this pass added, so re-running is clean.</summary>
        static void StripPreviousRig(GameObject root, Transform chest, IEnumerable<Transform> armBones)
        {
            foreach (var rig in root.GetComponentsInChildren<FistRig>(true))
                UnityEngine.Object.DestroyImmediate(rig);

            foreach (var name in new[] { LeftTargetName, RightTargetName })
            {
                var existing = root.GetComponentsInChildren<Transform>(true)
                    .FirstOrDefault(t => t.name == name);
                if (existing != null) UnityEngine.Object.DestroyImmediate(existing.gameObject);
            }

            var touched = new List<Transform>(armBones) { chest };
            foreach (var bone in touched)
            {
                // Joints first: Unity refuses to remove a Rigidbody a joint still depends on.
                foreach (var joint in bone.GetComponents<Joint>())
                    UnityEngine.Object.DestroyImmediate(joint);
                foreach (var col in bone.GetComponents<Collider>())
                    UnityEngine.Object.DestroyImmediate(col);
                var rb = bone.GetComponent<Rigidbody>();
                if (rb != null) UnityEngine.Object.DestroyImmediate(rb);
            }
        }

        /// <summary>
        /// Poses the arms into the boxing guard and leaves them there in the saved prefab.
        /// Once masked out of the Animator nothing else ever poses these bones, so the pose
        /// stored here is the rest pose FistRig reads at Awake and drives back toward.
        /// </summary>
        static void BakeGuardPose(GameObject root, Animator animator, IEnumerable<Transform> armBones)
        {
            var clip = AssetDatabase.LoadAllAssetsAtPath(GuardPoseFbx)
                .OfType<AnimationClip>()
                .FirstOrDefault(c => !c.name.StartsWith("__preview__"));

            if (clip == null)
            {
                problems.Add("Guard pose clip not found in " + GuardPoseFbx +
                             " — arms will rest in the FBX bind pose, not a guard.");
                return;
            }

            clip.SampleAnimation(animator.gameObject, 0f);

            // Check the pose that came out, not how far it travelled to get there: on a re-run
            // the prefab is already posed in guard, so a zero delta is success, not failure.
            var chest = Bone(animator, HumanBodyBones.Chest) ?? Bone(animator, HumanBodyBones.Spine);
            foreach (var side in new[] { true, false })
            {
                var upper = Bone(animator, side ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
                var fore = Bone(animator, side ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
                var hand = Bone(animator, side ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
                if (upper == null || fore == null || hand == null || chest == null) continue;

                float aboveChest = hand.position.y - chest.position.y;
                float elbow = Vector3.Angle(upper.position - fore.position, hand.position - fore.position);
                string name = side ? "left" : "right";

                report.AppendLine("[guard pose] " + name + " hand " + aboveChest.ToString("0.000") +
                                  " m above the chest, elbow bent " + elbow.ToString("0") + " deg");

                if (aboveChest < 0.05f)
                    problems.Add("The " + name + " hand is not up in a guard (only " +
                                 aboveChest.ToString("0.000") + " m above the chest) — check that '" +
                                 clip.name + "' retargets onto the fighter avatar.");
                if (elbow > 150f)
                    problems.Add("The " + name + " arm is nearly straight (elbow " + elbow.ToString("0") +
                                 " deg) — that is not a guard pose.");
            }
            report.AppendLine();
        }

        static FistRig BuildArm(GameObject root, Transform chest, Rigidbody chestAnchor,
                                PunchTuning tuning, Collider[] ignored, string side,
                                Transform upperArm, Transform forearm, Transform hand,
                                Transform knuckle, string targetName)
        {
            var upperBody = AddSegment(upperArm, forearm, tuning, tuning.upperArmMass, out var upperCol);
            var foreBody = AddSegment(forearm, hand, tuning, tuning.forearmMass, out var foreCol);
            var handBody = AddFist(hand, knuckle, tuning, out var handCol);

            var shoulder = AddJoint(upperArm, chestAnchor, tuning);
            var elbow = AddJoint(forearm, upperBody, tuning);
            var wrist = AddJoint(hand, foreBody, tuning);

            // The target rides the chest so footwork carries it: step forward and the fist is
            // pulled forward with the body rather than being left behind in world space. That
            // is the seam body-momentum contribution plugs into.
            var targetGo = new GameObject(targetName);
            targetGo.transform.SetParent(chest, false);
            targetGo.transform.position = hand.TransformPoint(handCol.center);
            targetGo.transform.rotation = hand.rotation;

            var rig = upperArm.gameObject.AddComponent<FistRig>();
            var so = new SerializedObject(rig);
            so.FindProperty("tuning").objectReferenceValue = tuning;
            so.FindProperty("upperArm").objectReferenceValue = upperBody;
            so.FindProperty("forearm").objectReferenceValue = foreBody;
            so.FindProperty("hand").objectReferenceValue = handBody;
            so.FindProperty("shoulderJoint").objectReferenceValue = shoulder;
            so.FindProperty("elbowJoint").objectReferenceValue = elbow;
            so.FindProperty("wristJoint").objectReferenceValue = wrist;
            so.FindProperty("targetPoint").objectReferenceValue = targetGo.transform;

            // The basis pointer delta is read in: the fighter's own facing, not the chest bone's
            // baked axes. FistRig falls back to transform.root when this is unset, so a prefab
            // built before this field existed still behaves — but wire it explicitly.
            so.FindProperty("stanceRoot").objectReferenceValue = root.transform;

            var ignoredProp = so.FindProperty("ignoredColliders");
            ignoredProp.arraySize = ignored.Length;
            for (int i = 0; i < ignored.Length; i++)
                ignoredProp.GetArrayElementAtIndex(i).objectReferenceValue = ignored[i];

            so.ApplyModifiedPropertiesWithoutUndo();

            report.AppendLine("[" + side.PadRight(5) + "]      " +
                              upperArm.name + " (" + tuning.upperArmMass + "kg, r=" +
                              upperCol.radius.ToString("0.000") + ") -> " +
                              forearm.name + " (" + tuning.forearmMass + "kg, r=" +
                              foreCol.radius.ToString("0.000") + ") -> " +
                              hand.name + " fist (" + tuning.handMass + "kg, r=" +
                              handCol.radius.ToString("0.000") + ")");
            report.AppendLine("             target '" + targetName + "' under " + chest.name +
                              " at the guard fist position");
            return rig;
        }

        /// <summary>A limb segment: rigidbody plus a capsule spanning this bone to the next.</summary>
        static Rigidbody AddSegment(Transform bone, Transform child, PunchTuning tuning, float mass,
                                    out CapsuleCollider collider)
        {
            var rb = AddBody(bone, tuning, mass);

            Vector3 toChild = bone.InverseTransformPoint(child.position);
            float length = toChild.magnitude;

            // Capsule direction has to be the axis the bone actually runs down; Mixamo bones do
            // not agree on which one that is between the rig's arms and its legs.
            int axis = 0;
            float best = Mathf.Abs(toChild.x);
            if (Mathf.Abs(toChild.y) > best) { axis = 1; best = Mathf.Abs(toChild.y); }
            if (Mathf.Abs(toChild.z) > best) { axis = 2; }

            collider = bone.gameObject.AddComponent<CapsuleCollider>();
            collider.direction = axis;
            collider.radius = Mathf.Max(0.02f, length * 0.22f);
            collider.height = Mathf.Max(length, collider.radius * 2f);
            collider.center = toChild * 0.5f;
            return rb;
        }

        /// <summary>The fist: the sphere that lands every hit in the game from V0.3 onward.</summary>
        static Rigidbody AddFist(Transform hand, Transform knuckle, PunchTuning tuning,
                                 out SphereCollider collider)
        {
            var rb = AddBody(hand, tuning, tuning.handMass);

            // Continuous detection specifically because of 02-punch-system.md's open question
            // about a fast fist tunnelling through the opponent. Set now so V0.3 is not
            // debugging phantom misses.
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

            float scale = Mathf.Max(1e-4f, hand.lossyScale.x);
            collider = hand.gameObject.AddComponent<SphereCollider>();
            collider.radius = 0.055f / scale;

            // The hand bone's origin is the wrist, not the fist. Sit the sphere out over the
            // knuckles instead — this collider is what a jaw or a guard actually meets, and
            // hitting with the wrist would misplace every contact point in V0.3.
            collider.center = knuckle != null
                ? hand.InverseTransformPoint(knuckle.position) * 0.9f
                : Vector3.zero;
            return rb;
        }

        static Rigidbody AddBody(Transform bone, PunchTuning tuning, float mass)
        {
            var rb = bone.gameObject.AddComponent<Rigidbody>();
            rb.mass = mass;
            rb.useGravity = true;
            rb.linearDamping = tuning.linearDamping;
            rb.angularDamping = tuning.angularDamping;
            rb.maxAngularVelocity = tuning.maxAngularVelocity;
            rb.solverIterations = tuning.solverIterations;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            return rb;
        }

        static ConfigurableJoint AddJoint(Transform bone, Rigidbody connectedTo, PunchTuning tuning)
        {
            var joint = bone.gameObject.AddComponent<ConfigurableJoint>();
            joint.connectedBody = connectedTo;
            joint.autoConfigureConnectedAnchor = true;
            joint.anchor = Vector3.zero;

            joint.xMotion = ConfigurableJointMotion.Locked;
            joint.yMotion = ConfigurableJointMotion.Locked;
            joint.zMotion = ConfigurableJointMotion.Locked;

            // Angular limits are deliberately left off in V0.1. Deriving anatomically correct
            // swing/twist axes per bone is exactly what V0.2a's Ragdoll Wizard pass generates
            // from this same skeleton, and guessing them here would only get overwritten. Until
            // then the slerp drives are what hold the arm in a human shape — see the report.
            joint.angularXMotion = ConfigurableJointMotion.Free;
            joint.angularYMotion = ConfigurableJointMotion.Free;
            joint.angularZMotion = ConfigurableJointMotion.Free;

            joint.rotationDriveMode = RotationDriveMode.Slerp;
            joint.enablePreprocessing = false;
            joint.enableCollision = false;
            // FistRig applies PunchTuning.jointProjection over this at Awake, so this line only
            // decides what a freshly built prefab is authored with. Projection was measured for
            // body-momentum theft in slice 5 and came out clean, so it stays on.
            joint.projectionMode = JointProjectionMode.PositionAndRotation;
            joint.projectionDistance = 0.02f;
            joint.projectionAngle = 5f;

            var drive = joint.slerpDrive;
            drive.maximumForce = tuning.jointMaximumForce;
            joint.slerpDrive = drive;
            return joint;
        }

        // ------------------------------------------------------------------ scene

        static void RefreshFighterInRingScene() { RefreshFighterInRingScene(report); }

        /// <summary>
        /// Replaces the Ring scene's Fighter with a fresh instance of the prefab. Shared with the
        /// other V0.1 passes so they all leave the playable scene in the same state.
        /// </summary>
        internal static void RefreshFighterInRingScene(StringBuilder report)
        {
            var fighterPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(FighterPrefabPath);
            if (fighterPrefab == null || !File.Exists(RingScenePath)) return;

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

                foreach (var existing in scene.GetRootGameObjects())
                {
                    if (existing.GetComponent<FighterMovement>() == null) continue;
                    position = existing.transform.position;
                    rotation = existing.transform.rotation;
                    UnityEngine.Object.DestroyImmediate(existing);
                }

                var fighter = (GameObject)PrefabUtility.InstantiatePrefab(fighterPrefab, scene);
                fighter.transform.SetPositionAndRotation(position, rotation);

                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
                report.AppendLine("[scene]      " + RingScenePath + " — Fighter instance rebuilt with the fist rig");
            }
            finally
            {
                if (!alreadyLoaded) EditorSceneManager.CloseScene(scene, true);
            }
            report.AppendLine();
        }

        // ------------------------------------------------------------------ play test

        [MenuItem("GlassJaw/V0.1/Run Fist Rig Smoke Test")]
        public static void RunSmokeTest()
        {
            if (EditorApplication.isPlaying)
            {
                Debug.LogWarning("[GlassJaw] Already in play mode.");
                return;
            }

            OpenRingScene();
            SessionState.SetBool(DebugTools.FistRigSmokeTest.SessionFlag, true);
            EditorApplication.EnterPlaymode();
        }

        /// <summary>Makes Ring the active scene without ever raising a "save changes?" modal.</summary>
        internal static void OpenRingScene()
        {
            var active = SceneManager.GetActiveScene();
            if (active.path == RingScenePath) return;

            if (active.isDirty)
            {
                var ring = EditorSceneManager.OpenScene(RingScenePath, OpenSceneMode.Additive);
                SceneManager.SetActiveScene(ring);
            }
            else
            {
                EditorSceneManager.OpenScene(RingScenePath, OpenSceneMode.Single);
            }
        }

        // ------------------------------------------------------------------ plumbing

        static void Finish()
        {
            report.AppendLine(new string('=', 72));
            report.AppendLine("Playtest for this slice:");
            report.AppendLine("  - Press Play. Both arms should hold the boxing guard under gravity,");
            report.AppendLine("    steady, with no jitter and no drift out of pose.");
            report.AppendLine("  - Hold LMB and move the mouse: the left fist follows your hand 1:1 in");
            report.AppendLine("    the plane the fighter faces, and the FASTER you move it the further");
            report.AppendLine("    the arm extends forward. Stop moving and the arm draws back in");
            report.AppendLine("    without releasing.");
            report.AppendLine("  - Throw the same shape slowly and then fast: they must not look like");
            report.AppendLine("    the same punch at two speeds. Slow reads as repositioning the guard,");
            report.AppendLine("    fast as a strike.");
            report.AppendLine("  - Hold LMB and RMB together — the fists must be fully independent, and");
            report.AppendLine("    both take the same mouse motion from their own guard positions.");
            report.AppendLine("  - Release mid-swing: the arm should be hauled back to guard and refuse");
            report.AppendLine("    a new strike until its recovery window has passed.");
            report.AppendLine("  - Walk with WASD while holding a button: the fist should trail the body");
            report.AppendLine("    and catch up, not stay pinned rigidly in front of the chest.");
            report.AppendLine("  - GlassJaw/V0.1/Run Fist Rig Smoke Test measures the input path, the");
            report.AppendLine("    slow-vs-fast difference, and per-fist independence automatically.");
            report.AppendLine();
            report.AppendLine("Known V0.1 simplification: joint angular limits are Free, so the elbow can");
            report.AppendLine("be forced past where a real one stops. Correct swing/twist limits come from");
            report.AppendLine("V0.2a's Ragdoll Wizard pass over this same skeleton.");
            report.AppendLine(new string('=', 72));

            if (problems.Count == 0)
            {
                report.AppendLine("RESULT: PASS — fist rig built.");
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

            if (problems.Count == 0) Debug.Log("[GlassJaw] Fist rig build PASS\n" + text);
            else Debug.LogError("[GlassJaw] Fist rig build problems\n" + text);
        }

        // Touched to force a script recompile when a marker needs picking up. Stamp: 4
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
