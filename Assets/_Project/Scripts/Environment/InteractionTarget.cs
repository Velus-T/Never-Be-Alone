using UnityEngine;

namespace NeverBeAlone.Environment
{
    /// <summary>
    /// Marks a room location, surface, or landmark that the NPC can navigate to by ID,
    /// with an optional focal point to face upon arrival.
    /// </summary>
    [DisallowMultipleComponent]
    public class InteractionTarget : MonoBehaviour
    {
        [SerializeField] private string targetId = "target_id";
        [SerializeField] private string displayName = "Target";
        [SerializeField] private Transform standPoint;
        [SerializeField] private Transform lookAtPoint;
        [SerializeField, Min(0.1f)] private float stoppingDistance = 0.25f;

        public string TargetId => targetId;
        public string DisplayName => displayName;
        public Transform StandPoint => standPoint != null ? standPoint : transform;
        public Transform LookAtPoint => lookAtPoint;
        public float StoppingDistance => stoppingDistance;

        public void Configure(string id, string label, Transform customStandPoint = null, float stopDist = 0.25f, Transform customLookAt = null)
        {
            targetId = id;
            displayName = label;
            standPoint = customStandPoint;
            lookAtPoint = customLookAt;
            stoppingDistance = Mathf.Max(0.1f, stopDist);
        }

#if UNITY_EDITOR
        private void OnDrawGizmos()
        {
            Vector3 pos = StandPoint.position;
            Gizmos.color = new Color(0.2f, 0.9f, 1f, 0.85f);
            Gizmos.DrawWireSphere(pos, stoppingDistance);
            Gizmos.DrawLine(pos, pos + Vector3.up * 0.5f);

            if (lookAtPoint != null)
            {
                Gizmos.color = new Color(1f, 0.85f, 0.3f, 0.75f);
                Gizmos.DrawLine(pos + Vector3.up * 0.25f, lookAtPoint.position);
            }
        }
#endif
    }
}
