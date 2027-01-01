using UnityEngine;

namespace ProceduralGenerationTool.ManualRooms
{
    [DisallowMultipleComponent, RequireComponent(typeof(RoomEventDoor))]
    [AddComponentMenu("")]
    public sealed class ManualTriggerGate : MonoBehaviour
    {
        [SerializeField, HideInInspector] private ManualRoomDoor slot;
        [SerializeField, HideInInspector] private GameObject fallbackPanel;

        public ManualRoomDoor Slot { get => slot; set => slot = value; }
        public GameObject FallbackPanel { get => fallbackPanel; set => fallbackPanel = value; }
    }
}
