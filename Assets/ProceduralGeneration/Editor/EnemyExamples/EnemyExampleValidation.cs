using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

namespace ProceduralGenerationTool.EnemyExamples.EditorTools
{
    /// <summary>
    /// Asset/sandbox self-check for the enemy examples.
    /// Menu: Tools/Procedural Generation/Enemy Examples/Validate Example Assets.
    /// Batch: <c>-batchmode -executeMethod ProceduralGenerationTool.EnemyExamples.EditorTools.EnemyExampleValidation.RunBatch</c>
    /// (no -quit needed; the method exits with code 0 on success, 1 on failure).
    /// </summary>
    public static class EnemyExampleValidation
    {
        [MenuItem(EnemyExampleSandboxMenu.MenuRoot + "Validate Example Assets", false, 81)]
        private static void ValidateMenu()
        {
            List<string> errors = ValidateAssets();
            Report(errors);
            EditorUtility.DisplayDialog("Enemy Examples",
                errors.Count == 0 ? "All enemy example assets are valid." : $"{errors.Count} problem(s) found. See the Console.",
                "OK");
        }

        /// <summary>Batch entry point: validates assets and builds every sandbox in throwaway scenes.</summary>
        public static void RunBatch()
        {
            var errors = new List<string>();
            try
            {
                errors.AddRange(ValidateAssets());
                errors.AddRange(ValidateSandboxes());
            }
            catch (Exception exception)
            {
                errors.Add("Exception: " + exception);
            }
            Report(errors);
            EditorApplication.Exit(errors.Count == 0 ? 0 : 1);
        }

        public static List<string> ValidateAssets()
        {
            var errors = new List<string>();

            GameObject topDown = Load(EnemyExampleSandboxMenu.TopDownEnemyPath, errors);
            if (topDown != null)
            {
                Require<EnemyExampleTopDownPursuer2D>(topDown, errors);
                Require<Collider2D>(topDown, errors);
                Rigidbody2D body = Require<Rigidbody2D>(topDown, errors);
                if (body != null && body.gravityScale != 0f) errors.Add($"{topDown.name}: Rigidbody2D gravity scale should be 0.");
                CheckSprites(topDown, errors);
            }

            GameObject platform = Load(EnemyExampleSandboxMenu.PlatformEnemyPath, errors);
            if (platform != null)
            {
                Require<EnemyExamplePlatformPatrol2D>(platform, errors);
                Require<BoxCollider2D>(platform, errors);
                Rigidbody2D body = Require<Rigidbody2D>(platform, errors);
                if (body != null && body.bodyType != RigidbodyType2D.Dynamic) errors.Add($"{platform.name}: Rigidbody2D must be Dynamic.");
                if (body != null && body.gravityScale <= 0f) errors.Add($"{platform.name}: Rigidbody2D needs gravity.");
                CheckSprites(platform, errors);
            }

            GameObject projectile = Load(EnemyExampleSandboxMenu.ProjectilePath, errors);
            if (projectile != null)
            {
                Require<EnemyExampleProjectile3D>(projectile, errors);
                if (projectile.GetComponentInChildren<Collider>(true) != null)
                    errors.Add($"{projectile.name}: projectile should have no collider (it sphere-casts).");
                CheckMaterials(projectile, errors);
            }

            GameObject shooter = Load(EnemyExampleSandboxMenu.ShooterEnemyPath, errors);
            if (shooter != null)
            {
                EnemyExampleShooter3D logic = Require<EnemyExampleShooter3D>(shooter, errors);
                Require<Rigidbody>(shooter, errors);
                Require<CapsuleCollider>(shooter, errors);
                NavMeshAgent agent = shooter.GetComponent<NavMeshAgent>();
                if (agent == null) errors.Add($"{shooter.name}: optional NavMeshAgent missing.");
                else if (agent.enabled) errors.Add($"{shooter.name}: NavMeshAgent must be disabled in the prefab (enabled at runtime when a NavMesh exists).");
                if (logic != null)
                {
                    if (logic.muzzle == null) errors.Add($"{shooter.name}: muzzle not assigned.");
                    if (projectile != null && logic.projectilePrefab != projectile)
                        errors.Add($"{shooter.name}: projectilePrefab should reference {EnemyExampleSandboxMenu.ProjectilePath}.");
                }
                CheckMaterials(shooter, errors);
            }

            CheckSpawner(EnemyExampleSandboxMenu.TopDownSpawnerPath, topDown, errors);
            CheckSpawner(EnemyExampleSandboxMenu.PlatformSpawnerPath, platform, errors);
            CheckSpawner(EnemyExampleSandboxMenu.ShooterSpawnerPath, shooter, errors);

            foreach (string path in new[]
                     {
                         EnemyExampleSandboxMenu.EnemyMaterialPath, EnemyExampleSandboxMenu.ProjectileMaterialPath,
                         EnemyExampleSandboxMenu.TargetMaterialPath, EnemyExampleSandboxMenu.EnvironmentMaterialPath,
                         EnemyExampleSandboxMenu.SpawnerMaterialPath
                     })
            {
                Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (material == null) errors.Add("Missing material: " + path);
                else if (material.shader == null || material.shader.name == "Hidden/InternalErrorShader")
                    errors.Add($"{path}: shader missing.");
            }

            return errors;
        }

