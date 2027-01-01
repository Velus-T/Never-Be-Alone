using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditorInternal;
using UnityEngine;
using UnityEngine.SceneManagement;
using NeverBeAlone.Character;
using NeverBeAlone.NPC;

namespace NeverBeAlone.EditorTools
{
    /// <summary>
    /// One-click Editor utility to swap Anna's VRM model in the active scene while preserving
    /// all gameplay/AI components, NavMeshAgent tuning, AnimatorController, scene references,
    /// and 5 interactive touch hitboxes. Keeps the previous Anna disabled as a safe backup.
    /// </summary>
    public static class AnnaModelSwapEditor
    {
        private const string DefaultNewVrmPath = "Assets/_Project/Models/VRM/Anna 1.vrm";

        [MenuItem("Never Be Alone/Swap Anna Model (Anna 1.vrm)")]
        public static void SwapAnnaModel()
        {
            GameObject targetPrefab = ResolveTargetVrmPrefab(out string resolvedPath);
            if (targetPrefab == null)
            {
                EditorUtility.DisplayDialog(
                    "Không tìm thấy file VRM mới",
                    $"Không tìm thấy prefab VRM tại '{DefaultNewVrmPath}'.\n\n" +
                    "Bạn có thể chọn trực tiếp 1 file .vrm trong cửa sổ Project rồi bấm lại menu này.",
                    "OK");
                return;
            }

            GameObject oldAnna = FindCurrentAnnaInScene();
            if (oldAnna == null)
            {
                EditorUtility.DisplayDialog(
                    "Không tìm thấy Anna trong Scene",
                    "Hãy mở scene TestRoom có nhân vật Anna hiện tại trước khi đổi model.",
                    "OK");
                return;
            }

            GameObject newAnna = PrefabUtility.InstantiatePrefab(targetPrefab, oldAnna.scene) as GameObject;
            if (newAnna == null)
            {
                EditorUtility.DisplayDialog(
                    "Lỗi khởi tạo VRM",
                    $"Không thể tạo instance từ '{resolvedPath}'. Hãy kiểm tra xem UniVRM đã import xong file này chưa.",
                    "OK");
                return;
            }

            Undo.RegisterCreatedObjectUndo(newAnna, "Swap Anna VRM Model");

            // 1. Match transform, hierarchy placement, tag, and layer
            newAnna.name = "Anna";
            newAnna.transform.SetParent(oldAnna.transform.parent, false);
            newAnna.transform.SetSiblingIndex(oldAnna.transform.GetSiblingIndex());
            newAnna.transform.localPosition = oldAnna.transform.localPosition;
            newAnna.transform.localRotation = oldAnna.transform.localRotation;
            newAnna.transform.localScale = oldAnna.transform.localScale;
            newAnna.tag = oldAnna.tag;
            newAnna.layer = oldAnna.layer;

            // 2. Build old -> new object reference map
            Dictionary<UnityEngine.Object, UnityEngine.Object> referenceMap = new Dictionary<UnityEngine.Object, UnityEngine.Object>
            {
                [oldAnna] = newAnna,
                [oldAnna.transform] = newAnna.transform
            };

            // 3. Copy AnimatorController & applyRootMotion (keep the NEW model's Humanoid Avatar!)
            Animator oldAnimator = oldAnna.GetComponent<Animator>();
            Animator newAnimator = newAnna.GetComponent<Animator>();
            if (oldAnimator != null && newAnimator != null)
            {
                Undo.RecordObject(newAnimator, "Copy Animator Settings");
                newAnimator.runtimeAnimatorController = oldAnimator.runtimeAnimatorController;
                newAnimator.applyRootMotion = false;
                referenceMap[oldAnimator] = newAnimator;
            }

            // Map VRM/Humanoid/GLTF components without overwriting the new model's bones or VRM data,
            // and copy ONLY NavMeshAgent + NeverBeAlone gameplay/AI components.
            Component[] oldComponents = oldAnna.GetComponents<Component>();
            int copiedComponentCount = 0;

            foreach (Component oldComp in oldComponents)
            {
                if (oldComp == null || oldComp is Transform || oldComp is Animator)
                {
                    continue;
                }

                Type compType = oldComp.GetType();
                string ns = compType.Namespace ?? string.Empty;

                if (IsVrmRuntimeNamespace(ns))
                {
                    Component existingVrmComp = newAnna.GetComponent(compType);
                    if (existingVrmComp != null)
                    {
                        referenceMap[oldComp] = existingVrmComp;
                    }
                    continue;
                }

                bool shouldCopy = oldComp is UnityEngine.AI.NavMeshAgent ||
                                  ns.StartsWith("NeverBeAlone", StringComparison.Ordinal);
                if (!shouldCopy)
                {
                    continue;
                }

                Component newComp = newAnna.GetComponent(compType);
                ComponentUtility.CopyComponent(oldComp);
                if (newComp != null)
                {
                    ComponentUtility.PasteComponentValues(newComp);
                }
                else
                {
                    ComponentUtility.PasteComponentAsNew(newAnna);
                    newComp = newAnna.GetComponent(compType);
                }

                if (newComp != null)
                {
                    referenceMap[oldComp] = newComp;
                    copiedComponentCount++;
                }
            }

            // 4. Rewire all serialized ObjectReferences across the entire active scene
            int rewiredCount = RewireSceneReferences(oldAnna.scene, oldAnna.transform, referenceMap);

            // 5. Disable old Anna as a safe backup instead of deleting
            Undo.RecordObject(oldAnna, "Disable Previous Anna Backup");
            oldAnna.name = "Anna_Old_Backup";
            oldAnna.SetActive(false);

            // 6. Recreate the 5 touch hitboxes on the new model's Humanoid bones
            Selection.activeGameObject = newAnna;
            NeverBeAlone.Editor.CharacterHitboxSetupEditor.SetupHitboxesOnSelected();

            EditorUtility.SetDirty(newAnna);
            EditorSceneManager.MarkSceneDirty(oldAnna.scene);

            string summary =
                $"Đã đổi model Anna sang '{resolvedPath}'!\n\n" +
                $"- Đã chuyển {copiedComponentCount} component (NavMeshAgent, Movement, Hand, Expression, LookAt, Attention, AnimationDriver...)\n" +
                $"- Đã tự động nối lại {rewiredCount} tham chiếu trong Scene\n" +
                $"- Đã gắn lại 5 Hitbox chạm (Đầu, 2 Vai, 2 Tay) và AnimatorController\n" +
                $"- Model cũ được tắt tạm thành 'Anna_Old_Backup' (bạn có thể xóa sau khi test ổn)\n\n" +
                "Nhớ bấm Ctrl+S để lưu Scene rồi vào Play Mode test nhé!";

            Debug.Log("[AnnaModelSwapEditor] " + summary);
            EditorUtility.DisplayDialog("Đổi Model Anna Thành Công", summary, "OK");
        }

