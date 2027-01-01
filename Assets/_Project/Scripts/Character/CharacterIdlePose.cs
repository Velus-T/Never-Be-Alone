using UnityEngine;
using UnityEngine.AI;

namespace NeverBeAlone.Character
{
    /// <summary>
    /// Temporary procedural idle + simple walk cycle used while no AnimatorController is assigned yet.
    /// Automatically yields when a real AnimatorController (Mixamo/Blender) is attached.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Animator))]
    public class CharacterIdlePose : MonoBehaviour
    {
        [Header("Arm Relaxation (Degrees)")]
        [SerializeField, Range(0f, 85f)] private float upperArmDownAngle = 60f;
        [SerializeField, Range(0f, 30f)] private float elbowBendAngle = 10f;

        [Header("Breathing")]
        [SerializeField] private float breathingSpeed = 1.6f;
        [SerializeField] private float chestBreathAngle = 1.8f;
        [SerializeField] private float armBreathAngle = 1.2f;

        [Header("Procedural Walk (Temporary)")]
        [SerializeField] private bool enableProceduralWalk = true;
        [SerializeField] private float walkFrequency = 7.5f;
        [SerializeField] private float legSwingAngle = 26f;
        [SerializeField] private float kneeBendAngle = 24f;
        [SerializeField] private float armSwingAngle = 16f;
        [SerializeField] private float bodyBobHeight = 0.025f;

        private Animator _animator;
        private NavMeshAgent _navAgent;

        private Transform _hips;
        private Transform _chest;
        private Transform _leftUpperArm;
        private Transform _rightUpperArm;
        private Transform _leftLowerArm;
        private Transform _rightLowerArm;
        private Transform _leftUpperLeg;
        private Transform _rightUpperLeg;
        private Transform _leftLowerLeg;
        private Transform _rightLowerLeg;

        private Vector3 _hipsRestPos;
        private Quaternion _chestRest;
        private Quaternion _leftUpperArmRest;
        private Quaternion _rightUpperArmRest;
        private Quaternion _leftLowerArmRest;
        private Quaternion _rightLowerArmRest;
        private Quaternion _leftUpperLegRest;
        private Quaternion _rightUpperLegRest;
        private Quaternion _leftLowerLegRest;
        private Quaternion _rightLowerLegRest;

        private float _walkBlend;
        private float _walkPhase;
        private bool _bonesCached;

        private void Awake()
        {
            _animator = GetComponent<Animator>();
            _navAgent = GetComponent<NavMeshAgent>();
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

            float speed = enableProceduralWalk && _navAgent != null && _navAgent.isOnNavMesh
                ? _navAgent.velocity.magnitude
                : 0f;

            float targetBlend = Mathf.Clamp01(speed / 0.8f);
            _walkBlend = Mathf.MoveTowards(_walkBlend, targetBlend, Time.deltaTime * 6f);

            if (_walkBlend > 0.01f)
            {
                _walkPhase += Time.deltaTime * walkFrequency * Mathf.Lerp(0.6f, 1.15f, _walkBlend);
            }

            float breath = Mathf.Sin(Time.time * breathingSpeed);
            float stride = Mathf.Sin(_walkPhase) * _walkBlend;
            float leftKnee = Mathf.Max(0f, -Mathf.Cos(_walkPhase)) * _walkBlend;
            float rightKnee = Mathf.Max(0f, Mathf.Cos(_walkPhase)) * _walkBlend;

            if (_leftUpperArm != null)
            {
                float zAngle = upperArmDownAngle - breath * armBreathAngle;
                float xSwing = -stride * armSwingAngle;
                _leftUpperArm.localRotation = _leftUpperArmRest * Quaternion.Euler(xSwing, 0f, zAngle);
            }

            if (_rightUpperArm != null)
            {
                float zAngle = -(upperArmDownAngle - breath * armBreathAngle);
                float xSwing = stride * armSwingAngle;
                _rightUpperArm.localRotation = _rightUpperArmRest * Quaternion.Euler(xSwing, 0f, zAngle);
            }

            if (_leftLowerArm != null)
            {
                _leftLowerArm.localRotation = _leftLowerArmRest * Quaternion.Euler(0f, elbowBendAngle, 0f);
            }

            if (_rightLowerArm != null)
            {
                _rightLowerArm.localRotation = _rightLowerArmRest * Quaternion.Euler(0f, -elbowBendAngle, 0f);
            }

            if (_leftUpperLeg != null)
            {
                _leftUpperLeg.localRotation = _leftUpperLegRest * Quaternion.Euler(stride * legSwingAngle, 0f, 0f);
            }

            if (_rightUpperLeg != null)
            {
                _rightUpperLeg.localRotation = _rightUpperLegRest * Quaternion.Euler(-stride * legSwingAngle, 0f, 0f);
            }

            if (_leftLowerLeg != null)
            {
                _leftLowerLeg.localRotation = _leftLowerLegRest * Quaternion.Euler(leftKnee * kneeBendAngle, 0f, 0f);
            }

            if (_rightLowerLeg != null)
            {
                _rightLowerLeg.localRotation = _rightLowerLegRest * Quaternion.Euler(rightKnee * kneeBendAngle, 0f, 0f);
            }

            if (_hips != null)
            {
                float bob = Mathf.Abs(Mathf.Sin(_walkPhase)) * bodyBobHeight * _walkBlend;
                _hips.localPosition = _hipsRestPos + new Vector3(0f, bob, 0f);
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

            _hips = _animator.GetBoneTransform(HumanBodyBones.Hips);
            _chest = _animator.GetBoneTransform(HumanBodyBones.Chest);
            _leftUpperArm = _animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            _rightUpperArm = _animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
            _leftLowerArm = _animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
            _rightLowerArm = _animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
            _leftUpperLeg = _animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
            _rightUpperLeg = _animator.GetBoneTransform(HumanBodyBones.RightUpperLeg);
            _leftLowerLeg = _animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
            _rightLowerLeg = _animator.GetBoneTransform(HumanBodyBones.RightLowerLeg);

            if (_hips != null) _hipsRestPos = _hips.localPosition;
            if (_chest != null) _chestRest = _chest.localRotation;
            if (_leftUpperArm != null) _leftUpperArmRest = _leftUpperArm.localRotation;
            if (_rightUpperArm != null) _rightUpperArmRest = _rightUpperArm.localRotation;
            if (_leftLowerArm != null) _leftLowerArmRest = _leftLowerArm.localRotation;
            if (_rightLowerArm != null) _rightLowerArmRest = _rightLowerArm.localRotation;
            if (_leftUpperLeg != null) _leftUpperLegRest = _leftUpperLeg.localRotation;
            if (_rightUpperLeg != null) _rightUpperLegRest = _rightUpperLeg.localRotation;
            if (_leftLowerLeg != null) _leftLowerLegRest = _leftLowerLeg.localRotation;
            if (_rightLowerLeg != null) _rightLowerLegRest = _rightLowerLeg.localRotation;

            _bonesCached = true;
        }
    }
}
