using System.Collections;
using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(menuName = "CellularAutomataData")]
public class CellularAutomataData : ScriptableObject
{
    public GameObject floorAutoomata;
    public GameObject wall;
    public GameObject Portal;

    [Tooltip("Optional rules used by CellularAutomata components that have no rules assigned " +
             "(e.g. the one created at runtime by GameData). Leave empty for the original behaviour.")]
    public CellularAutomataRules rules;
}
