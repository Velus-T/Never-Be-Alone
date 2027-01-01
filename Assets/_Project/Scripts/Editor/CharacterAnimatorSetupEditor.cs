using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using NeverBeAlone.Character;

namespace NeverBeAlone.EditorTools
{
    /// <summary>
    /// One-click Editor utility: configures all Mixamo/Humanoid FBX files under Assets/_Project/Animations/,
    /// generates AnnaAnimatorController.controller (Locomotion BlendTree + Sit chain + Gesture triggers),
    /// and wires CharacterAnimationDriver onto Anna in the active scene.
    /// </summary>
    public static class CharacterAnimatorSetupEditor
    {
        private const string AnimationsFolder = "Assets/_Project/Animations";
        private const string ControllerAssetPath = "Assets/_Project/Animations/AnnaAnimatorController.controller";

        [MenuItem("Never Be Alone/Build Anna Animator Controller")]
        public static void BuildAnnaAnimatorController()
        {
            if (!AssetDatabase.IsValidFolder(AnimationsFolder))
            {
                EditorUtility.DisplayDialog(
                    "Thiếu thư mục Animations",
                    $"Không tìm thấy thư mục '{AnimationsFolder}'. Hãy tạo thư mục và chép file .fbx Mixamo vào trước.",
                    "OK");
                return;
            }

            int configuredCount = ConfigureAllFbxImportersInFolder();
            Dictionary<string, AnimationClip> clipsByName = CollectAnimationClips();

            if (clipsByName.Count == 0)
            {
                EditorUtility.DisplayDialog(
                    "Chưa có file Animation",
                    $"Không tìm thấy clip .fbx hoặc .anim nào trong '{AnimationsFolder}'.\n\n" +
                    "Hãy chép các file Mixamo (.fbx) vào thư mục đó rồi chạy lại menu này.",
                    "OK");
                return;
            }

            AnimationClip idleClip = FindBestClip(clipsByName, "breathing idle", "happy idle", "standing idle", "female idle", "idle");
            AnimationClip walkClip = FindBestClip(clipsByName, "catwalk walk forward", "walk forward", "walking", "walk");
            AnimationClip standToSitClip = FindBestClip(clipsByName, "stand to sit");
            AnimationClip sitIdleClip = FindBestClip(clipsByName, "female sitting pose", "sitting idle", "sitting pose", "sit idle");
            AnimationClip sitToStandClip = FindBestClip(clipsByName, "sit to stand");
            AnimationClip shyClip = FindBestClip(clipsByName, "bashful", "shy", "embarrassed");
            AnimationClip bowClip = FindBestClip(clipsByName, "quick formal bow", "formal bow", "bow");
            AnimationClip waveClip = FindBestClip(clipsByName, "waving", "wave");
            AnimationClip happyClip = FindBestClip(clipsByName, "happy", "clapping", "excited", "cheer");
            AnimationClip talkClip = FindBestClip(clipsByName, "talking", "talk");

            if (idleClip == null)
            {
                bool proceedWithoutIdle = EditorUtility.DisplayDialog(
                    "Chưa tìm thấy clip Idle",
                    "Chưa thấy clip Idle (ví dụ: Breathing Idle.fbx) trong Assets/_Project/Animations/.\n\n" +
                    "Bạn nên tải thêm 1 clip 'Breathing Idle' từ Mixamo để dáng đứng của Anna tự nhiên nhất.\n" +
                    "Vẫn muốn tạo tạm Animator bằng clip đầu tiên tìm thấy không?",
                    "Vẫn tạo tạm",
                    "Hủy để tải Idle");

                if (!proceedWithoutIdle)
                {
                    return;
                }

                foreach (AnimationClip anyClip in clipsByName.Values)
                {
                    idleClip = anyClip;
                    break;
                }
            }

            AnimatorController controller = CreateOrRebuildController(
                idleClip,
                walkClip,
                standToSitClip,
                sitIdleClip,
                sitToStandClip,
                shyClip,
                bowClip,
                waveClip,
                happyClip,
                talkClip);

            bool wiredToScene = TryWireControllerToAnnaInScene(controller);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            string summary =
                $"Đã cấu hình {configuredCount} file FBX Humanoid và dựng '{ControllerAssetPath}':\n" +
                $"- Idle: {ClipLabel(idleClip)}\n" +
                $"- Walk: {ClipLabel(walkClip)}\n" +
                $"- Sit chain: {ClipLabel(standToSitClip)} → {ClipLabel(sitIdleClip)} → {ClipLabel(sitToStandClip)}\n" +
                $"- Shy (Bashful): {ClipLabel(shyClip)}\n" +
                $"- Bow: {ClipLabel(bowClip)}\n" +
                $"- Wave: {ClipLabel(waveClip)}\n" +
                $"- Happy: {ClipLabel(happyClip)}\n" +
                $"- Talk: {ClipLabel(talkClip)}\n" +
                $"- Gắn vào Anna trong scene: {(wiredToScene ? "Thành công (nhớ bấm Ctrl+S để lưu scene)" : "Không tìm thấy Anna trong scene đang mở")}";

            Debug.Log("[CharacterAnimatorSetupEditor] " + summary);
            EditorUtility.DisplayDialog("Build Anna Animator Thành Công", summary, "OK");
        }

