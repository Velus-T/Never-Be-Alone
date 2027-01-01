using UnityEngine;
using UniVRM10;

namespace NeverBeAlone.Character
{
    /// <summary>
    /// Controls the target transform for VRM 1.0 LookAt tracking.
    /// Defaults to Camera.main when no explicit target is assigned.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Vrm10Instance))]
    public class CharacterLookAtController : MonoBehaviour
    {
        [SerializeField] private Transform defaultTarget;
        [SerializeField] private bool fallbackToMainCamera = true;

        private Vrm10Instance _vrmInstance;

        private void Awake()
        {
            _vrmInstance = GetComponent<Vrm10Instance>();
        }

        private void Start()
        {
            ApplyDefaultTarget();
        }

        public void SetLookAtTarget(Transform target)
        {
            if (_vrmInstance == null)
            {
                return;
            }

            _vrmInstance.LookAtTargetType = VRM10ObjectLookAt.LookAtTargetTypes.SpecifiedTransform;
            _vrmInstance.LookAtTarget = target;
        }

        public void ResetToDefaultTarget()
        {
            ApplyDefaultTarget();
        }

        public void ClearLookAtTarget()
        {
            if (_vrmInstance == null)
            {
                return;
            }

            _vrmInstance.LookAtTarget = null;
        }

        private void ApplyDefaultTarget()
        {
            if (defaultTarget != null)
            {
                SetLookAtTarget(defaultTarget);
            }
            else if (fallbackToMainCamera && Camera.main != null)
            {
                SetLookAtTarget(Camera.main.transform);
            }
        }
    }
}
