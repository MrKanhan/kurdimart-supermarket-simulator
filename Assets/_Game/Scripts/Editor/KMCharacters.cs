using System.Collections.Generic;
using System.IO;
using System.Linq;
using KurdiMart.Customers;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.Rendering;

namespace KurdiMart.EditorTools
{
    /// <summary>
    /// Realistic NPCs from the Microsoft Rocketbox avatars (MIT) prepared by Tools/prepare_characters.py:
    /// humanoid import with face blendshapes, URP materials, one animator controller (male clips) plus a
    /// female override, avatar prefabs and the CharacterLibrary that CustomerLook picks from.
    /// </summary>
    internal static class KMCharacters
    {
        const string k_Art = KMPaths.Game + "/Art/Characters";
        const string k_Clips = k_Art + "/Animations";
        const string k_Prefabs = KMPaths.Prefabs + "/Characters";
        const string k_Controller = k_Art + "/NPC.controller";
        const string k_FemaleController = k_Art + "/NPC_Female.overrideController";
        const string k_Library = KMPaths.ScriptableObjects + "/CharacterLibrary.asset";

        static readonly string[] s_Male = { "Male_Adult_05", "Male_Adult_12", "Male_Adult_14", "Male_Adult_17", "Male_Adult_19", "Delivery_Male_01" };
        static readonly string[] s_Female = { "Female_Adult_02", "Female_Adult_06", "Female_Adult_10", "Female_Adult_14", "Business_Female_01" };
        static readonly string[] s_MaleStaff = { "Business_Male_06" };
        static readonly string[] s_FemaleStaff = { "Chef_Female_01" };

        // Animator states and the clip (without the m_/f_ prefix) each one plays.
        static readonly (string state, string clip, bool loop)[] s_States =
        {
            ("Idle", "idle_neutral_01", true),
            ("Walk", "walk_neutral_01", true),
            ("Wait", "idle_waiting_01", true),
            ("Talk", "gestic_talk_neutral_01", true),
            ("Angry", "idle_angry_01", true),
            ("Laugh", "gestic_laugh_low", true),
            ("Confused", "gestic_shrug_01", false),
            ("Happy", "gestic_listen_accept_01", false),
            ("Take", "documents_take", false),
        };

        public static CharacterLibrary Build()
        {
            if (!Directory.Exists(k_Art))
            {
                Debug.LogWarning("[KurdiMart] No characters in Art/Characters. Run: python Tools/prepare_characters.py");
                return null;
            }
            // The clips use the avatar (skeleton and T-pose) of a real model of the same gender:
            // an avatar made from a clip file's own first frame bends the whole body forward.
            var male = Clips("m", ModelAvatar(s_Male[0]));
            var female = Clips("f", ModelAvatar(s_Female[0]));
            if (male.Count == 0)
            {
                Debug.LogWarning("[KurdiMart] Character animation clips are missing.");
                return null;
            }
            var controller = BuildController(male);
            var femaleController = BuildFemaleOverride(controller, male, female);

            var library = AssetDatabase.LoadAssetAtPath<CharacterLibrary>(k_Library);
            if (library == null)
            {
                library = ScriptableObject.CreateInstance<CharacterLibrary>();
                AssetDatabase.CreateAsset(library, k_Library);
            }
            library.Male = Avatars(s_Male, controller);
            library.Female = Avatars(s_Female, femaleController);
            library.MaleStaff = Avatars(s_MaleStaff, controller);
            library.FemaleStaff = Avatars(s_FemaleStaff, femaleController);
            // Kurdish traditional outfits, made from the avatars above (KMKurdish).
            var (kurdishMen, kurdishWomen) = KMKurdish.Build();
            library.Male = library.Male.Concat(kurdishMen).ToArray();
            library.Female = library.Female.Concat(kurdishWomen).ToArray();
            EditorUtility.SetDirty(library);
            AssetDatabase.SaveAssets();
            // The saved prefabs are right on disk, but in this Editor session the ones that use the
            // plain controller (not the override) keep a null reference until they are re-imported.
            foreach (var prefab in library.Male.Concat(library.Female).Concat(library.MaleStaff).Concat(library.FemaleStaff))
                AssetDatabase.ImportAsset(AssetDatabase.GetAssetPath(prefab), ImportAssetOptions.ForceUpdate);
            return library;
        }

        // ---------- clips and controller ----------