        private static int ConfigureAllFbxImportersInFolder()
        {
            string[] modelGuids = AssetDatabase.FindAssets("t:Model", new[] { AnimationsFolder });
            int count = 0;

            foreach (string guid in modelGuids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!path.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                ModelImporter importer = AssetImporter.GetAtPath(path) as ModelImporter;
                if (importer == null)
                {
                    continue;
                }

                bool changed = false;
                if (importer.animationType != ModelImporterAnimationType.Human)
                {
                    importer.animationType = ModelImporterAnimationType.Human;
                    changed = true;
                }

                if (importer.avatarSetup != ModelImporterAvatarSetup.CreateFromThisModel)
                {
                    importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                    changed = true;
                }

                string fileNameLower = Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
                bool shouldLoop = ShouldClipLoop(fileNameLower);

                ModelImporterClipAnimation[] clips = importer.clipAnimations;
                if (clips == null || clips.Length == 0)
                {
                    clips = importer.defaultClipAnimations;
                }

                if (clips != null && clips.Length > 0)
                {
                    for (int i = 0; i < clips.Length; i++)
                    {
                        ModelImporterClipAnimation clip = clips[i];
                        if (clip.loopTime != shouldLoop)
                        {
                            clip.loopTime = shouldLoop;
                            changed = true;
                        }

                        if (clip.loopPose != shouldLoop)
                        {
                            clip.loopPose = shouldLoop;
                            changed = true;
                        }

                        // Bake Root Transform cleanly: Body Orientation aligns yaw across all Mixamo clips,
                        // and Feet-based Y prevents vertical hip-pop between clips.
                        if (!clip.lockRootRotation || clip.keepOriginalOrientation || !clip.lockRootHeightY ||
                            !clip.lockRootPositionXZ || clip.keepOriginalPositionY || !clip.heightFromFeet)
                        {
                            clip.lockRootRotation = true;
                            clip.keepOriginalOrientation = false;
                            clip.lockRootHeightY = true;
                            clip.keepOriginalPositionY = false;
                            clip.heightFromFeet = true;
                            clip.lockRootPositionXZ = true;
                            clip.keepOriginalPositionXZ = false;
                            changed = true;
                        }

                        clips[i] = clip;
                    }

                    importer.clipAnimations = clips;
                }

                if (changed)
                {
                    importer.SaveAndReimport();
                }

                count++;
            }

            return count;
        }

        private static bool ShouldClipLoop(string nameLower)
        {
            if (nameLower.Contains("stand to sit") ||
                nameLower.Contains("sit to stand") ||
                nameLower.Contains("start") ||
                nameLower.Contains("stop") ||
                nameLower.Contains("turn 180") ||
                nameLower.Contains("bow") ||
                nameLower.Contains("bashful") ||
                nameLower.Contains("waving") ||
                nameLower.Contains("wave"))
            {
                return false;
            }

            return nameLower.Contains("idle") ||
                   nameLower.Contains("walk") ||
                   nameLower.Contains("sitting") ||
                   nameLower.Contains("talking");
        }

