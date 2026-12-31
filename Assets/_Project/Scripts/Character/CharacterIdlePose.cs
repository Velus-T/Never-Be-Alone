using UnityEngine;

namespace NeverBeAlone.Character
{
    /// <summary>
    /// Temporary procedural idle pose (relaxed arms + gentle breathing) used while no
    /// AnimatorController is assigned yet. Automatically yields when a real Controller is present.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Animator))]
    public class CharacterIdlePose : MonoBehaviour
    {
        [Header("Arm Relaxation (Degrees)")]
        [SerializeField, Range(0f, 85f)] private float upperArmDownAngle = 68f;
        [SerializeField, Range(0f, 30f)] private float elbowBendAngle = 10f;

        [Header("Breathing")]
        [SerializeField] private float breathingSpeed = 1.6f;
        [SerializeField] private float chestBreathAngle = 1.8f;
        [SerializeField] private float armBreathAngle = 1.2f;

        private Animator _animator;
        private Transform _leftUpperArm;
        private Transform _rightUpperArm;
        private Transform _leftLowerArm;
        private Transform _rightLowerArm;
        private Transform _chest;

        private Quaternion _leftUpperArmRest;
        private Quaternion _rightUpperArmRest;
        private Quaternion _leftLowerArmRest;
        private Quaternion _rightLowerArmRest;
        private Quaternion _chestRest;
        private bool _bonesCached;

        private void Awake()
        {
            _animator = GetComponent<Animator>();
            CacheBones();
        }

        private void LateUpdate()
        {
            if (!_bonesCached || _animator == null)
            {
                return;
            }

            // Yield automatically once a real AnimatorController is configured.
            if (_animator.runtimeAnimatorController != null)
            {
                return;
            }

            float breath = Mathf.Sin(Time.time * breathingSpeed);

            if (_leftUpperArm != null)
            {
                float zAngle = upperArmDownAngle - breath * armBreathAngle;
                _leftUpperArm.localRotation = _leftUpperArmRest * Quaternion.Euler(0f, 0f, zAngle);
            }

            if (_rightUpperArm != null)
            {
                float zAngle = -(upperArmDownAngle - breath * armBreathAngle);
                _rightUpperArm.localRotation = _rightUpperArmRest * Quaternion.Euler(0f, 0f, zAngle);
            }

            if (_leftLowerArm != null)
            {
                _leftLowerArm.localRotation = _leftLowerArmRest * Quaternion.Euler(0f, elbowBendAngle, 0f);
            }

            if (_rightLowerArm != null)
            {
                _rightLowerArm.localRotation = _rightLowerArmRest * Quaternion.Euler(0f, -elbowBendAngle, 0f);
            }

            if (_chest != null)
            {
                _chest.localRotation = _chestRest * Quaternion.Euler(breath * chestBreathAngle, 0f, 0f);
            }
        }

        private void CacheBones()
        {
            if (_animator == null || !_animator.isHuman)
            {
                return;
            }

            _leftUpperArm = _animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            _rightUpperArm = _animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
            _leftLowerArm = _animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
            _rightLowerArm = _animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
            _chest = _animator.GetBoneTransform(HumanBodyBones.Chest);

            if (_leftUpperArm != null) _leftUpperArmRest = _leftUpperArm.localRotation;
            if (_rightUpperArm != null) _rightUpperArmRest = _rightUpperArm.localRotation;
            if (_leftLowerArm != null) _leftLowerArmRest = _leftLowerArm.localRotation;
            if (_rightLowerArm != null) _rightLowerArmRest = _rightLowerArm.localRotation;
            if (_chest != null) _chestRest = _chest.localRotation;

            _bonesCached = true;
        }
    }
}
