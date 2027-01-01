using UnityEngine;

/// <summary>
/// Marker: this object and its children are not baked into the NavMesh of the enclosing
/// <see cref="GeneratedLevelNavigation"/> root. Put it on furniture, spawner and event prefabs.
/// </summary>
[DisallowMultipleComponent]
[AddComponentMenu("Procedural Generation/Exclude From Generated NavMesh")]
public class ExcludeFromGeneratedNavMesh : MonoBehaviour { }