        private static Dictionary<string, AnimationClip> CollectAnimationClips()
        {
            Dictionary<string, AnimationClip> result = new Dictionary<string, AnimationClip>(StringComparer.OrdinalIgnoreCase);

            string[] fbxGuids = AssetDatabase.FindAssets("t:Model", new[] { AnimationsFolder });
            foreach (string guid in fbxGuids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                string fileKey = Path.GetFileNameWithoutExtension(path);
                UnityEngine.Object[] subAssets = AssetDatabase.LoadAllAssetsAtPath(path);
                foreach (UnityEngine.Object obj in subAssets)
                {
                    if (obj is AnimationClip clip && !clip.name.StartsWith("__preview__", StringComparison.OrdinalIgnoreCase))
                    {
                        if (!result.ContainsKey(fileKey))
                        {
                            result[fileKey] = clip;
                        }
                        break;
                    }
                }
            }

            string[] animGuids = AssetDatabase.FindAssets("t:AnimationClip", new[] { AnimationsFolder });
            foreach (string guid in animGuids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!path.EndsWith(".anim", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
                string fileKey = Path.GetFileNameWithoutExtension(path);
                if (clip != null && !result.ContainsKey(fileKey))
                {
                    result[fileKey] = clip;
                }
            }

            return result;
        }

        private static AnimationClip FindBestClip(Dictionary<string, AnimationClip> clipsByName, params string[] keywords)
        {
            foreach (string keyword in keywords)
            {
                foreach (KeyValuePair<string, AnimationClip> kvp in clipsByName)
                {
                    string keyLower = kvp.Key.ToLowerInvariant();
                    if (keyLower.Contains(keyword))
                    {
                        // Avoid matching Walk Start / Walk Stop / Turn 180 when looking for forward walk
                        if (keyword == "walk" &&
                            (keyLower.Contains("start") || keyLower.Contains("stop") || keyLower.Contains("turn")))
                        {
                            continue;
                        }

                        // Avoid matching Stand To Sit / Sit To Stand when looking for sit idle
                        if (keyword.Contains("sit") && !keyword.Contains("stand") && keyLower.Contains("stand"))
                        {
                            continue;
                        }

                        return kvp.Value;
                    }
                }
            }

            return null;
        }

        private static AnimatorController CreateOrRebuildController(
            AnimationClip idleClip,
            AnimationClip walkClip,
            AnimationClip standToSitClip,
            AnimationClip sitIdleClip,
            AnimationClip sitToStandClip,
            AnimationClip shyClip,
            AnimationClip bowClip,
            AnimationClip waveClip,
            AnimationClip happyClip,
            AnimationClip talkClip)
        {
            if (AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerAssetPath) != null)
            {
                AssetDatabase.DeleteAsset(ControllerAssetPath);
            }

            AnimatorController controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerAssetPath);
            controller.AddParameter(CharacterAnimationDriver.ParamSpeed, AnimatorControllerParameterType.Float);
            controller.AddParameter(CharacterAnimationDriver.ParamWalkSpeedMultiplier, AnimatorControllerParameterType.Float);
            controller.AddParameter(CharacterAnimationDriver.ParamIsSitting, AnimatorControllerParameterType.Bool);
            controller.AddParameter(CharacterAnimationDriver.ParamIsHoldingItem, AnimatorControllerParameterType.Bool);

            // Default WalkSpeedMultiplier to 1.0 so Walk plays at normal speed even before first Update
            AnimatorControllerParameter[] parameters = controller.parameters;
            for (int i = 0; i < parameters.Length; i++)
            {
                if (parameters[i].name == CharacterAnimationDriver.ParamWalkSpeedMultiplier)
                {
                    parameters[i].defaultFloat = 1f;
                    break;
                }
            }
            controller.parameters = parameters;

            AnimatorStateMachine rootSm = controller.layers[0].stateMachine;

            // 1. Dedicated Idle <-> Walk states (avoids Unity 1D BlendTree cycle time-warping between long Idle & short Walk)
            AnimatorState idleState = rootSm.AddState("Idle", new Vector3(0f, 0f, 0f));
            idleState.motion = idleClip;
            idleState.iKOnFeet = true;
            rootSm.defaultState = idleState;

            AnimatorState walkState = rootSm.AddState("Walk", new Vector3(0f, -120f, 0f));
            walkState.motion = walkClip != null ? walkClip : idleClip;
            walkState.iKOnFeet = true;
            walkState.speedParameterActive = true;
            walkState.speedParameter = CharacterAnimationDriver.ParamWalkSpeedMultiplier;

