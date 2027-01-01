using System.Collections.Generic;
using System.Diagnostics;
using ProceduralGenerationTool.Planets;
using UnityEditor;
using UnityEngine;

namespace ProceduralGenerationTool.EditorTools
{
    /// <summary>Shared planet actions and GUI used by the tool window and the ProceduralPlanet inspector.</summary>
    internal static class PlanetEditorUtility
    {
        private struct Status
        {
            public bool success;
            public string message;
        }

        private static readonly Dictionary<int, Status> statuses = new Dictionary<int, Status>();

        [InitializeOnLoadMethod]
        private static void HookUndo()
        {
            Undo.undoRedoPerformed -= OnUndoRedo;
            Undo.undoRedoPerformed += OnUndoRedo;
        }

        // Undo restores serialized state only; re-apply it to the (transient) meshes.
        private static void OnUndoRedo()
        {
            foreach (var planet in Object.FindObjectsByType<ProceduralPlanet>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                planet.RefreshIfOutOfDate();
        }

        public static bool IsSceneObject(ProceduralPlanet planet)
        {
            return planet != null && !EditorUtility.IsPersistent(planet) && planet.gameObject.scene.IsValid();
        }

        public static ProceduralPlanet FromSelection()
        {
            var go = Selection.activeGameObject;
            if (go == null || EditorUtility.IsPersistent(go)) return null;
            return go.GetComponentInParent<ProceduralPlanet>(true);
        }

        public static ProceduralPlanet FindFirstInScene()
        {
            var all = Object.FindObjectsByType<ProceduralPlanet>(FindObjectsInactive.Include, FindObjectsSortMode.InstanceID);
            return all.Length > 0 ? all[0] : null;
        }

        [MenuItem("GameObject/Procedural Generation/Procedural Planet", false, 10)]
        private static void CreateFromGameObjectMenu(MenuCommand command)
        {
            var planet = CreatePlanet();
            if (command.context is GameObject parent && planet != null)
            {
                Undo.SetTransformParent(planet.transform, parent.transform, "Parent Procedural Planet");
                planet.transform.localPosition = Vector3.zero;
            }
        }

        /// <summary>Adds an undoable planet GameObject to the active scene/stage with default settings.</summary>
        public static ProceduralPlanet CreatePlanet()
        {
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Create Procedural Planet");

            var go = ObjectFactory.CreateGameObject("Procedural Planet", typeof(MeshFilter), typeof(MeshRenderer), typeof(ProceduralPlanet));
            var planet = go.GetComponent<ProceduralPlanet>();

            var material = Resources.Load<Material>(ProceduralPlanet.DefaultMaterialResource);
            var meshRenderer = go.GetComponent<MeshRenderer>();
            if (material != null && meshRenderer.sharedMaterial != material)
            {
                Undo.RecordObject(meshRenderer, "Assign Planet Material");
                meshRenderer.sharedMaterial = material;
            }
            // OnEnable already built the mesh; RefreshIfOutOfDate is a no-op unless that was skipped.
            planet.RefreshIfOutOfDate();

            Undo.CollapseUndoOperations(group);
            Selection.activeGameObject = go;
            SetStatus(planet, true, Describe(planet, "Created"));
            Frame(planet);
            return planet;
        }

        public static void Generate(ProceduralPlanet planet)
        {
            if (!IsSceneObject(planet)) return;
            var watch = Stopwatch.StartNew();
            try
            {
                Undo.RecordObject(planet, "Generate Planet");
                planet.Generate();
                PrefabUtility.RecordPrefabInstancePropertyModifications(planet);
                SetStatus(planet, true, Describe(planet, $"Generated in {watch.ElapsedMilliseconds} ms"));
            }
            catch (System.Exception e)
            {
                SetStatus(planet, false, "Generation failed: " + e.Message);
                UnityEngine.Debug.LogException(e, planet);
            }
        }

        public static void Clear(ProceduralPlanet planet)
        {
            if (!IsSceneObject(planet)) return;
            Undo.RecordObject(planet, "Clear Planet");
            planet.Clear();
            PrefabUtility.RecordPrefabInstancePropertyModifications(planet);
            SetStatus(planet, true, "Output cleared. Generate to rebuild it.");
        }

        public static void Frame(ProceduralPlanet planet)
        {
            if (planet == null) return;
            Selection.activeGameObject = planet.gameObject;
            var view = SceneView.lastActiveSceneView;
            if (view == null) return;
            var mesh = planet.CurrentMesh;
            if (mesh != null)
            {
                var r = planet.GetComponent<Renderer>();
                view.Frame(r != null ? r.bounds : new Bounds(planet.transform.position, Vector3.one), false);
            }
            else view.FrameSelected();
            view.Focus();
        }

        /// <summary>Copies the generated mesh into a project asset and makes the planet display that asset.</summary>
        public static void SaveMeshAsset(ProceduralPlanet planet)
        {
            if (!IsSceneObject(planet) || planet.GeneratedMesh == null) return;

            string path = EditorUtility.SaveFilePanelInProject(
                "Save Planet Mesh", planet.name + " Mesh", "asset", "Choose where to save the planet mesh.");
            if (string.IsNullOrEmpty(path)) return;

            var copy = Object.Instantiate(planet.GeneratedMesh);
            copy.hideFlags = HideFlags.None;
            copy.name = System.IO.Path.GetFileNameWithoutExtension(path);

            Mesh asset;
            var existing = AssetDatabase.LoadMainAssetAtPath(path);
            if (existing != null)
            {
                if (!(existing is Mesh existingMesh))
                {
                    Object.DestroyImmediate(copy);
                    EditorUtility.DisplayDialog("Save Planet Mesh", "A non-mesh asset already exists at:\n" + path, "OK");
                    return;
                }
                if (!EditorUtility.DisplayDialog("Save Planet Mesh", "Overwrite the existing mesh asset?\n" + path +
                                                 "\nObjects using it will update.", "Overwrite", "Cancel"))
                {
                    Object.DestroyImmediate(copy);
                    return;
                }
                // Overwrite in place so the GUID and existing references are preserved.
                EditorUtility.CopySerialized(copy, existingMesh);
                existingMesh.name = copy.name;
                Object.DestroyImmediate(copy);
                EditorUtility.SetDirty(existingMesh);
                asset = existingMesh;
            }
            else
            {
                AssetDatabase.CreateAsset(copy, path);
                asset = copy;
            }
            AssetDatabase.SaveAssets();

            Undo.RecordObject(planet, "Use Saved Planet Mesh");
            planet.BakedMesh = asset;
            PrefabUtility.RecordPrefabInstancePropertyModifications(planet);
            EditorGUIUtility.PingObject(asset);
            SetStatus(planet, true, $"Saved to {path}. The planet now shows this asset; Generate returns to procedural output.");
        }

        private static bool HasTerrainData(Mesh mesh)
        {
            return mesh != null && mesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord0 + PlanetMeshBuilder.TerrainUVChannel);
        }

