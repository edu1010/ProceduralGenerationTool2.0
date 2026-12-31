using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>A physical corridor between two rooms of the Connected Rooms generator.</summary>
public class CorridorData : MonoBehaviour
{
   [SerializeField] private IndependentRoom _startRoom;
   [SerializeField] private IndependentRoom _roomToConect;
   [Tooltip("Grid cell (x, z) of the door in the start room.")]
   [SerializeField] private Vector2Int _startDoor;
   [Tooltip("Grid cell (x, z) of the door in the connected room.")]
   [SerializeField] private Vector2Int _targetDoor;
   [Tooltip("Corridor cells (x, z) from the start door to the target door, doors excluded.")]
   [SerializeField] private List<Vector2Int> _cells = new List<Vector2Int>();

    public Vector2Int StartDoor => _startDoor;
    public Vector2Int TargetDoor => _targetDoor;
    public IReadOnlyList<Vector2Int> Cells => _cells;
    public int Length => _cells.Count;

    public IndependentRoom GetStartRoom()
    {
        return _startRoom;
    }
    public void SetStarRoom(IndependentRoom value)
    {
        if (_startRoom!=null &&_startRoom.corridorConectedToThisRoom.Contains(this))
        {
            _startRoom.corridorConectedToThisRoom.Remove(this);
        }
        _startRoom = value;
        if (_startRoom != null && !_startRoom.corridorConectedToThisRoom.Contains(this))
            _startRoom.corridorConectedToThisRoom.Add(this);
    }
    public IndependentRoom GetRoomToConect()
    {
        return _roomToConect;
    }
    public void SetRoomToConect(IndependentRoom value)
    {
        if (_roomToConect != null &&_roomToConect.corridorConectedToThisRoom.Contains(this))
        {
            _roomToConect.corridorConectedToThisRoom.Remove(this);
        }
        _roomToConect = value;
        if (_roomToConect != null && !_roomToConect.corridorConectedToThisRoom.Contains(this))
            _roomToConect.corridorConectedToThisRoom.Add(this);
    }

    /// <summary>Stores the door cells and corridor cells of the route (for debugging and integrations).</summary>
    public void SetRoute(Nodo startDoor, Nodo targetDoor, List<Nodo> cells)
    {
        _startDoor = startDoor != null ? new Vector2Int(startDoor.x, startDoor.z) : Vector2Int.zero;
        _targetDoor = targetDoor != null ? new Vector2Int(targetDoor.x, targetDoor.z) : Vector2Int.zero;
        _cells.Clear();
        if (cells == null) return;
        foreach (Nodo n in cells)
        {
            if (n != null)
                _cells.Add(new Vector2Int(n.x, n.z));
        }
    }

    /// <summary>True if this corridor links <paramref name="a"/> and <paramref name="b"/> (in either direction).</summary>
    public bool Connects(IndependentRoom a, IndependentRoom b)
    {
        return (_startRoom == a && _roomToConect == b) || (_startRoom == b && _roomToConect == a);
    }
}