        static UnityEngine.Avatar ModelAvatar(string name)
        {
            var fbxPath = $"{k_Art}/{name}/{name}.fbx";
            if (!ConfigureModel(fbxPath))
                return null;
            foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(fbxPath))
            {
                if (asset is UnityEngine.Avatar avatar && avatar.isHuman)
                    return avatar;
            }
            return null;
        }

        static bool ConfigureModel(string fbxPath)
        {
            var importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
            if (importer == null)
                return false;
            if (importer.animationType != ModelImporterAnimationType.Human || !importer.importBlendShapes || importer.importAnimation)
            {
                importer.animationType = ModelImporterAnimationType.Human;
                importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                importer.importBlendShapes = true;
                importer.importAnimation = false;
                importer.importCameras = false;
                importer.importLights = false;
                importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
                importer.SaveAndReimport();
            }
            return true;
        }

        static Dictionary<string, AnimationClip> Clips(string gender, UnityEngine.Avatar avatar)
        {
            var clips = new Dictionary<string, AnimationClip>();
            foreach (var (state, clipName, loop) in s_States)
            {
                var path = $"{k_Clips}/{gender}_{clipName}.fbx";
                var importer = AssetImporter.GetAtPath(path) as ModelImporter;
                if (importer == null)
                    continue;
                ConfigureClip(importer, $"{gender}_{state}", loop, avatar);
                foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(path))
                {
                    if (asset is AnimationClip clip && !clip.name.StartsWith("__preview__"))
                    {
                        clips[state] = clip;
                        break;
                    }
                }
            }
            return clips;
        }

        static void ConfigureClip(ModelImporter importer, string clipName, bool loop, UnityEngine.Avatar avatar)
        {
            var changed = importer.animationType != ModelImporterAnimationType.Human || importer.importBlendShapes
                || importer.materialImportMode != ModelImporterMaterialImportMode.None;
            if (avatar != null && (importer.avatarSetup != ModelImporterAvatarSetup.CopyFromOther || importer.sourceAvatar != avatar))
                changed = true;
            var takes = importer.importedTakeInfos;
            var source = importer.clipAnimations;
            if (source == null || source.Length == 0 || source[0].name != clipName || source[0].loopTime != loop
                || !source[0].heightFromFeet)
                changed = true;
            if (!changed)
                return;

            importer.animationType = ModelImporterAnimationType.Human;
            if (avatar != null)
            {
                importer.avatarSetup = ModelImporterAvatarSetup.CopyFromOther;
                importer.sourceAvatar = avatar;
            }
            else
            {
                importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            }
            importer.importBlendShapes = false;
            importer.importVisibility = false;
            importer.importCameras = false;
            importer.importLights = false;
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
            importer.SaveAndReimport();

            takes = importer.importedTakeInfos;
            if (takes == null || takes.Length == 0)
                return;
            var take = takes[0];
            var clip = new ModelImporterClipAnimation
            {
                name = clipName,
                takeName = take.name,
                firstFrame = take.startTime * take.sampleRate,
                lastFrame = take.stopTime * take.sampleRate,
                loopTime = loop,
                loopPose = loop,
                // NPCs are moved by their NavMeshAgent: the clips play in place.
                lockRootRotation = true,
                lockRootHeightY = true,
                lockRootPositionXZ = true,
                keepOriginalOrientation = true,
                // Feet stay on the floor.
                keepOriginalPositionY = false,
                heightFromFeet = true,
                keepOriginalPositionXZ = true
            };
            importer.clipAnimations = new[] { clip };
            importer.SaveAndReimport();
        }

        static AnimatorController BuildController(Dictionary<string, AnimationClip> clips)
        {
            // Reuse the asset when it exists: deleting it gives it a new GUID and leaves the avatar
            // prefabs already loaded in the Editor pointing at a destroyed controller.
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(k_Controller);
            if (controller == null)
                controller = AnimatorController.CreateAnimatorControllerAtPath(k_Controller);
            else
                ClearController(controller);
            controller.AddParameter("Speed", AnimatorControllerParameterType.Float);
            controller.AddParameter("Emotion", AnimatorControllerParameterType.Int);
            controller.AddParameter("Talking", AnimatorControllerParameterType.Bool);
            controller.AddParameter("Waiting", AnimatorControllerParameterType.Bool);
            controller.AddParameter("Take", AnimatorControllerParameterType.Trigger);
            // Plays the walk faster or slower so the feet match the NavMeshAgent's real speed.
            controller.AddParameter(new AnimatorControllerParameter { name = "MoveScale", type = AnimatorControllerParameterType.Float, defaultFloat = 1f });
            var sm = controller.layers[0].stateMachine;

            // Moving: idle/walk blend by speed (m/s).
            var tree = new BlendTree { name = "Locomotion", blendParameter = "Speed", useAutomaticThresholds = false };
            AssetDatabase.AddObjectToAsset(tree, controller);
            tree.AddChild(Clip(clips, "Idle"), 0f);
            tree.AddChild(Clip(clips, "Walk"), 1f);
            var locomotion = sm.AddState("Locomotion", new Vector3(300, 0, 0));
            locomotion.motion = tree;
            locomotion.speedParameter = "MoveScale";
            locomotion.speedParameterActive = true;
            sm.defaultState = locomotion;

            // Standing states (only while not walking).
            AddStanding(sm, locomotion, clips, "Wait", c => c.AddCondition(AnimatorConditionMode.If, 0, "Waiting"),
                c => c.AddCondition(AnimatorConditionMode.IfNot, 0, "Waiting"), 0);
            AddStanding(sm, locomotion, clips, "Talk", c => c.AddCondition(AnimatorConditionMode.If, 0, "Talking"),
                c => c.AddCondition(AnimatorConditionMode.IfNot, 0, "Talking"), 1);
            AddEmotion(sm, locomotion, clips, "Happy", (int)CustomerEmotion.Happy, 2);
            AddEmotion(sm, locomotion, clips, "Angry", (int)CustomerEmotion.Angry, 3);
            AddEmotion(sm, locomotion, clips, "Confused", (int)CustomerEmotion.Confused, 4);
            AddEmotion(sm, locomotion, clips, "Laugh", (int)CustomerEmotion.Laughing, 5);

            var take = sm.AddState("Take", new Vector3(600, 420, 0));
            take.motion = Clip(clips, "Take");
            var toTake = sm.AddAnyStateTransition(take);
            toTake.AddCondition(AnimatorConditionMode.If, 0, "Take");
            toTake.duration = 0.2f;
            toTake.canTransitionToSelf = false;
            var back = take.AddTransition(locomotion);
            back.hasExitTime = true;
            back.exitTime = 0.85f;
            back.duration = 0.25f;

            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();
            return controller;
        }

        static void ClearController(AnimatorController controller)
        {
            foreach (var parameter in controller.parameters)
                controller.RemoveParameter(parameter);
            var sm = controller.layers[0].stateMachine;
            foreach (var transition in sm.anyStateTransitions)
                sm.RemoveAnyStateTransition(transition);
            foreach (var child in sm.states)
                sm.RemoveState(child.state);
            foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(k_Controller))
            {
                if (asset is BlendTree)
                    Object.DestroyImmediate(asset, true);
            }
        }

        static void AddStanding(AnimatorStateMachine sm, AnimatorState locomotion, Dictionary<string, AnimationClip> clips, string name,
            System.Action<AnimatorStateTransition> enter, System.Action<AnimatorStateTransition> leave, int row)
        {
            var state = sm.AddState(name, new Vector3(600, row * 70, 0));
            state.motion = Clip(clips, name);
            var to = locomotion.AddTransition(state);
            to.hasExitTime = false;
            to.duration = 0.3f;
            enter(to);
            to.AddCondition(AnimatorConditionMode.Less, 0.15f, "Speed");
            var from = state.AddTransition(locomotion);
            from.hasExitTime = false;
            from.duration = 0.3f;
            leave(from);
            var moving = state.AddTransition(locomotion);
            moving.hasExitTime = false;
            moving.duration = 0.25f;
            moving.AddCondition(AnimatorConditionMode.Greater, 0.25f, "Speed");
        }

        static void AddEmotion(AnimatorStateMachine sm, AnimatorState locomotion, Dictionary<string, AnimationClip> clips, string name,
            int emotion, int row)
        {
            var state = sm.AddState(name, new Vector3(600, row * 70, 0));
            state.motion = Clip(clips, name);
            var to = sm.AddAnyStateTransition(state);
            to.hasExitTime = false;
            to.duration = 0.3f;
            to.canTransitionToSelf = false;
            to.AddCondition(AnimatorConditionMode.Equals, emotion, "Emotion");
            to.AddCondition(AnimatorConditionMode.Less, 0.15f, "Speed");
            var from = state.AddTransition(locomotion);
            from.hasExitTime = false;
            from.duration = 0.3f;
            from.AddCondition(AnimatorConditionMode.NotEqual, emotion, "Emotion");
            var moving = state.AddTransition(locomotion);
            moving.hasExitTime = false;
            moving.duration = 0.25f;
            moving.AddCondition(AnimatorConditionMode.Greater, 0.25f, "Speed");
        }

        static AnimationClip Clip(Dictionary<string, AnimationClip> clips, string state) =>
            clips.TryGetValue(state, out var clip) ? clip : clips.TryGetValue("Idle", out var idle) ? idle : null;

        static AnimatorOverrideController BuildFemaleOverride(AnimatorController controller, Dictionary<string, AnimationClip> male,
            Dictionary<string, AnimationClip> female)
        {
            var overrides = AssetDatabase.LoadAssetAtPath<AnimatorOverrideController>(k_FemaleController);
            if (overrides == null)
            {
                overrides = new AnimatorOverrideController(controller);
                AssetDatabase.CreateAsset(overrides, k_FemaleController);
            }
            overrides.runtimeAnimatorController = controller;
            var list = new List<KeyValuePair<AnimationClip, AnimationClip>>();
            foreach (var pair in male)
            {
                if (female.TryGetValue(pair.Key, out var clip))
                    list.Add(new KeyValuePair<AnimationClip, AnimationClip>(pair.Value, clip));
            }
            overrides.ApplyOverrides(list);
            EditorUtility.SetDirty(overrides);
            return overrides;
        }

        // ---------- avatars ----------

        static GameObject[] Avatars(string[] names, RuntimeAnimatorController controller)
        {
            var result = new List<GameObject>();
            foreach (var name in names)
            {
                var prefab = Avatar(name, controller);
                if (prefab != null)
                    result.Add(prefab);
            }
            return result.ToArray();
        }

        static GameObject Avatar(string name, RuntimeAnimatorController controller)
        {
            var folder = $"{k_Art}/{name}";
            var fbxPath = $"{folder}/{name}.fbx";
            if (!ConfigureModel(fbxPath))
                return null;

            var materials = new Dictionary<string, Material>();
            foreach (var file in Directory.GetFiles(folder, "*_albedo.*"))
            {
                var fileName = Path.GetFileName(file);
                if (fileName.EndsWith(".meta"))
                    continue;
                var prefix = fileName.Substring(0, fileName.IndexOf("_albedo", System.StringComparison.Ordinal));
                var set = KMRealistic.LoadFiles(file.Replace('\\', '/'), $"{folder}/{prefix}_normal.jpg", $"{folder}/{prefix}_mask.png");
                var material = KMMaterials.Pbr("npc_" + prefix, set, 1f, Color.white, 1f, 0.8f);
                if (prefix.EndsWith("_opacity"))
                {
                    // Hair and eyelashes: alpha-cut cards seen from both sides.
                    material.SetFloat("_AlphaClip", 1f);
                    material.SetFloat("_Cutoff", 0.35f);
                    material.EnableKeyword("_ALPHATEST_ON");
                    material.SetFloat("_Cull", (float)CullMode.Off);
                    material.renderQueue = (int)RenderQueue.AlphaTest;
                }
                materials[prefix] = material;
            }

            var model = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
            var go = (GameObject)Object.Instantiate(model);
            go.name = name;
            foreach (var renderer in go.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var slots = renderer.sharedMaterials;
                for (var i = 0; i < slots.Length; i++)
                    slots[i] = MatchMaterial(slots[i] != null ? slots[i].name : string.Empty, materials) ?? slots[i];
                renderer.sharedMaterials = slots;
                renderer.updateWhenOffscreen = false;
                renderer.shadowCastingMode = ShadowCastingMode.On;
            }
            var animator = go.GetComponent<Animator>() ?? go.AddComponent<Animator>();
            animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;

            KMUtil.EnsureFolder(k_Prefabs);
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, $"{k_Prefabs}/{name}.prefab");
            Object.DestroyImmediate(go);
            return prefab;
        }

        /// <summary>Rocketbox material slots are named like "f202_body"; textures like "f202_body_albedo".</summary>
        static Material MatchMaterial(string slot, Dictionary<string, Material> materials)
        {
            slot = slot.ToLowerInvariant();
            foreach (var part in new[] { "opacity", "head", "body" })
            {
                if (!slot.Contains(part))
                    continue;
                foreach (var pair in materials)
                {
                    if (pair.Key.ToLowerInvariant().EndsWith("_" + part))
                        return pair.Value;
                }
            }
            return null;
        }
    }
}