        private static GameObject ResolveTargetVrmPrefab(out string resolvedPath)
        {
            // If user explicitly selected a .vrm asset in the Project window, use that
            if (Selection.activeObject != null)
            {
                string selectedPath = AssetDatabase.GetAssetPath(Selection.activeObject);
                if (!string.IsNullOrEmpty(selectedPath) &&
                    selectedPath.EndsWith(".vrm", StringComparison.OrdinalIgnoreCase))
                {
                    GameObject selectedPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(selectedPath);
                    if (selectedPrefab != null)
                    {
                        resolvedPath = selectedPath;
                        return selectedPrefab;
                    }
                }
            }

            resolvedPath = DefaultNewVrmPath;
            return AssetDatabase.LoadAssetAtPath<GameObject>(DefaultNewVrmPath);
        }

        private static GameObject FindCurrentAnnaInScene()
        {
            NpcMovementController movement = UnityEngine.Object.FindAnyObjectByType<NpcMovementController>();
            if (movement != null)
            {
                return movement.gameObject;
            }

            CharacterIdlePose idlePose = UnityEngine.Object.FindAnyObjectByType<CharacterIdlePose>();
            return idlePose != null ? idlePose.gameObject : null;
        }

        private static int RewireSceneReferences(
            Scene scene,
            Transform oldAnnaRoot,
            Dictionary<UnityEngine.Object, UnityEngine.Object> referenceMap)
        {
            int rewiredCount = 0;
            GameObject[] roots = scene.GetRootGameObjects();

            foreach (GameObject root in roots)
            {
                if (root == oldAnnaRoot.gameObject)
                {
                    continue;
                }

                Component[] components = root.GetComponentsInChildren<Component>(true);
                foreach (Component comp in components)
                {
                    if (comp == null || comp is Transform)
                    {
                        continue;
                    }

                    string ns = comp.GetType().Namespace ?? string.Empty;
                    if (IsVrmRuntimeNamespace(ns))
                    {
                        continue;
                    }

                    SerializedObject so = new SerializedObject(comp);
                    SerializedProperty prop = so.GetIterator();
                    bool modified = false;

                    while (prop.NextVisible(true))
                    {
                        if (prop.propertyType != SerializedPropertyType.ObjectReference)
                        {
                            continue;
                        }

                        UnityEngine.Object currentRef = prop.objectReferenceValue;
                        if (currentRef == null)
                        {
                            continue;
                        }

                        if (referenceMap.TryGetValue(currentRef, out UnityEngine.Object mappedRef))
                        {
                            prop.objectReferenceValue = mappedRef;
                            modified = true;
                            rewiredCount++;
                        }
                        else if (currentRef is Transform oldBoneTransform &&
                                 oldBoneTransform != oldAnnaRoot &&
                                 oldBoneTransform.IsChildOf(oldAnnaRoot))
                        {
                            // Clear stale bone anchors (e.g. customHoldAnchor) so controller auto-resolves new VRM bones
                            prop.objectReferenceValue = null;
                            modified = true;
                            rewiredCount++;
                        }
                    }

                    if (modified)
                    {
                        so.ApplyModifiedProperties();
                        EditorUtility.SetDirty(comp);
                    }
                }
            }

            return rewiredCount;
        }

        private static bool IsVrmRuntimeNamespace(string ns)
        {
            return ns.StartsWith("UniVRM", StringComparison.OrdinalIgnoreCase) ||
                   ns.StartsWith("VRM", StringComparison.OrdinalIgnoreCase) ||
                   ns.StartsWith("UniHumanoid", StringComparison.OrdinalIgnoreCase) ||
                   ns.StartsWith("UniGLTF", StringComparison.OrdinalIgnoreCase);
        }
    }
}
