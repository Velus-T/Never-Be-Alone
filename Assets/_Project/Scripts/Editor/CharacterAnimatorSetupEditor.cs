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
    /// Configures all Mixamo/Humanoid FBX files under Assets/_Project/Animations/,
    /// rebuilds AnnaAnimatorController.controller IN-PLACE (preserving its asset GUID so scene references never break),
    /// and auto-upgrades legacy 1D-BlendTree controllers on script reload.
    /// </summary>
    public static class CharacterAnimatorSetupEditor
    {
        private const string AnimationsFolder = "Assets/_Project/Animations";
        private const string ControllerAssetPath = "Assets/_Project/Animations/AnnaAnimatorController.controller";

        [InitializeOnLoadMethod]
        private static void AutoUpgradeLegacyControllerOnLoad()
        {
            EditorApplication.delayCall += () =>
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
                {
                    return;
                }

                AnimatorController existing = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerAssetPath);
                if (existing == null)
                {
                    return;
                }

                if (NeedsControllerUpgrade(existing))
                {
                    Debug.Log("[CharacterAnimatorSetupEditor] Phát hiện AnnaAnimatorController bản cũ (BlendTree/thiếu WalkSpeedMultiplier), tự động nâng cấp mượt tại chỗ...");
                    BuildInternal(interactive: false);
                }
            };
        }

        [MenuItem("Never Be Alone/Build Anna Animator Controller")]
        public static void BuildAnnaAnimatorController()
        {
            BuildInternal(interactive: true);
        }

        private static bool NeedsControllerUpgrade(AnimatorController controller)
        {
            bool hasWalkSpeedParam = false;
            foreach (AnimatorControllerParameter p in controller.parameters)
            {
                if (p.name == CharacterAnimationDriver.ParamWalkSpeedMultiplier)
                {
                    hasWalkSpeedParam = true;
                    break;
                }
            }

            if (!hasWalkSpeedParam || controller.layers == null || controller.layers.Length == 0)
            {
                return true;
            }

            AnimatorStateMachine sm = controller.layers[0].stateMachine;
            if (sm == null)
            {
                return true;
            }

            foreach (ChildAnimatorState child in sm.states)
            {
                if (child.state != null && child.state.name == "Locomotion")
                {
                    return true;
                }

                if (child.state != null && child.state.name == "Gesture_Shy")
                {
                    // Check if Bashful still has legacy 0.78+ exitTime (too long for 12.3s clip)
                    foreach (AnimatorStateTransition tr in child.state.transitions)
                    {
                        if (tr != null && tr.hasExitTime && tr.exitTime > 0.60f)
                        {
                            return true;
                        }
                    }
                }
            }

            return false;
        }

        private static void BuildInternal(bool interactive)
        {
            if (!AssetDatabase.IsValidFolder(AnimationsFolder))
            {
                if (interactive)
                {
                    EditorUtility.DisplayDialog(
                        "Thiếu thư mục Animations",
                        $"Không tìm thấy thư mục '{AnimationsFolder}'. Hãy tạo thư mục và chép file .fbx Mixamo vào trước.",
                        "OK");
                }
                return;
            }

            int configuredCount = ConfigureAllFbxImportersInFolder();
            Dictionary<string, AnimationClip> clipsByName = CollectAnimationClips();

            if (clipsByName.Count == 0)
            {
                if (interactive)
                {
                    EditorUtility.DisplayDialog(
                        "Chưa có file Animation",
                        $"Không tìm thấy clip .fbx hoặc .anim nào trong '{AnimationsFolder}'.",
                        "OK");
                }
                return;
            }

            AnimationClip idleClip = FindBestClip(clipsByName, "female standing pose (2)", "female standing pose", "standing pose", "breathing idle", "happy idle", "standing idle", "female idle", "idle");
            AnimationClip idleAltClip = FindBestClip(clipsByName, "female standing pose (1)");
            if (idleAltClip == idleClip)
            {
                idleAltClip = null;
            }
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
                if (interactive)
                {
                    bool proceedWithoutIdle = EditorUtility.DisplayDialog(
                        "Chưa tìm thấy clip Idle",
                        "Chưa thấy clip Idle trong Assets/_Project/Animations/. Vẫn tạo tạm bằng clip đầu tiên?",
                        "Vẫn tạo tạm",
                        "Hủy");
                    if (!proceedWithoutIdle)
                    {
                        return;
                    }
                }

                foreach (AnimationClip anyClip in clipsByName.Values)
                {
                    idleClip = anyClip;
                    break;
                }
            }

            AnimatorController controller = CreateOrRebuildControllerInPlace(
                idleClip,
                idleAltClip,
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
            if (interactive)
            {
                AssetDatabase.Refresh();
            }

            string summary =
                $"Đã cấu hình {configuredCount} file FBX Humanoid và cập nhật tại chỗ '{ControllerAssetPath}' (giữ nguyên GUID):\n" +
                $"- Idle (mặc định): {ClipLabel(idleClip)}\n" +
                $"- Idle_Alt (phụ): {ClipLabel(idleAltClip)}\n" +
                $"- Walk: {ClipLabel(walkClip)} (Hysteresis + SourceThenDestination)\n" +
                $"- Sit chain: {ClipLabel(standToSitClip)} → {ClipLabel(sitIdleClip)} → {ClipLabel(sitToStandClip)}\n" +
                $"- Shy (Bashful): {ClipLabel(shyClip)} (exitTime 0.44, fade 0.55s)\n" +
                $"- Bow: {ClipLabel(bowClip)} (exitTime 0.80, fade 0.45s)\n" +
                $"- Gắn vào Anna trong scene: {(wiredToScene ? "Thành công" : "Giữ nguyên kết nối GUID sẵn có")}";

            Debug.Log("[CharacterAnimatorSetupEditor] " + summary);
            if (interactive)
            {
                EditorUtility.DisplayDialog("Build Anna Animator Thành Công", summary, "OK");
            }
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
                bool isSittingClip = fileNameLower.Contains("sit");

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
                        bool targetKeepPosY = isSittingClip;
                        bool targetFeet = !isSittingClip;

                        if (clip.loopTime != shouldLoop ||
                            clip.loopPose != shouldLoop ||
                            !clip.lockRootRotation ||
                            clip.keepOriginalOrientation ||
                            !clip.lockRootHeightY ||
                            clip.keepOriginalPositionY != targetKeepPosY ||
                            clip.heightFromFeet != targetFeet ||
                            !clip.lockRootPositionXZ ||
                            clip.keepOriginalPositionXZ)
                        {
                            clip.loopTime = shouldLoop;
                            clip.loopPose = shouldLoop;
                            clip.lockRootRotation = true;
                            clip.keepOriginalOrientation = false;
                            clip.lockRootHeightY = true;
                            clip.keepOriginalPositionY = targetKeepPosY;
                            clip.heightFromFeet = targetFeet;
                            clip.lockRootPositionXZ = true;
                            clip.keepOriginalPositionXZ = false;
                            changed = true;
                        }

                        clips[i] = clip;
                    }

                    if (changed)
                    {
                        importer.clipAnimations = clips;
                    }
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
                nameLower.Contains("turn") ||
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
                   nameLower.Contains("standing pose") ||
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
                        if (keyword == "walk" &&
                            (keyLower.Contains("start") || keyLower.Contains("stop") || keyLower.Contains("turn")))
                        {
                            continue;
                        }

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

        private static AnimatorController CreateOrRebuildControllerInPlace(
            AnimationClip idleClip,
            AnimationClip idleAltClip,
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
            AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerAssetPath);
            if (controller == null)
            {
                controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerAssetPath);
            }
            else
            {
                ClearExistingControllerInPlace(controller);
            }

            AddFloatParam(controller, CharacterAnimationDriver.ParamSpeed, 0f);
            AddFloatParam(controller, CharacterAnimationDriver.ParamWalkSpeedMultiplier, 1f);
            controller.AddParameter(CharacterAnimationDriver.ParamIsSitting, AnimatorControllerParameterType.Bool);
            controller.AddParameter(CharacterAnimationDriver.ParamIsHoldingItem, AnimatorControllerParameterType.Bool);
            controller.AddParameter(CharacterAnimationDriver.ParamUseAltIdle, AnimatorControllerParameterType.Bool);

            AnimatorStateMachine rootSm = controller.layers[0].stateMachine;

            // 1. Dedicated Idle (Pose 2 default) <-> Walk states + optional Idle_Alt (Pose 1 secondary variation)
            AnimatorState idleState = rootSm.AddState("Idle", new Vector3(0f, 0f, 0f));
            idleState.motion = idleClip;
            idleState.iKOnFeet = true;
            rootSm.defaultState = idleState;

            AnimatorState walkState = rootSm.AddState("Walk", new Vector3(0f, -130f, 0f));
            walkState.motion = walkClip != null ? walkClip : idleClip;
            walkState.iKOnFeet = true;
            walkState.speedParameterActive = true;
            walkState.speedParameter = CharacterAnimationDriver.ParamWalkSpeedMultiplier;

            AnimatorStateTransition idleToWalk = idleState.AddTransition(walkState);
            ConfigureSmoothTransition(idleToWalk, duration: 0.28f, hasExitTime: false);
            idleToWalk.AddCondition(AnimatorConditionMode.Greater, 0.12f, CharacterAnimationDriver.ParamSpeed);
            idleToWalk.AddCondition(AnimatorConditionMode.IfNot, 0f, CharacterAnimationDriver.ParamIsSitting);

            AnimatorStateTransition walkToIdle = walkState.AddTransition(idleState);
            ConfigureSmoothTransition(walkToIdle, duration: 0.38f, hasExitTime: false);
            walkToIdle.AddCondition(AnimatorConditionMode.Less, 0.055f, CharacterAnimationDriver.ParamSpeed);

            if (idleAltClip != null)
            {
                AnimatorState idleAltState = rootSm.AddState("Idle_Alt", new Vector3(-240f, 0f, 0f));
                idleAltState.motion = idleAltClip;
                idleAltState.iKOnFeet = true;

                AnimatorStateTransition idleToAlt = idleState.AddTransition(idleAltState);
                ConfigureSmoothTransition(idleToAlt, duration: 0.55f, hasExitTime: false);
                idleToAlt.AddCondition(AnimatorConditionMode.If, 0f, CharacterAnimationDriver.ParamUseAltIdle);
                idleToAlt.AddCondition(AnimatorConditionMode.IfNot, 0f, CharacterAnimationDriver.ParamIsSitting);
                idleToAlt.AddCondition(AnimatorConditionMode.Less, 0.06f, CharacterAnimationDriver.ParamSpeed);

                AnimatorStateTransition altToIdle = idleAltState.AddTransition(idleState);
                ConfigureSmoothTransition(altToIdle, duration: 0.55f, hasExitTime: false);
                altToIdle.AddCondition(AnimatorConditionMode.IfNot, 0f, CharacterAnimationDriver.ParamUseAltIdle);

                AnimatorStateTransition altToWalk = idleAltState.AddTransition(walkState);
                ConfigureSmoothTransition(altToWalk, duration: 0.28f, hasExitTime: false);
                altToWalk.AddCondition(AnimatorConditionMode.Greater, 0.12f, CharacterAnimationDriver.ParamSpeed);
                altToWalk.AddCondition(AnimatorConditionMode.IfNot, 0f, CharacterAnimationDriver.ParamIsSitting);

                AnimatorStateTransition altToSitReturn = idleAltState.AddTransition(idleState);
                ConfigureSmoothTransition(altToSitReturn, duration: 0.25f, hasExitTime: false);
                altToSitReturn.AddCondition(AnimatorConditionMode.If, 0f, CharacterAnimationDriver.ParamIsSitting);
            }

            // 2. Sit Chain (Idle -> StandToSit -> SitIdle -> SitToStand -> Idle)
            if (sitIdleClip != null)
            {
                AnimatorState sitIdleState = rootSm.AddState("SitIdle", new Vector3(500f, 120f, 0f));
                sitIdleState.motion = sitIdleClip;
                sitIdleState.iKOnFeet = false;

                if (standToSitClip != null)
                {
                    AnimatorState standToSitState = rootSm.AddState("StandToSit", new Vector3(260f, 120f, 0f));
                    standToSitState.motion = standToSitClip;
                    standToSitState.iKOnFeet = false;

                    AnimatorStateTransition toStandToSit = idleState.AddTransition(standToSitState);
                    ConfigureSmoothTransition(toStandToSit, duration: 0.36f, hasExitTime: false);
                    toStandToSit.AddCondition(AnimatorConditionMode.If, 0f, CharacterAnimationDriver.ParamIsSitting);

                    AnimatorStateTransition toSitIdle = standToSitState.AddTransition(sitIdleState);
                    ConfigureSmoothTransition(toSitIdle, duration: 0.36f, hasExitTime: true, exitTime: 0.82f);

                    // Allow aborting StandToSit smoothly if cancelled early
                    AnimatorStateTransition abortSit = standToSitState.AddTransition(idleState);
                    ConfigureSmoothTransition(abortSit, duration: 0.35f, hasExitTime: false);
                    abortSit.AddCondition(AnimatorConditionMode.IfNot, 0f, CharacterAnimationDriver.ParamIsSitting);
                }
                else
                {
                    AnimatorStateTransition toSitIdleDirect = idleState.AddTransition(sitIdleState);
                    ConfigureSmoothTransition(toSitIdleDirect, duration: 0.38f, hasExitTime: false);
                    toSitIdleDirect.AddCondition(AnimatorConditionMode.If, 0f, CharacterAnimationDriver.ParamIsSitting);
                }

                if (sitToStandClip != null)
                {
                    AnimatorState sitToStandState = rootSm.AddState("SitToStand", new Vector3(260f, 220f, 0f));
                    sitToStandState.motion = sitToStandClip;
                    sitToStandState.iKOnFeet = false;

                    AnimatorStateTransition toSitToStand = sitIdleState.AddTransition(sitToStandState);
                    ConfigureSmoothTransition(toSitToStand, duration: 0.32f, hasExitTime: false);
                    toSitToStand.AddCondition(AnimatorConditionMode.IfNot, 0f, CharacterAnimationDriver.ParamIsSitting);

                    AnimatorStateTransition backToIdle = sitToStandState.AddTransition(idleState);
                    ConfigureSmoothTransition(backToIdle, duration: 0.40f, hasExitTime: true, exitTime: 0.80f);

                    // Allow transitioning smoothly into Walk near the end of standing up if Anna already started moving
                    AnimatorStateTransition standIntoWalk = sitToStandState.AddTransition(walkState);
                    ConfigureSmoothTransition(standIntoWalk, duration: 0.34f, hasExitTime: true, exitTime: 0.72f);
                    standIntoWalk.AddCondition(AnimatorConditionMode.Greater, 0.12f, CharacterAnimationDriver.ParamSpeed);
                }
                else
                {
                    AnimatorStateTransition backDirect = sitIdleState.AddTransition(idleState);
                    ConfigureSmoothTransition(backDirect, duration: 0.38f, hasExitTime: false);
                    backDirect.AddCondition(AnimatorConditionMode.IfNot, 0f, CharacterAnimationDriver.ParamIsSitting);
                }
            }

            // 3. Full-body reactions & gestures (tailored exitTime for long 12.3s Bashful clip vs short 3.0s Bow clip)
            AddGestureState(controller, rootSm, idleState, walkState, "Gesture_Shy", shyClip, CharacterAnimationDriver.ParamTrigShy, new Vector3(260f, -150f, 0f), enterDur: 0.38f, exitTime: 0.44f, exitDur: 0.55f);
            AddGestureState(controller, rootSm, idleState, walkState, "Gesture_Bow", bowClip, CharacterAnimationDriver.ParamTrigBow, new Vector3(260f, -75f, 0f), enterDur: 0.32f, exitTime: 0.80f, exitDur: 0.45f);
            AddGestureState(controller, rootSm, idleState, walkState, "Gesture_Wave", waveClip, CharacterAnimationDriver.ParamTrigWave, new Vector3(490f, -150f, 0f), enterDur: 0.32f, exitTime: 0.80f, exitDur: 0.42f);
            AddGestureState(controller, rootSm, idleState, walkState, "Gesture_Happy", happyClip, CharacterAnimationDriver.ParamTrigHappy, new Vector3(490f, -75f, 0f), enterDur: 0.34f, exitTime: 0.80f, exitDur: 0.45f);
            AddGestureState(controller, rootSm, idleState, walkState, "Gesture_Talk", talkClip, CharacterAnimationDriver.ParamTrigTalk, new Vector3(490f, 0f, 0f), enterDur: 0.35f, exitTime: 0.82f, exitDur: 0.45f);

            EditorUtility.SetDirty(controller);
            return controller;
        }

        private static void ClearExistingControllerInPlace(AnimatorController controller)
        {
            while (controller.layers.Length > 1)
            {
                controller.RemoveLayer(controller.layers.Length - 1);
            }

            if (controller.layers.Length == 1 && controller.layers[0].stateMachine != null)
            {
                AnimatorStateMachine sm = controller.layers[0].stateMachine;
                ChildAnimatorState[] states = sm.states;
                for (int i = states.Length - 1; i >= 0; i--)
                {
                    if (states[i].state != null)
                    {
                        Motion oldMotion = states[i].state.motion;
                        sm.RemoveState(states[i].state);
                        if (oldMotion is BlendTree oldBt && AssetDatabase.IsSubAsset(oldBt))
                        {
                            UnityEngine.Object.DestroyImmediate(oldBt, allowDestroyingAssets: true);
                        }
                    }
                }
            }

            AnimatorControllerParameter[] oldParams = controller.parameters;
            for (int i = oldParams.Length - 1; i >= 0; i--)
            {
                controller.RemoveParameter(i);
            }
        }

        private static void AddFloatParam(AnimatorController controller, string name, float defaultValue)
        {
            AnimatorControllerParameter param = new AnimatorControllerParameter
            {
                name = name,
                type = AnimatorControllerParameterType.Float,
                defaultFloat = defaultValue
            };
            controller.AddParameter(param);
        }

        private static void ConfigureSmoothTransition(
            AnimatorStateTransition tr,
            float duration,
            bool hasExitTime,
            float exitTime = 0.85f)
        {
            tr.hasExitTime = hasExitTime;
            if (hasExitTime)
            {
                tr.exitTime = exitTime;
            }

            tr.hasFixedDuration = true;
            tr.duration = duration;
            tr.offset = 0f;
            tr.interruptionSource = TransitionInterruptionSource.SourceThenDestination;
            tr.orderedInterruption = true;
            tr.canTransitionToSelf = false;
        }

        private static void AddGestureState(
            AnimatorController controller,
            AnimatorStateMachine sm,
            AnimatorState idleState,
            AnimatorState walkState,
            string stateName,
            AnimationClip clip,
            string triggerParam,
            Vector3 nodePos,
            float enterDur,
            float exitTime,
            float exitDur)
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
            ConfigureSmoothTransition(enter, duration: enterDur, hasExitTime: false);
            enter.AddCondition(AnimatorConditionMode.If, 0f, triggerParam);
            enter.AddCondition(AnimatorConditionMode.IfNot, 0f, CharacterAnimationDriver.ParamIsSitting);
            enter.AddCondition(AnimatorConditionMode.Less, 0.06f, CharacterAnimationDriver.ParamSpeed);

            AnimatorStateTransition naturalExit = gestureState.AddTransition(idleState);
            ConfigureSmoothTransition(naturalExit, duration: exitDur, hasExitTime: true, exitTime: exitTime);

            AnimatorStateTransition moveInterrupt = gestureState.AddTransition(walkState);
            ConfigureSmoothTransition(moveInterrupt, duration: 0.28f, hasExitTime: false);
            moveInterrupt.AddCondition(AnimatorConditionMode.Greater, 0.09f, CharacterAnimationDriver.ParamSpeed);

            AnimatorStateTransition sitInterrupt = gestureState.AddTransition(idleState);
            ConfigureSmoothTransition(sitInterrupt, duration: 0.30f, hasExitTime: false);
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
            animator.stabilizeFeet = true;

            UnityEngine.AI.NavMeshAgent navAgent = annaGo.GetComponent<UnityEngine.AI.NavMeshAgent>();
            if (navAgent != null)
            {
                Undo.RecordObject(navAgent, "Tune Anna NavMeshAgent For Smooth Walk");
                navAgent.speed = 1.20f;
                navAgent.acceleration = 3.2f;
                navAgent.angularSpeed = 210f;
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