            AnimatorStateTransition idleToWalk = idleState.AddTransition(walkState);
            idleToWalk.hasExitTime = false;
            idleToWalk.hasFixedDuration = true;
            idleToWalk.duration = 0.30f;
            idleToWalk.interruptionSource = TransitionInterruptionSource.Source;
            idleToWalk.AddCondition(AnimatorConditionMode.Greater, 0.08f, CharacterAnimationDriver.ParamSpeed);
            idleToWalk.AddCondition(AnimatorConditionMode.IfNot, 0f, CharacterAnimationDriver.ParamIsSitting);

            AnimatorStateTransition walkToIdle = walkState.AddTransition(idleState);
            walkToIdle.hasExitTime = false;
            walkToIdle.hasFixedDuration = true;
            walkToIdle.duration = 0.40f;
            walkToIdle.interruptionSource = TransitionInterruptionSource.Source;
            walkToIdle.AddCondition(AnimatorConditionMode.Less, 0.08f, CharacterAnimationDriver.ParamSpeed);

            // 2. Sit Chain (Idle -> StandToSit -> SitIdle -> SitToStand -> Idle)
            if (sitIdleClip != null)
            {
                AnimatorState sitIdleState = rootSm.AddState("SitIdle", new Vector3(480f, 120f, 0f));
                sitIdleState.motion = sitIdleClip;
                sitIdleState.iKOnFeet = true;

                if (standToSitClip != null)
                {
                    AnimatorState standToSitState = rootSm.AddState("StandToSit", new Vector3(260f, 120f, 0f));
                    standToSitState.motion = standToSitClip;
                    standToSitState.iKOnFeet = true;

                    AnimatorStateTransition toStandToSit = idleState.AddTransition(standToSitState);
                    toStandToSit.hasExitTime = false;
                    toStandToSit.hasFixedDuration = true;
                    toStandToSit.duration = 0.38f;
                    toStandToSit.interruptionSource = TransitionInterruptionSource.Source;
                    toStandToSit.AddCondition(AnimatorConditionMode.If, 0f, CharacterAnimationDriver.ParamIsSitting);

                    AnimatorStateTransition toSitIdle = standToSitState.AddTransition(sitIdleState);
                    toSitIdle.hasExitTime = true;
                    toSitIdle.exitTime = 0.82f;
                    toSitIdle.hasFixedDuration = true;
                    toSitIdle.duration = 0.35f;
                }
                else
                {
                    AnimatorStateTransition toSitIdleDirect = idleState.AddTransition(sitIdleState);
                    toSitIdleDirect.hasExitTime = false;
                    toSitIdleDirect.hasFixedDuration = true;
                    toSitIdleDirect.duration = 0.38f;
                    toSitIdleDirect.AddCondition(AnimatorConditionMode.If, 0f, CharacterAnimationDriver.ParamIsSitting);
                }

                if (sitToStandClip != null)
                {
                    AnimatorState sitToStandState = rootSm.AddState("SitToStand", new Vector3(260f, 220f, 0f));
                    sitToStandState.motion = sitToStandClip;
                    sitToStandState.iKOnFeet = true;

                    AnimatorStateTransition toSitToStand = sitIdleState.AddTransition(sitToStandState);
                    toSitToStand.hasExitTime = false;
                    toSitToStand.hasFixedDuration = true;
                    toSitToStand.duration = 0.32f;
                    toSitToStand.AddCondition(AnimatorConditionMode.IfNot, 0f, CharacterAnimationDriver.ParamIsSitting);

                    AnimatorStateTransition backToIdle = sitToStandState.AddTransition(idleState);
                    backToIdle.hasExitTime = true;
                    backToIdle.exitTime = 0.80f;
                    backToIdle.hasFixedDuration = true;
                    backToIdle.duration = 0.40f;
                }
                else
                {
                    AnimatorStateTransition backDirect = sitIdleState.AddTransition(idleState);
                    backDirect.hasExitTime = false;
                    backDirect.hasFixedDuration = true;
                    backDirect.duration = 0.38f;
                    backDirect.AddCondition(AnimatorConditionMode.IfNot, 0f, CharacterAnimationDriver.ParamIsSitting);
                }
            }

