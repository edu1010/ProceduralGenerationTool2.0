using UnityEngine;

[DisallowMultipleComponent]
[AddComponentMenu("Procedural Generation/Room Event Door")]
public sealed class RoomEventDoor : MonoBehaviour
{
    [Tooltip("A separate GameObject that contains the door panel and its blocking colliders.")]
    public GameObject closedPanel;

    public void Open() => SetClosed(false);
    public void Close() => SetClosed(true);

    private void SetClosed(bool closed)
    {
        if (closedPanel != null && !transform.IsChildOf(closedPanel.transform))
            closedPanel.SetActive(closed);
    }
}
