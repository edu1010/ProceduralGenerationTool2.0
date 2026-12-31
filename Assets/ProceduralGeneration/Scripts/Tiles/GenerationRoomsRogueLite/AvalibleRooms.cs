using System.Collections;
using System.Collections.Generic;
using UnityEngine;


[CreateAssetMenu(menuName = "LevelPrefabs/AvalibleRooms")]
public class AvalibleRooms : ScriptableObject
{
    public GameObject[] Room_E;
    public GameObject[] Room_EN;
    public GameObject[] Room_ENS;
    public GameObject[] Room_ENST;
    public GameObject[] Room_ENSW;
    public GameObject[] Room_ENSWT;
    public GameObject[] Room_ENT;
    public GameObject[] Room_ENW;
    public GameObject[] Room_ENWT;
    public GameObject[] Room_ES;
    public GameObject[] Room_EST;
    public GameObject[] Room_ESW;
    public GameObject[] Room_ESWT;
    public GameObject[] Room_ET;
    public GameObject[] Room_EW;
    public GameObject[] Room_EWT;
    public GameObject[] Room_N;
    public GameObject[] Room_NS;
    public GameObject[] Room_NST;
    public GameObject[] Room_NSW;
    public GameObject[] Room_NSWT;
    public GameObject[] Room_NT;
    public GameObject[] Room_NW;
    public GameObject[] Room_NWT;
    public GameObject[] Room_S;
    public GameObject[] Room_ST;
    public GameObject[] Room_SW;
    public GameObject[] Room_SWT;
    public GameObject[] Room_W;
    public GameObject[] Room_WT;

    /// <summary>Random element, or null for a missing/empty array (instead of an IndexOutOfRangeException).</summary>
    static GameObject Pick(GameObject[] rooms)
    {
        if (rooms == null || rooms.Length == 0)
            return null;
        return rooms[Random.Range(0, rooms.Length)];
    }

    public GameObject GetRoom(bool n, bool s, bool e, bool w, bool t)
    {
        if (n)
        {
            if (s)
            {
                if (e)
                {
                    if (w)
                        return t ? Pick(Room_ENSWT) : Pick(Room_ENSW);
                    return t ? Pick(Room_ENST) : Pick(Room_ENS);
                }
                if (w)
                    return t ? Pick(Room_NSWT) : Pick(Room_NSW);
                return t ? Pick(Room_NST) : Pick(Room_NS);
            }
            if (e)
            {
                if (w)
                    return t ? Pick(Room_ENWT) : Pick(Room_ENW);
                return t ? Pick(Room_ENT) : Pick(Room_EN);
            }
            if (w)
                return t ? Pick(Room_NWT) : Pick(Room_NW);
            return t ? Pick(Room_NT) : Pick(Room_N);
        }
        else if (s)
        {
            if (e)
            {
                if (w)
                    return t ? Pick(Room_ESWT) : Pick(Room_ESW);
                return t ? Pick(Room_EST) : Pick(Room_ES);
            }
            if (w)
                return t ? Pick(Room_SWT) : Pick(Room_SW);
            return t ? Pick(Room_ST) : Pick(Room_S);
        }
        else if (e)
        {
            if (w)
                return t ? Pick(Room_EWT) : Pick(Room_EW);
            return t ? Pick(Room_ET) : Pick(Room_E);
        }
        else if (w)
        {
            return t ? Pick(Room_WT) : Pick(Room_W);
        }

        return null;
    }

}
