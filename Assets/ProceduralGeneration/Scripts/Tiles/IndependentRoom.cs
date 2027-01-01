using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;
[ExecuteAlways]
public class IndependentRoom : MonoBehaviour
{

    public Guid Id= Guid.NewGuid();
    private List<Nodo> _walls =new List<Nodo>();
    private List<Nodo> _floor =new List<Nodo>();
    private List<Nodo> _corner =new List<Nodo>();

    public List<CorridorData> corridorConectedToThisRoom= new List<CorridorData>();
    public List<TeleportStruct> portalsData = new List<TeleportStruct>();
    public RoomEventController roomEventController;
    [SerializeField, HideInInspector] private GridGenerator sourceGrid;
    [SerializeField, HideInInspector] private RandomRoomPlacementManager owner;
    internal GridGenerator SourceGrid => sourceGrid;
    internal RandomRoomPlacementManager Owner => owner;

    internal void Register(GridGenerator grid, RandomRoomPlacementManager manager)
    {
        sourceGrid = grid;
        owner = manager;
        RandomRoomPlacementManager.OnAddRoom?.Invoke(this);
    }

    private void OnEnable()
    {
        if (sourceGrid != null) RandomRoomPlacementManager.OnAddRoom?.Invoke(this);
        if(roomEventController == null)
        {
            roomEventController = gameObject.AddComponent<RoomEventController>();
            roomEventController.independentRoom = this;
        }
    }
    private void Start()
    {
        
    }

    bool _destroidByEditor = true;
    bool _Died=false;
    bool _OnDestroyCall=false;
    public void DestroyRoom()
    {
        if (_Died) { return; }
        _Died=true;
        _destroidByEditor = false;
        foreach (var nodo in _walls)
        {
            nodo.Reset();
        }
        foreach (var nodo in _floor)
        {
            nodo.Reset();
        }
        foreach (var nodo in _corner)
        {
            nodo.Reset();
        }
        if(!_OnDestroyCall)
            DestroyImmediate(gameObject);
    }
    private void OnDestroy()
    {
        if (_destroidByEditor)
        {
            _OnDestroyCall=true;
            DestroyRoom();
        }
        _Died = true;
        RandomRoomPlacementManager.OnDeleteRoom?.Invoke(this);
    }
    
    public void AddWall(Nodo wall)
    {
        _walls.Add(wall);
    }

    public void AddFloor(Nodo floor)
    {
        _floor.Add(floor);
    }

    public void AddCorner(Nodo corner)
    {
        _corner.Add(corner);
    }
    
    
    public List<Nodo> GetWalls()
    {
        return _walls;
    }

    public List<Nodo> GetFloor()
    {
        return _floor;
    }

    public List<Nodo> GetCorner()
    {
        return _corner;
    }

    /// <summary>
    /// Grid rectangle covered by the room (walls, corners and floor). RectInt.x/y are the grid x/z of the
    /// lower corner; xMax/yMax are exclusive.
    /// </summary>
    public bool TryGetGridBounds(out RectInt bounds)
    {
        bool any = false;
        int minX = 0, minZ = 0, maxX = 0, maxZ = 0;
        Accumulate(_walls, ref any, ref minX, ref minZ, ref maxX, ref maxZ);
        Accumulate(_corner, ref any, ref minX, ref minZ, ref maxX, ref maxZ);
        Accumulate(_floor, ref any, ref minX, ref minZ, ref maxX, ref maxZ);
        bounds = any ? new RectInt(minX, minZ, maxX - minX + 1, maxZ - minZ + 1) : default;
        return any;
    }

    private static void Accumulate(List<Nodo> nodes, ref bool any, ref int minX, ref int minZ, ref int maxX, ref int maxZ)
    {
        foreach (Nodo n in nodes)
        {
            if (n == null) continue;
            if (!any)
            {
                minX = maxX = n.x;
                minZ = maxZ = n.z;
                any = true;
                continue;
            }
            if (n.x < minX) minX = n.x;
            if (n.x > maxX) maxX = n.x;
            if (n.z < minZ) minZ = n.z;
            if (n.z > maxZ) maxZ = n.z;
        }
    }

    /// <summary>True if a legacy portal pair already links this room with <paramref name="other"/>.</summary>
    public bool HasPortalTo(IndependentRoom other)
    {
        foreach (TeleportStruct p in portalsData)
        {
            if ((p.startRoom == this && p.roomToConect == other) || (p.startRoom == other && p.roomToConect == this))
                return true;
        }
        return false;
    }

    // Note: GetRandomWall/GetRandomFloor never return the last element (Random.Range(0, Count - 1)); kept as-is so
    // seeded events and portal placement keep their original sequence.
    public Nodo GetRandomWall()
    {
        if (_walls.Count == 0) return null;

        int randomIndex = Random.Range(0, _walls.Count-1);
        
        return _walls[randomIndex];
    }

    public Nodo GetRandomFloor()
    {
        if (_floor.Count == 0) return null;

        int randomIndex = Random.Range(0, _floor.Count-1);
        return _floor[randomIndex];
    }
    public void AddEventToRoom(GameObject eventObject)
    {
        GameObject e = Instantiate(eventObject, GetRandomFloor().asociateGameObjectWithNode.transform);
        e.transform.localPosition = Vector3.zero;
    }
    
}