            // 3. One-shot full-body reactions & gestures (generous cross-fades + clean walk/sit interrupts)
            AddGestureState(controller, rootSm, idleState, walkState, "Gesture_Shy", shyClip, CharacterAnimationDriver.ParamTrigShy, new Vector3(260f, -140f, 0f));
            AddGestureState(controller, rootSm, idleState, walkState, "Gesture_Bow", bowClip, CharacterAnimationDriver.ParamTrigBow, new Vector3(260f, -70f, 0f));
            AddGestureState(controller, rootSm, idleState, walkState, "Gesture_Wave", waveClip, CharacterAnimationDriver.ParamTrigWave, new Vector3(480f, -140f, 0f));
            AddGestureState(controller, rootSm, idleState, walkState, "Gesture_Happy", happyClip, CharacterAnimationDriver.ParamTrigHappy, new Vector3(480f, -70f, 0f));
            AddGestureState(controller, rootSm, idleState, walkState, "Gesture_Talk", talkClip, CharacterAnimationDriver.ParamTrigTalk, new Vector3(480f, 0f, 0f));

            EditorUtility.SetDirty(controller);
            return controller;
        }

        private static void AddGestureState(
            AnimatorController controller,
            AnimatorStateMachine sm,
            AnimatorState idleState,
            AnimatorState walkState,
            string stateName,
            AnimationClip clip,
            string triggerParam,
            Vector3 nodePos)
        {
            if (clip == null)
            {
                return;
            }

            controller.AddParameter(triggerParam, AnimatorControllerParameterType.Trigger);
            AnimatorState gestureState = sm.AddState(stateName, nodePos);
            gestureState.motion = clip;
            gestureState.iKOnFeet = true;

            AnimatorStateTransition enter = idleState.AddTransition(gestureState);
            enter.hasExitTime = false;
            enter.hasFixedDuration = true;
            enter.duration = 0.40f;
            enter.interruptionSource = TransitionInterruptionSource.Source;
            enter.AddCondition(AnimatorConditionMode.If, 0f, triggerParam);
            enter.AddCondition(AnimatorConditionMode.IfNot, 0f, CharacterAnimationDriver.ParamIsSitting);

            AnimatorStateTransition naturalExit = gestureState.AddTransition(idleState);
            naturalExit.hasExitTime = true;
            naturalExit.exitTime = 0.78f;
            naturalExit.hasFixedDuration = true;
            naturalExit.duration = 0.48f;
            naturalExit.interruptionSource = TransitionInterruptionSource.Source;

            AnimatorStateTransition moveInterrupt = gestureState.AddTransition(walkState);
            moveInterrupt.hasExitTime = false;
            moveInterrupt.hasFixedDuration = true;
            moveInterrupt.duration = 0.35f;
            moveInterrupt.interruptionSource = TransitionInterruptionSource.Source;
            moveInterrupt.AddCondition(AnimatorConditionMode.Greater, 0.12f, CharacterAnimationDriver.ParamSpeed);

            AnimatorStateTransition sitInterrupt = gestureState.AddTransition(idleState);
            sitInterrupt.hasExitTime = false;
            sitInterrupt.hasFixedDuration = true;
            sitInterrupt.duration = 0.30f;
            sitInterrupt.AddCondition(AnimatorConditionMode.If, 0f, CharacterAnimationDriver.ParamIsSitting);
        }

        private static bool TryWireControllerToAnnaInScene(AnimatorController controller)
        {
            CharacterIdlePose idlePose = UnityEngine.Object.FindAnyObjectByType<CharacterIdlePose>();
            if (idlePose == null)
            {
                return false;
            }

            GameObject annaGo = idlePose.gameObject;
            Animator animator = annaGo.GetComponent<Animator>();
            if (animator == null)
            {
                return false;
            }

            Undo.RecordObject(animator, "Assign AnnaAnimatorController");
            animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false;

            UnityEngine.AI.NavMeshAgent navAgent = annaGo.GetComponent<UnityEngine.AI.NavMeshAgent>();
            if (navAgent != null)
            {
                Undo.RecordObject(navAgent, "Tune Anna NavMeshAgent For Smooth Walk");
                navAgent.speed = 1.25f;
                navAgent.acceleration = 2.6f;
                navAgent.angularSpeed = 200f;
                navAgent.autoBraking = true;
                EditorUtility.SetDirty(navAgent);
            }

            if (annaGo.GetComponent<CharacterAnimationDriver>() == null)
            {
                Undo.AddComponent<CharacterAnimationDriver>(annaGo);
            }

            EditorUtility.SetDirty(annaGo);
            EditorSceneManager.MarkSceneDirty(annaGo.scene);
            return true;
        }

        private static string ClipLabel(AnimationClip clip)
        {
            return clip != null ? clip.name : "(chưa có — bỏ qua)";
        }
    }
}
