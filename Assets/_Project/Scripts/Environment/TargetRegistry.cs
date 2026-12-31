using System.Collections.Generic;
using UnityEngine;

namespace NeverBeAlone.Environment
{
    /// <summary>
    /// Scene-scoped registry mapping targetId strings to InteractionTarget instances.
    /// </summary>
    [DisallowMultipleComponent]
    public class TargetRegistry : MonoBehaviour
    {
        [SerializeField] private bool autoCollectInAwake = true;

        private readonly Dictionary<string, InteractionTarget> _targets = new Dictionary<string, InteractionTarget>();

        private void Awake()
        {
            if (autoCollectInAwake)
            {
                RebuildRegistry();
            }
        }

        public void RebuildRegistry()
        {
            _targets.Clear();
            InteractionTarget[] found = FindObjectsByType<InteractionTarget>(FindObjectsSortMode.None);
            foreach (InteractionTarget target in found)
            {
                Register(target);
            }
        }

        public bool Register(InteractionTarget target)
        {
            if (target == null || string.IsNullOrWhiteSpace(target.TargetId))
            {
                Debug.LogWarning("[TargetRegistry] Bỏ qua InteractionTarget null hoặc targetId rỗng.");
                return false;
            }

            if (_targets.TryGetValue(target.TargetId, out InteractionTarget existing) && existing != target)
            {
                Debug.LogWarning($"[TargetRegistry] Trùng targetId '{target.TargetId}' giữa '{existing.name}' và '{target.name}'.");
                return false;
            }

            _targets[target.TargetId] = target;
            return true;
        }

        public void Unregister(InteractionTarget target)
        {
            if (target == null || string.IsNullOrWhiteSpace(target.TargetId))
            {
                return;
            }

            if (_targets.TryGetValue(target.TargetId, out InteractionTarget existing) && existing == target)
            {
                _targets.Remove(target.TargetId);
            }
        }

        public bool TryGetTarget(string targetId, out InteractionTarget target)
        {
            if (string.IsNullOrWhiteSpace(targetId))
            {
                target = null;
                return false;
            }

            return _targets.TryGetValue(targetId, out target);
        }

        public IReadOnlyCollection<string> GetAllTargetIds()
        {
            return _targets.Keys;
        }
    }
}