        /// <summary>Builds each sandbox in a fresh empty scene and checks the essential objects exist.</summary>
        public static List<string> ValidateSandboxes()
        {
            var errors = new List<string>();
            var builders = new (string label, Func<GameObject> build)[]
            {
                ("2D top-down", new Func<GameObject>(EnemyExampleSandboxMenu.BuildTopDown2DSandbox)),
                ("2D platformer", new Func<GameObject>(EnemyExampleSandboxMenu.BuildPlatformer2DSandbox)),
                ("3D shooter", new Func<GameObject>(EnemyExampleSandboxMenu.BuildShooter3DSandbox))
            };

            foreach (var (label, build) in builders)
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                GameObject root = build();
                if (root == null)
                {
                    errors.Add(label + " sandbox: build returned null.");
                    continue;
                }
                if (root.GetComponentInChildren<Camera>() == null) errors.Add(label + " sandbox: no camera.");
                Transform target = root.transform.Find("Demo Target");
                if (target == null || target.GetComponent<EnemyExampleDemoTarget>() == null)
                    errors.Add(label + " sandbox: no demo target.");
                EnemyExampleSpawner[] spawners = root.GetComponentsInChildren<EnemyExampleSpawner>();
                if (spawners.Length == 0) errors.Add(label + " sandbox: no spawners.");
                foreach (EnemyExampleSpawner spawner in spawners)
                {
                    if (spawner.enemyPrefab == null) errors.Add($"{label} sandbox: {spawner.name} has no prefab.");
                    if (target != null && spawner.targetForSpawned != target) errors.Add($"{label} sandbox: {spawner.name} target not assigned.");
                }
                if (root.GetComponentsInChildren<IEnemyExampleTargetReceiver>().Length == 0)
                    errors.Add(label + " sandbox: no placed enemy.");
            }

            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            return errors;
        }

        private static void Report(List<string> errors)
        {
            if (errors.Count == 0)
            {
                Debug.Log("[Enemy Examples] Validation passed.");
                return;
            }
            foreach (string error in errors) Debug.LogError("[Enemy Examples] " + error);
        }

        private static GameObject Load(string path, List<string> errors)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null) errors.Add("Missing prefab: " + path);
            return prefab;
        }

        private static T Require<T>(GameObject go, List<string> errors) where T : Component
        {
            T component = go.GetComponent<T>();
            if (component == null) errors.Add($"{go.name}: missing {typeof(T).Name}.");
            return component;
        }

        private static void CheckSprites(GameObject go, List<string> errors)
        {
            foreach (SpriteRenderer sr in go.GetComponentsInChildren<SpriteRenderer>(true))
            {
                if (sr.sprite == null) errors.Add($"{go.name}/{sr.name}: SpriteRenderer has no sprite (built-in reference broken?).");
                if (sr.sharedMaterial == null) errors.Add($"{go.name}/{sr.name}: SpriteRenderer has no material.");
            }
        }

        private static void CheckMaterials(GameObject go, List<string> errors)
        {
            foreach (MeshRenderer mr in go.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (mr.sharedMaterial == null) errors.Add($"{go.name}/{mr.name}: MeshRenderer has no material.");
                MeshFilter filter = mr.GetComponent<MeshFilter>();
                if (filter == null || filter.sharedMesh == null) errors.Add($"{go.name}/{mr.name}: missing mesh.");
            }
        }

        private static void CheckSpawner(string path, GameObject expectedPrefab, List<string> errors)
        {
            GameObject go = Load(path, errors);
            if (go == null) return;
            EnemyExampleSpawner spawner = Require<EnemyExampleSpawner>(go, errors);
            if (spawner == null) return;
            if (spawner.enemyPrefab == null) errors.Add($"{go.name}: enemyPrefab not assigned.");
            else if (expectedPrefab != null && spawner.enemyPrefab != expectedPrefab)
                errors.Add($"{go.name}: enemyPrefab should be {expectedPrefab.name}.");
            if (spawner.maxAlive < 1 || spawner.spawnInterval <= 0f) errors.Add($"{go.name}: invalid limits.");
        }
    }
}
