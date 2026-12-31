using UnityEngine;

namespace NeverBeAlone.Interaction
{
    public enum TouchZone
    {
        Head,
        LeftShoulder,
        RightShoulder,
        LeftHand,
        RightHand,
        Torso
    }

    /// <summary>
    /// Marks a trigger collider attached to a character bone as a direct interaction hitbox.
    /// Tap/swipe detection and event routing will be handled separately in Phase 5.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Collider))]
    public class CharacterHitboxZone : MonoBehaviour
    {
        [SerializeField] private TouchZone zone = TouchZone.Head;
        [SerializeField] private Transform characterRoot;

        public TouchZone Zone => zone;
        public Transform CharacterRoot => characterRoot;

        public void Initialize(TouchZone targetZone, Transform ownerRoot)
        {
            zone = targetZone;
            characterRoot = ownerRoot;

            Collider col = GetComponent<Collider>();
            if (col != null)
            {
                col.isTrigger = true;
            }
        }

        private void OnValidate()
        {
            Collider col = GetComponent<Collider>();
            if (col != null && !col.isTrigger)
            {
                col.isTrigger = true;
            }
        }

#if UNITY_EDITOR
        private void OnDrawGizmosSelected()
        {
            DrawZoneGizmo(0.45f);
        }

        private void OnDrawGizmos()
        {
            DrawZoneGizmo(0.22f);
        }

        private void DrawZoneGizmo(float alpha)
        {
            SphereCollider sphere = GetComponent<SphereCollider>();
            if (sphere == null)
            {
                return;
            }

            Color c = GetZoneColor(zone);
            c.a = alpha;
            Gizmos.color = c;
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawSphere(sphere.center, sphere.radius);
            c.a = Mathf.Min(1f, alpha + 0.45f);
            Gizmos.color = c;
            Gizmos.DrawWireSphere(sphere.center, sphere.radius);
        }

        private static Color GetZoneColor(TouchZone targetZone)
        {
            switch (targetZone)
            {
                case TouchZone.Head: return new Color(1f, 0.85f, 0.2f);
                case TouchZone.LeftShoulder:
                case TouchZone.RightShoulder: return new Color(0.3f, 0.8f, 1f);
                case TouchZone.LeftHand:
                case TouchZone.RightHand: return new Color(0.4f, 1f, 0.55f);
                default: return new Color(1f, 0.55f, 0.75f);
            }
        }
#endif
    }
}
