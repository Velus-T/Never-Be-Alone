using UnityEditor;
using UnityEngine;
using NeverBeAlone.Interaction;

namespace NeverBeAlone.Editor
{
    public static class CharacterHitboxSetupEditor
    {
        private struct HitboxSpec
        {
            public readonly string Name;
            public readonly HumanBodyBones Bone;
            public readonly TouchZone Zone;
            public readonly Vector3 LocalCenter;
            public readonly float Radius;

            public HitboxSpec(string name, HumanBodyBones bone, TouchZone zone, Vector3 localCenter, float radius)
            {
                Name = name;
                Bone = bone;
                Zone = zone;
                LocalCenter = localCenter;
                Radius = radius;
            }
        }

        private static HitboxSpec[] GetDefaultSpecs()
        {
            return new[]
            {
                new HitboxSpec("Hitbox_Head", HumanBodyBones.Head, TouchZone.Head, new Vector3(0f, 0.11f, 0.01f), 0.135f),
                new HitboxSpec("Hitbox_LeftShoulder", HumanBodyBones.LeftShoulder, TouchZone.LeftShoulder, new Vector3(0f, 0.02f, 0f), 0.085f),
                new HitboxSpec("Hitbox_RightShoulder", HumanBodyBones.RightShoulder, TouchZone.RightShoulder, new Vector3(0f, 0.02f, 0f), 0.085f),
                new HitboxSpec("Hitbox_LeftHand", HumanBodyBones.LeftHand, TouchZone.LeftHand, new Vector3(0f, 0.03f, 0f), 0.075f),
                new HitboxSpec("Hitbox_RightHand", HumanBodyBones.RightHand, TouchZone.RightHand, new Vector3(0f, 0.03f, 0f), 0.075f)
            };
        }

        [MenuItem("Never Be Alone/Setup Character Hitboxes")]
        public static void SetupHitboxesOnSelected()
        {
            GameObject selected = Selection.activeGameObject;
            if (selected == null)
            {
                EditorUtility.DisplayDialog("Setup Hitboxes", "Hãy chọn root GameObject nhân vật (ví dụ: Anna) trong Hierarchy trước.", "OK");
                return;
            }

            Animator animator = selected.GetComponent<Animator>();
            if (animator == null || !animator.isHuman)
            {
                EditorUtility.DisplayDialog("Setup Hitboxes", $"'{selected.name}' chưa có Animator Humanoid hợp lệ.", "OK");
                return;
            }

            int createdCount = 0;
            int skippedCount = 0;

            foreach (HitboxSpec spec in GetDefaultSpecs())
            {
                Transform bone = animator.GetBoneTransform(spec.Bone);
                if (bone == null)
                {
                    Debug.LogWarning($"[HitboxSetup] Không tìm thấy xương {spec.Bone} trên '{selected.name}'.");
                    continue;
                }

                Transform existing = bone.Find(spec.Name);
                if (existing != null)
                {
                    skippedCount++;
                    continue;
                }

                GameObject hitboxGo = new GameObject(spec.Name);
                Undo.RegisterCreatedObjectUndo(hitboxGo, $"Create {spec.Name}");
                hitboxGo.transform.SetParent(bone, false);
                hitboxGo.transform.localPosition = Vector3.zero;
                hitboxGo.transform.localRotation = Quaternion.identity;

                SphereCollider sphere = hitboxGo.AddComponent<SphereCollider>();
                sphere.center = spec.LocalCenter;
                sphere.radius = spec.Radius;
                sphere.isTrigger = true;

                CharacterHitboxZone zoneComponent = hitboxGo.AddComponent<CharacterHitboxZone>();
                zoneComponent.Initialize(spec.Zone, selected.transform);

                createdCount++;
            }

            if (createdCount > 0)
            {
                UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(selected.scene);
            }

            Debug.Log($"[HitboxSetup] Hoàn tất trên '{selected.name}': tạo mới {createdCount}, bỏ qua {skippedCount} hitbox đã tồn tại.");
        }
    }
}