        private static string Describe(ProceduralPlanet planet, string prefix)
        {
            var mesh = planet.CurrentMesh;
            if (mesh == null) return prefix + ".";
            return $"{prefix}: {mesh.vertexCount:N0} vertices, {mesh.GetIndexCount(0) / 3:N0} triangles (seed {planet.Settings.seed}).";
        }

        private static void SetStatus(ProceduralPlanet planet, bool success, string message)
        {
            statuses[planet.GetInstanceID()] = new Status { success = success, message = message };
        }

        // ---------------------------------------------------------------- GUI

        /// <summary>Draws the planet's serialized settings. Call between Update and ApplyModifiedProperties.</summary>
        public static void DrawSettings(SerializedObject so)
        {
            var settings = so.FindProperty("settings");
            if (settings != null)
            {
                var it = settings.Copy();
                var end = settings.GetEndProperty();
                bool enterChildren = true;
                while (it.NextVisible(enterChildren) && !SerializedProperty.EqualContents(it, end))
                {
                    enterChildren = false;
                    EditorGUILayout.PropertyField(it, true);
                    if (it.name == nameof(PlanetSettings.seed))
                    {
                        var rect = EditorGUILayout.GetControlRect();
                        rect.xMin += EditorGUIUtility.labelWidth;
                        if (GUI.Button(rect, new GUIContent("Randomize Seed", "Pick a new random seed.")))
                            it.intValue = Random.Range(int.MinValue, int.MaxValue);
                    }
                    if (it.name == nameof(PlanetSettings.subdivisions))
                    {
                        int level = it.intValue;
                        EditorGUILayout.LabelField(" ", $"{PlanetMeshBuilder.VertexCount(level):N0} vertices, {PlanetMeshBuilder.TriangleCount(level):N0} triangles", EditorStyles.miniLabel);
                    }
                    if (it.name == nameof(PlanetSettings.surfaceMode) && it.enumValueIndex == (int)PlanetSurfaceMode.TerrainDetail)
                        EditorGUILayout.LabelField(" ", "Detail look (scale, tints, textures) is on the Planet Surface material.", EditorStyles.miniLabel);
                }
            }

            EditorGUILayout.Space(4);
            EditorGUILayout.PropertyField(so.FindProperty("autoRegenerate"));
            EditorGUILayout.PropertyField(so.FindProperty("updateCollider"));
            EditorGUILayout.PropertyField(so.FindProperty("bakedMesh"));
        }

