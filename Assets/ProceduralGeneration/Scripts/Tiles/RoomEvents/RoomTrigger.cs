using System;
using UnityEngine;
using UnityEngine.Events;

public enum RoomTriggerAction
{
    OpenDoors,
    ActivateObjects,
    CustomUnityEvent,
}

[Serializable]
public sealed class RoomTriggerSettings
{
    public RoomTriggerAction action;
    [Tooltip("Tag on the entering collider, its Rigidbody or a parent. Leave blank to accept anything.")]
    public string requiredTag = "Player";
    [Tooltip("Enable to run the action on subsequent trigger entries too.")]
    public bool repeatOnEnter;
    [Tooltip("Explicit doors to open. With no assigned doors, a generated trigger looks for Room Event Door components in its room prefab.")]
    public RoomEventDoor[] doors = Array.Empty<RoomEventDoor>();
    public GameObject[] objectsToActivate = Array.Empty<GameObject>();
    [Tooltip("Runs after the selected action. In Custom Unity Event mode this is the entire action.")]
    public UnityEvent onTriggered = new UnityEvent();
}

[DisallowMultipleComponent]
[AddComponentMenu("Procedural Generation/Room Trigger")]
public sealed class RoomTrigger : MonoBehaviour
{
    [SerializeField] private RoomTriggerSettings settings = new RoomTriggerSettings();
    [SerializeField, HideInInspector] private Transform room;
    private bool used;
    private bool invoking;

    public RoomTriggerSettings Settings => settings;

    public static RoomTrigger Create(Transform parent, Vector3 position, bool use3D)
    {
        var root = new GameObject("Room Trigger");
        root.transform.SetPositionAndRotation(position, Quaternion.identity);
        if (parent != null) root.transform.SetParent(parent, true);
        root.AddComponent<ExcludeFromGeneratedNavMesh>();
        if (use3D)
        {
            var collider = root.AddComponent<BoxCollider>();
            collider.isTrigger = true;
            collider.size = new Vector3(1f, 2f, 1f);
            collider.center = Vector3.up;
            var body = root.AddComponent<Rigidbody>();
            body.useGravity = false;
            body.isKinematic = true;
        }
        else
        {
            root.AddComponent<BoxCollider2D>().isTrigger = true;
            var body = root.AddComponent<Rigidbody2D>();
            body.bodyType = RigidbodyType2D.Kinematic;
            body.useFullKinematicContacts = true;
        }
        return root.AddComponent<RoomTrigger>();
    }

    public void Configure(RoomTriggerSettings configuration, Transform generatedRoom)
    {
        settings = configuration ?? new RoomTriggerSettings();
        room = generatedRoom;
    }

    private void OnTriggerEnter(Collider other) => TryActivate(other.transform);
    private void OnTriggerEnter2D(Collider2D other) => TryActivate(other.transform);

    private void TryActivate(Transform entrant)
    {
        if (string.IsNullOrWhiteSpace(settings.requiredTag))
        {
            Activate();
            return;
        }
        for (Transform current = entrant; current != null; current = current.parent)
        {
            if (current.tag != settings.requiredTag) continue;
            Activate();
            return;
        }
    }

    public void Activate()
    {
        if (!isActiveAndEnabled || invoking || (used && !settings.repeatOnEnter)) return;
        used = true;
        invoking = true;
        try
        {
            switch (settings.action)
            {
                case RoomTriggerAction.OpenDoors:
                    OpenDoors();
                    break;
                case RoomTriggerAction.ActivateObjects:
                    foreach (var target in settings.objectsToActivate ?? Array.Empty<GameObject>())
                        if (target != null) target.SetActive(true);
                    break;
            }
            settings.onTriggered?.Invoke();
        }
        finally
        {
            invoking = false;
        }
    }

    public void ResetActivation() => used = false;

    private void OpenDoors()
    {
        bool assigned = false;
        foreach (var door in settings.doors ?? Array.Empty<RoomEventDoor>())
        {
            if (door == null) continue;
            door.Open();
            assigned = true;
        }
        if (assigned || room == null) return;
        foreach (var door in room.GetComponentsInChildren<RoomEventDoor>(true)) door.Open();
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.25f, 0.9f, 0.65f);
        Gizmos.matrix = transform.localToWorldMatrix;
        if (TryGetComponent(out BoxCollider box)) Gizmos.DrawWireCube(box.center, box.size);
        if (TryGetComponent(out BoxCollider2D box2D)) Gizmos.DrawWireCube(box2D.offset, box2D.size);
    }
}
