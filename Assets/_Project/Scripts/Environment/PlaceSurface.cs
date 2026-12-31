using UnityEngine;

namespace NeverBeAlone.Environment
{
    /// <summary>
    /// Marks a surface (e.g. table, desk, shelf) where the NPC can place held items.
    /// </summary>
    [DisallowMultipleComponent]
    public class PlaceSurface : MonoBehaviour
    {
        [SerializeField] private string surfaceId = "surface_id";
        [SerializeField] private string displayName = "Surface";
        [SerializeField] private Transform placePoint;

        public string SurfaceId => surfaceId;
        public string DisplayName => displayName;
        public Transform PlacePoint => placePoint != null ? placePoint : transform;

#if UNITY_EDITOR
        private void OnDrawGizmos()
        {
            Gizmos.color = new Color(1f, 0.65f, 0.15f, 0.9f);
            Gizmos.DrawWireCube(PlacePoint.position, new Vector3(0.2f, 0.04f, 0.2f));
        }
#endif
    }
}
