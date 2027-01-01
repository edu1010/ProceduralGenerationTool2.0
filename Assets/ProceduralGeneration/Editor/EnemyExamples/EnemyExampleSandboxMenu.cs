using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProceduralGenerationTool.EnemyExamples.EditorTools
{
    /// <summary>
    /// "Tools/Procedural Generation/Enemy Examples" menu: builds self-contained sandboxes (camera,
    /// light, floors/walls, an obvious moving demo target, spawners and one hand-placed enemy) in a
    /// new unsaved scene so the example prefabs can be tried by just pressing Play.
    /// The Build* methods are public so tests / batch validation can call them on the active scene.
    /// </summary>
    public static class EnemyExampleSandboxMenu
    {
        public const string MenuRoot = "Tools/Procedural Generation/Enemy Examples/";
        public const string AssetFolder = "Assets/ProceduralGeneration/Resources/EnemyExamples";

        public const string TopDownEnemyPath = AssetFolder + "/EnemyExample_TopDownPursuer2D.prefab";
        public const string PlatformEnemyPath = AssetFolder + "/EnemyExample_PlatformPatrol2D.prefab";
        public const string ShooterEnemyPath = AssetFolder + "/EnemyExample_Shooter3D.prefab";
        public const string ProjectilePath = AssetFolder + "/EnemyExample_Projectile3D.prefab";
        public const string TopDownSpawnerPath = AssetFolder + "/EnemyExample_Spawner_TopDown2D.prefab";
        public const string PlatformSpawnerPath = AssetFolder + "/EnemyExample_Spawner_Platform2D.prefab";
        public const string ShooterSpawnerPath = AssetFolder + "/EnemyExample_Spawner_Shooter3D.prefab";

        public const string EnemyMaterialPath = AssetFolder + "/EnemyExample_Enemy.mat";
        public const string ProjectileMaterialPath = AssetFolder + "/EnemyExample_Projectile.mat";
        public const string TargetMaterialPath = AssetFolder + "/EnemyExample_Target.mat";
        public const string EnvironmentMaterialPath = AssetFolder + "/EnemyExample_Environment.mat";
        public const string SpawnerMaterialPath = AssetFolder + "/EnemyExample_Spawner.mat";

        private const string SquareSpritePath = "UI/Skin/UISprite.psd";
        private const string RoundSpritePath = "UI/Skin/Knob.psd";

        private static readonly Color Background = new Color(0.08f, 0.09f, 0.12f);
        private static readonly Color Floor2D = new Color(0.17f, 0.19f, 0.24f);
        private static readonly Color Wall2D = new Color(0.46f, 0.49f, 0.56f);
        private static readonly Color TargetColor = new Color(0.2f, 0.95f, 0.35f);

        // ------------------------------------------------------------------ Menu items

        [MenuItem(MenuRoot + "Create 2D Top-Down Sandbox", false, 60)]
        private static void CreateTopDownMenu() => CreateInNewScene("2D top-down", BuildTopDown2DSandbox);

        [MenuItem(MenuRoot + "Create 2D Platformer Sandbox", false, 61)]
        private static void CreatePlatformerMenu() => CreateInNewScene("2D platformer", BuildPlatformer2DSandbox);

        [MenuItem(MenuRoot + "Create 3D Shooter Sandbox", false, 62)]
        private static void CreateShooterMenu() => CreateInNewScene("3D shooter", BuildShooter3DSandbox);

        [MenuItem(MenuRoot + "Create 2D Top-Down Sandbox", true)]
        [MenuItem(MenuRoot + "Create 2D Platformer Sandbox", true)]
        [MenuItem(MenuRoot + "Create 3D Shooter Sandbox", true)]
        private static bool CanCreate() => !EditorApplication.isPlayingOrWillChangePlaymode;

        [MenuItem(MenuRoot + "Show Example Prefabs", false, 80)]
        private static void ShowPrefabs()
        {
            UnityEngine.Object folder = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(AssetFolder);
            if (folder == null) return;
            EditorUtility.FocusProjectWindow();
            Selection.activeObject = folder;
            EditorGUIUtility.PingObject(folder);
        }

        private static void CreateInNewScene(string label, Func<GameObject> build)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            GameObject root = build();
            if (root == null)
            {
                EditorUtility.DisplayDialog("Enemy Examples",
                    "Example assets are missing from " + AssetFolder + ". See the Console for details.", "OK");
                return;
            }

            EditorSceneManager.MarkSceneDirty(root.scene);
            Transform target = root.transform.Find("Demo Target");
            Selection.activeGameObject = target != null ? target.gameObject : root;
            Debug.Log($"[Enemy Examples] {label} sandbox created in a new unsaved scene. Press Play: spawners fill up " +
                      "to their limit, enemies chase the green Demo Target (arrow keys / WASD take control). " +
                      "Save the scene if you want to keep it.", root);
        }

        // ------------------------------------------------------------------ Sandboxes

        /// <summary>Top-down arena: walls, obstacles, circling target, two spawners, one placed pursuer.</summary>
        public static GameObject BuildTopDown2DSandbox()
        {
            GameObject enemy = LoadPrefab(TopDownEnemyPath);
            GameObject spawner = LoadPrefab(TopDownSpawnerPath);
            if (enemy == null || spawner == null) return null;

            var root = new GameObject("Enemy Examples - 2D Top-Down Sandbox");
            CreateCamera2D(root.transform, new Vector3(0f, 0f, -10f), 9f);

            Transform env = Child(root.transform, "Environment");
            SpriteBlock(env, "Floor", new Vector2(0f, 0f), new Vector2(26f, 16f), Floor2D, -10, false, false);
            SpriteBlock(env, "Wall Top", new Vector2(0f, 8.25f), new Vector2(27f, 0.5f), Wall2D, 0, true, false);
            SpriteBlock(env, "Wall Bottom", new Vector2(0f, -8.25f), new Vector2(27f, 0.5f), Wall2D, 0, true, false);
            SpriteBlock(env, "Wall Left", new Vector2(-13.25f, 0f), new Vector2(0.5f, 17f), Wall2D, 0, true, false);
            SpriteBlock(env, "Wall Right", new Vector2(13.25f, 0f), new Vector2(0.5f, 17f), Wall2D, 0, true, false);
            SpriteBlock(env, "Obstacle A", new Vector2(-5f, 2.5f), new Vector2(2f, 2f), Wall2D, 0, true, false);
            SpriteBlock(env, "Obstacle B", new Vector2(5f, -3f), new Vector2(3f, 1f), Wall2D, 0, true, false);
            SpriteBlock(env, "Obstacle C", new Vector2(6.5f, 3.5f), new Vector2(1f, 3f), Wall2D, 0, true, false);

            Transform target = CreateDemoTarget2D(root.transform, new Vector2(0f, 0f),
                EnemyExampleDemoTarget.MotionMode.Circle, 4.5f, 2.5f);

            PlaceSpawner(spawner, root.transform, "Spawner A", new Vector3(-11f, 6f, 0f), target, true);
            PlaceSpawner(spawner, root.transform, "Spawner B", new Vector3(11f, -6f, 0f), target, true);
            PlacePrefab(enemy, root.transform, "Placed Pursuer (no target assigned -> fallback)", new Vector3(10f, 6f, 0f));
            return root;
        }

        /// <summary>Side view: ground, two floating platforms with ledges, a step wall, ping-pong target.</summary>
        public static GameObject BuildPlatformer2DSandbox()
        {
            GameObject enemy = LoadPrefab(PlatformEnemyPath);
            GameObject spawner = LoadPrefab(PlatformSpawnerPath);
            if (enemy == null || spawner == null) return null;

            var root = new GameObject("Enemy Examples - 2D Platformer Sandbox");
            CreateCamera2D(root.transform, new Vector3(0f, -1f, -10f), 9f);

            Transform env = Child(root.transform, "Environment");
            SpriteBlock(env, "Ground", new Vector2(0f, -5f), new Vector2(30f, 1f), Wall2D, 0, true, false);
            SpriteBlock(env, "Wall Left", new Vector2(-15.25f, 0f), new Vector2(0.5f, 12f), Wall2D, 0, true, false);
            SpriteBlock(env, "Wall Right", new Vector2(15.25f, 0f), new Vector2(0.5f, 12f), Wall2D, 0, true, false);
            SpriteBlock(env, "Platform A (ledges)", new Vector2(-8f, -1.5f), new Vector2(7f, 0.5f), Wall2D, 0, true, false);
            SpriteBlock(env, "Platform B (ledges)", new Vector2(7f, 1f), new Vector2(8f, 0.5f), Wall2D, 0, true, false);
            SpriteBlock(env, "Step (wall)", new Vector2(11.5f, -4f), new Vector2(1.5f, 1f), Wall2D, 0, true, false);

            Transform target = CreateDemoTarget2D(root.transform, new Vector2(0f, -4f),
                EnemyExampleDemoTarget.MotionMode.PingPong, 9f, 2.5f);

            PlaceSpawner(spawner, root.transform, "Spawner Ground", new Vector3(-12f, -3.5f, 0f), target, true);
            PlaceSpawner(spawner, root.transform, "Spawner Platform A", new Vector3(-8f, 0.5f, 0f), target, true);
            PlacePrefab(enemy, root.transform, "Placed Patroller (no target assigned -> fallback)", new Vector3(7f, 2f, 0f));
            return root;
        }

        /// <summary>3D arena: floor, walls, pillars, circling capsule target, optional runtime NavMesh.</summary>
        public static GameObject BuildShooter3DSandbox()
        {
            GameObject enemy = LoadPrefab(ShooterEnemyPath);
            GameObject spawner = LoadPrefab(ShooterSpawnerPath);
            if (enemy == null || spawner == null) return null;

            Material envMaterial = LoadMaterial(EnvironmentMaterialPath);
            Material targetMaterial = LoadMaterial(TargetMaterialPath);

            var root = new GameObject("Enemy Examples - 3D Shooter Sandbox");

            var cameraGo = new GameObject("Main Camera") { tag = "MainCamera" };
            cameraGo.transform.SetParent(root.transform, false);
            cameraGo.transform.position = new Vector3(0f, 21f, -19f);
            cameraGo.transform.rotation = Quaternion.Euler(48f, 0f, 0f);
            Camera cam = cameraGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Background;
            cam.fieldOfView = 55f;
            cameraGo.AddComponent<AudioListener>();

            var lightGo = new GameObject("Directional Light");
            lightGo.transform.SetParent(root.transform, false);
            lightGo.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
            Light light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.1f;
            light.shadows = LightShadows.Soft;

            Transform env = Child(root.transform, "Environment");
            Cube(env, "Floor", new Vector3(0f, -0.5f, 0f), new Vector3(30f, 1f, 30f), envMaterial);
            Cube(env, "Wall North", new Vector3(0f, 0.75f, 15.25f), new Vector3(31f, 1.5f, 0.5f), envMaterial);
            Cube(env, "Wall South", new Vector3(0f, 0.75f, -15.25f), new Vector3(31f, 1.5f, 0.5f), envMaterial);
            Cube(env, "Wall East", new Vector3(15.25f, 0.75f, 0f), new Vector3(0.5f, 1.5f, 30f), envMaterial);
            Cube(env, "Wall West", new Vector3(-15.25f, 0.75f, 0f), new Vector3(0.5f, 1.5f, 30f), envMaterial);
            Cube(env, "Pillar A", new Vector3(-4f, 1.5f, 3f), new Vector3(1.5f, 3f, 1.5f), envMaterial);
            Cube(env, "Pillar B", new Vector3(5f, 1.5f, -3f), new Vector3(1.5f, 3f, 1.5f), envMaterial);
            Cube(env, "Cover", new Vector3(0f, 1f, -8f), new Vector3(4f, 2f, 1f), envMaterial);

            GameObject target = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            target.name = "Demo Target";
            target.transform.SetParent(root.transform, false);
            target.transform.position = new Vector3(0f, 1f, 0f);
            if (targetMaterial != null) target.GetComponent<MeshRenderer>().sharedMaterial = targetMaterial;
            EnemyExampleDemoTarget demo = target.AddComponent<EnemyExampleDemoTarget>();
            demo.plane = EnemyExampleDemoTarget.MotionPlane.XZ;
            demo.motion = EnemyExampleDemoTarget.MotionMode.Circle;
            demo.radius = 8f;
            demo.speed = 3f;
            target.AddComponent<EnemyExampleHealth>();
            Label(target.transform, "TARGET", new Vector3(0f, 1.6f, 0f), Quaternion.Euler(48f, 0f, 0f), 0.12f, TargetColor, 0);

            var navGo = new GameObject("Runtime NavMesh (optional - disable to test fallback)");
            navGo.transform.SetParent(root.transform, false);
            navGo.AddComponent<EnemyExampleRuntimeNavMesh>().sourceRoot = env;

            PlaceSpawner(spawner, root.transform, "Spawner NW", new Vector3(-12f, 0f, 12f), target.transform, false);
            PlaceSpawner(spawner, root.transform, "Spawner SE", new Vector3(12f, 0f, -12f), target.transform, false);
            GameObject placed = PlacePrefab(enemy, root.transform, "Placed Shooter (no target assigned -> fallback)",
                new Vector3(12f, 0f, 12f));
            placed.transform.rotation = Quaternion.Euler(0f, 225f, 0f);
            PrefabUtility.RecordPrefabInstancePropertyModifications(placed.transform);
            return root;
        }

        // ------------------------------------------------------------------ Builders

        private static Transform CreateDemoTarget2D(Transform parent, Vector2 position,
            EnemyExampleDemoTarget.MotionMode motion, float radius, float speed)
        {
            GameObject target = SpriteBlock(parent, "Demo Target", position, new Vector2(1f, 1f), TargetColor, 5, false, true);
            EnemyExampleDemoTarget demo = target.AddComponent<EnemyExampleDemoTarget>();
            demo.plane = EnemyExampleDemoTarget.MotionPlane.XY;
            demo.motion = motion;
            demo.radius = radius;
            demo.speed = speed;
            target.AddComponent<EnemyExampleHealth>();
            Label(target.transform, "TARGET", new Vector3(0f, 0.9f, 0f), Quaternion.identity, 0.1f, TargetColor, 20);
            return target.transform;
        }

        private static void CreateCamera2D(Transform parent, Vector3 position, float size)
        {
            var go = new GameObject("Main Camera") { tag = "MainCamera" };
            go.transform.SetParent(parent, false);
            go.transform.position = position;
            Camera cam = go.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = size;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Background;
            cam.nearClipPlane = 0.3f;
            cam.farClipPlane = 100f;
            go.AddComponent<AudioListener>();
        }

        private static Transform Child(Transform parent, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go.transform;
        }

        private static GameObject SpriteBlock(Transform parent, string name, Vector2 position, Vector2 size, Color color,
            int sortingOrder, bool withCollider, bool round)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = new Vector3(position.x, position.y, 0f);

            SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = AssetDatabase.GetBuiltinExtraResource<Sprite>(round ? RoundSpritePath : SquareSpritePath);
            sr.drawMode = SpriteDrawMode.Sliced;
            sr.size = size;
            sr.color = color;
            sr.sortingOrder = sortingOrder;

            if (withCollider)
            {
                BoxCollider2D box = go.AddComponent<BoxCollider2D>();
                box.size = size;
            }
            return go;
        }

        private static GameObject Cube(Transform parent, string name, Vector3 position, Vector3 scale, Material material)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.position = position;
            go.transform.localScale = scale;
            if (material != null) go.GetComponent<MeshRenderer>().sharedMaterial = material;
            return go;
        }

        private static void Label(Transform parent, string text, Vector3 localPosition, Quaternion rotation,
            float characterSize, Color color, int sortingOrder)
        {
            Font font = null;
            try
            {
                font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            }
            catch (ArgumentException)
            {
                // Built-in font unavailable: labels are optional.
            }
            if (font == null) return;

            var go = new GameObject("Label");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.rotation = rotation;
            TextMesh mesh = go.AddComponent<TextMesh>();
            mesh.text = text;
            mesh.font = font;
            mesh.fontSize = 48;
            mesh.characterSize = characterSize;
            mesh.anchor = TextAnchor.MiddleCenter;
            mesh.alignment = TextAlignment.Center;
            mesh.color = color;
            MeshRenderer renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = font.material;
            renderer.sortingOrder = sortingOrder;
        }

        private static GameObject PlacePrefab(GameObject prefab, Transform parent, string name, Vector3 position)
        {
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            instance.name = name;
            instance.transform.position = position;
            PrefabUtility.RecordPrefabInstancePropertyModifications(instance);
            PrefabUtility.RecordPrefabInstancePropertyModifications(instance.transform);
            return instance;
        }

        private static void PlaceSpawner(GameObject prefab, Transform parent, string name, Vector3 position,
            Transform target, bool is2D)
        {
            GameObject instance = PlacePrefab(prefab, parent, name, position);
            EnemyExampleSpawner spawner = instance.GetComponent<EnemyExampleSpawner>();
            if (spawner == null) return;
            spawner.targetForSpawned = target;
            spawner.plane = is2D ? EnemyExampleSpawner.SpawnPlane.XY2D : EnemyExampleSpawner.SpawnPlane.XZ3D;
            PrefabUtility.RecordPrefabInstancePropertyModifications(spawner);
            Label(instance.transform, "SPAWNER", is2D ? new Vector3(0f, 0.8f, 0f) : new Vector3(0f, 0.6f, 0f),
                is2D ? Quaternion.identity : Quaternion.Euler(48f, 0f, 0f), 0.08f, new Color(0.8f, 0.5f, 1f), 20);
        }

        public static GameObject LoadPrefab(string path)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null) Debug.LogError($"[Enemy Examples] Missing prefab: {path}");
            return prefab;
        }

        private static Material LoadMaterial(string path)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                Debug.LogWarning($"[Enemy Examples] Missing material {path}; using the default material.");
                material = AssetDatabase.GetBuiltinExtraResource<Material>("Default-Material.mat");
            }
            return material;
        }
    }
}
