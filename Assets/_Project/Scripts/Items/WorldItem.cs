using UnityEngine;

namespace NeverBeAlone.Items
{
    /// <summary>
    /// Runtime identity and state owner for a physical item instance in the scene.
    /// Controls Rigidbody and Collider cleanly across InWorld, Held, and Equipped states.
    /// </summary>
    [DisallowMultipleComponent]
    public class WorldItem : MonoBehaviour
    {
        [SerializeField] private ItemDefinition definition;
        [SerializeField] private string overrideItemId;
        [SerializeField] private ItemState initialState = ItemState.InWorld;
        [SerializeField] private string initialLocationId = "room";

        [Header("Runtime Condition (AI Readable)")]
        [SerializeField] private string conditionStatus = string.Empty;
        [SerializeField, Range(0f, 1f)] private float conditionLevel = 1f;
        [SerializeField] private string fallbackAppearance = string.Empty;
        [SerializeField] private string fallbackFunction = string.Empty;

        private Rigidbody _rigidbody;
        private Collider[] _colliders;
        private ItemState _state;
        private string _currentHolder = string.Empty;
        private string _currentLocationId = string.Empty;

        public ItemDefinition Definition => definition;
        public string ItemId => !string.IsNullOrWhiteSpace(overrideItemId)
            ? overrideItemId
            : (definition != null ? definition.ItemId : gameObject.name);
        public string DisplayName => definition != null ? definition.DisplayName : gameObject.name;
        public ItemType ItemType => definition != null ? definition.Type : ItemType.Prop;
        public EquipmentSlot Slot => definition != null ? definition.Slot : EquipmentSlot.None;
        public ItemState State => _state;
        public string CurrentHolder => _currentHolder;
        public string CurrentLocationId => _currentLocationId;

        public string Appearance => !string.IsNullOrWhiteSpace(fallbackAppearance)
            ? fallbackAppearance
            : (definition != null ? definition.Appearance : string.Empty);

        public string FunctionDescription => !string.IsNullOrWhiteSpace(fallbackFunction)
            ? fallbackFunction
            : (definition != null ? definition.FunctionDescription : string.Empty);

        public string ConditionStatus => !string.IsNullOrWhiteSpace(conditionStatus)
            ? conditionStatus
            : (definition != null && !string.IsNullOrWhiteSpace(definition.DefaultConditionStatus)
                ? definition.DefaultConditionStatus
                : "bình thường");

        public float ConditionLevel => conditionLevel;

        public bool CanBePickedUp => _state == ItemState.InWorld;

        public void SetCondition(string status, float level)
        {
            conditionStatus = status;
            conditionLevel = Mathf.Clamp01(level);
        }

        private void Awake()
        {
            _rigidbody = GetComponent<Rigidbody>();
            _colliders = GetComponentsInChildren<Collider>(true);
            _state = initialState;
            _currentLocationId = initialLocationId;
            if (definition != null && string.IsNullOrWhiteSpace(conditionStatus))
            {
                conditionStatus = definition.DefaultConditionStatus;
                conditionLevel = definition.DefaultConditionLevel;
            }
            ApplyPhysicsForState(_state);
        }

        public void SetHeldByNpc(Transform handAnchor, string npcHolderId = "npc_anna")
        {
            _state = ItemState.HeldByNpc;
            _currentHolder = npcHolderId;
            _currentLocationId = npcHolderId;

            ApplyPhysicsForState(_state);
            transform.SetParent(handAnchor, false);
            transform.localPosition = Vector3.zero;
            transform.localRotation = Quaternion.identity;
        }

        public void SetHeldByPlayer(Transform playerAnchor, string playerHolderId = "player")
        {
            _state = ItemState.HeldByPlayer;
            _currentHolder = playerHolderId;
            _currentLocationId = playerHolderId;

            ApplyPhysicsForState(_state);
            if (playerAnchor != null)
            {
                transform.SetParent(playerAnchor, false);
                transform.localPosition = Vector3.zero;
                transform.localRotation = Quaternion.identity;
            }
            else
            {
                transform.SetParent(null, true);
            }
        }

        public void PlaceInWorld(Vector3 worldPosition, Quaternion worldRotation, string locationId, Transform parent = null)
        {
            _state = ItemState.InWorld;
            _currentHolder = string.Empty;
            _currentLocationId = locationId;

            transform.SetParent(parent, true);
            transform.SetPositionAndRotation(worldPosition, worldRotation);
            ApplyPhysicsForState(_state);
        }

        public void SetEquipped(Transform boneAnchor, Vector3 localPosition, Vector3 localEulerAngles, string holderId = "npc_anna")
        {
            _state = ItemState.Equipped;
            _currentHolder = holderId;
            _currentLocationId = $"{holderId}:{Slot}";

            ApplyPhysicsForState(_state);
            transform.SetParent(boneAnchor, false);
            transform.localPosition = localPosition;
            transform.localRotation = Quaternion.Euler(localEulerAngles);
        }

        private void ApplyPhysicsForState(ItemState targetState)
        {
            bool enableWorldPhysics = targetState == ItemState.InWorld;

            if (_rigidbody != null)
            {
                if (!enableWorldPhysics && !_rigidbody.isKinematic)
                {
                    _rigidbody.linearVelocity = Vector3.zero;
                    _rigidbody.angularVelocity = Vector3.zero;
                }

                _rigidbody.isKinematic = !enableWorldPhysics;
                _rigidbody.useGravity = enableWorldPhysics;
            }

            if (_colliders != null)
            {
                foreach (Collider col in _colliders)
                {
                    if (col != null)
                    {
                        col.enabled = enableWorldPhysics;
                    }
                }
            }
        }
    }
}