        /// <summary>Generate / Clear / Frame / Save buttons plus status for one planet.</summary>
        public static void DrawActions(ProceduralPlanet planet)
        {
            if (planet == null) return;
            if (!IsSceneObject(planet))
            {
                EditorGUILayout.HelpBox("Prefab asset: open the prefab or place it in a scene to generate. The planet builds itself when instantiated.", MessageType.Info);
                return;
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent("Generate", "Rebuild the mesh from the settings (undoable). Stops using a saved mesh."), GUILayout.Height(28)))
                {
                    Generate(planet);
                    GUIUtility.ExitGUI();
                }
                using (new EditorGUI.DisabledScope(!planet.HasOutput))
                {
                    if (GUILayout.Button(new GUIContent("Clear", "Remove the displayed mesh (undoable)."), GUILayout.Height(28)))
                    {
                        Clear(planet);
                        GUIUtility.ExitGUI();
                    }
                }
                if (GUILayout.Button(new GUIContent("Frame", "Select the planet and frame it in the Scene view."), GUILayout.Height(28)))
                    Frame(planet);
                using (new EditorGUI.DisabledScope(planet.GeneratedMesh == null))
                {
                    if (GUILayout.Button(new GUIContent("Save Mesh…", "Save the generated mesh as an asset and display that asset."), GUILayout.Height(28)))
                    {
                        SaveMeshAsset(planet);
                        GUIUtility.ExitGUI();
                    }
                }
            }

            if (statuses.TryGetValue(planet.GetInstanceID(), out var status))
                EditorGUILayout.HelpBox(status.message, status.success ? MessageType.Info : MessageType.Error);

            string state = !planet.HasOutput ? "Cleared."
                : planet.IsUsingBakedMesh ? $"Showing saved mesh \"{planet.BakedMesh.name}\"."
                : planet.GeneratedMesh != null ? "Showing generated mesh (rebuilt on load, not stored in the scene)."
                : "No mesh yet.";
            EditorGUILayout.LabelField(state, EditorStyles.miniLabel);

            bool terrainDetail = planet.Settings.surfaceMode == PlanetSurfaceMode.TerrainDetail;
            if (planet.IsUsingBakedMesh && terrainDetail != HasTerrainData(planet.BakedMesh))
                EditorGUILayout.HelpBox("The saved mesh was baked with a different surface mode. Generate (and save again) to apply the current mode.", MessageType.Info);

            var meshRenderer = planet.GetComponent<MeshRenderer>();
            if (meshRenderer != null && meshRenderer.sharedMaterial != null && meshRenderer.sharedMaterial.shader != null
                && meshRenderer.sharedMaterial.shader.name != ProceduralPlanet.SurfaceShaderName)
                EditorGUILayout.HelpBox("The assigned material does not use the \"" + ProceduralPlanet.SurfaceShaderName +
                                        "\" shader, so the elevation colours (vertex colours)" + (terrainDetail ? " and terrain detail" : "") +
                                        " may not show.", terrainDetail ? MessageType.Warning : MessageType.None);
        }
    }
}
