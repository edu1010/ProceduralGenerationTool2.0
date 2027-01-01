using System;
using System.Collections.Generic;
using ProceduralGenerationTool.Planets;
using UnityEngine;

namespace ProceduralGenerationTool.EditorTools.Presets
{
    /// <summary>
    /// Built-in preset kinds. Each allowlist names only generation settings; output, caches and scene links
    /// (e.g. WaveFunctionGenerator.output, ProceduralPlanet.bakedMesh/hasOutput, CellularAutomata.parent/posibleEvent,
    /// legacy window levels) are deliberately excluded.
    /// </summary>
    public static class GeneratorPresetSchemas
    {
        // Kind ids are stored in preset assets: never change them.
        public const string PlanetKind = "planet";
        public const string WaveFunctionCollapseKind = "wave-function-collapse";
        public const string CellularAutomataKind = "cellular-automata";
        public const string CellularAutomataRulesKind = "cellular-automata-rules";
        public const string DungeonRulesKind = "dungeon-rules";
        public const string ConnectedRoomsLevelKind = "level-connected-rooms";
        public const string RogueliteLevelKind = "level-roguelite";
        public const string CellularAutomataLevelKind = "level-cellular-automata";

        /// <summary>ProceduralPlanet component (settings + auto regenerate + collider). Also usable on any host whose PlanetSettings field is named "settings".</summary>
        public static readonly GeneratorPresetSchema Planet = CreatePlanet();
        /// <summary>WaveFunctionGenerator component (rule set asset + grid settings).</summary>
        public static readonly GeneratorPresetSchema WaveFunctionCollapse = CreateWaveFunction();
        /// <summary>CellularAutomata scene component (size, steps, fill, prefabs, rules asset).</summary>
        public static readonly GeneratorPresetSchema CellularAutomata = CreateCellularAutomata();
        /// <summary>CellularAutomataRules asset contents.</summary>
        public static readonly GeneratorPresetSchema CellularAutomataRules = CreateCaveRules();
        /// <summary>DungeonGenerationRules asset contents.</summary>
        public static readonly GeneratorPresetSchema DungeonRules = CreateDungeonRules();
        /// <summary>Legacy level window, "Rooms Conneted With A Star" settings.</summary>
        public static readonly GeneratorPresetSchema ConnectedRoomsLevel = CreateConnectedRoomsLevel();
        /// <summary>Legacy level window, "Rogue Lite" settings.</summary>
        public static readonly GeneratorPresetSchema RogueliteLevel = CreateRogueliteLevel();
        /// <summary>Legacy level window, "Automata" settings.</summary>
        public static readonly GeneratorPresetSchema CellularAutomataLevel = CreateCellularAutomataLevel();

        private static readonly List<GeneratorPresetSchema> registry = new List<GeneratorPresetSchema>
        {
            Planet, WaveFunctionCollapse, CellularAutomata, CellularAutomataRules, DungeonRules,
            ConnectedRoomsLevel, RogueliteLevel, CellularAutomataLevel
        };

        public static IReadOnlyList<GeneratorPresetSchema> All => registry;

        public static GeneratorPresetSchema Find(string kind)
        {
            if (string.IsNullOrEmpty(kind)) return null;
            foreach (var s in registry) if (s.Kind == kind) return s;
            return null;
        }

        /// <summary>Registers an extra schema (e.g. a custom generator). Replaces one with the same kind.</summary>
        public static void Register(GeneratorPresetSchema schema)
        {
            if (schema == null) throw new ArgumentNullException(nameof(schema));
            registry.RemoveAll(s => s.Kind == schema.Kind);
            registry.Add(schema);
        }

        /// <summary>Legacy level schema matching a TypeOfCreation value.</summary>
        public static GeneratorPresetSchema ForLevel(TypeOfCreation type)
        {
            switch (type)
            {
                case TypeOfCreation.RogueLite: return RogueliteLevel;
                case TypeOfCreation.Automata: return CellularAutomataLevel;
                default: return ConnectedRoomsLevel;
            }
        }

        // ------------------------------------------------------------------ Planet

        private static GeneratorPresetSchema CreatePlanet()
        {
            var schema = new GeneratorPresetSchema(PlanetKind, "Planet", typeof(ProceduralPlanet), null,
                "settings", "autoRegenerate", "updateCollider");

            schema.SetDefault("Default", "Earth-like planet with the original default settings.",
                () => GeneratorPresetSerializer.CaptureFromTemporary<ProceduralPlanet>(schema, "Default"));
            schema.AddBuiltIn("Rocky Moon", "Airless grey body: no ocean, low relief, many craters.",
                () => GeneratorPresetSerializer.CaptureFromTemporary<ProceduralPlanet>(schema, "Rocky Moon", p =>
                {
                    var s = new PlanetSettings
                    {
                        ocean = false, seaLevel = -0.4f, heightScale = 0.05f, frequency = 1.6f, ridgeStrength = 0.25f,
                        craterCount = 70, craterSize = new Vector2(0.03f, 0.16f), craterDepth = 0.45f, craterRim = 0.4f,
                        iceCaps = 0f, colorVariation = 0.05f, landSmoothness = 0.05f, seed = 731
                    };
                    s.landGradient = TwoToneGradient(new Color(0.33f, 0.32f, 0.31f), new Color(0.55f, 0.54f, 0.52f), new Color(0.80f, 0.79f, 0.77f));
                    p.Settings = s;
                }));
            schema.AddBuiltIn("Ocean World", "Mostly water with scattered islands and large ice caps.",
                () => GeneratorPresetSerializer.CaptureFromTemporary<ProceduralPlanet>(schema, "Ocean World", p =>
                {
                    p.Settings = new PlanetSettings { seaLevel = 0.32f, heightScale = 0.1f, frequency = 1.4f, iceCaps = 0.25f, seed = 4242 };
                }));
            schema.AddBuiltIn("Desert", "Dry planet: no ocean, dunes to red rock, no ice.",
                () => GeneratorPresetSerializer.CaptureFromTemporary<ProceduralPlanet>(schema, "Desert", p =>
                {
                    var s = new PlanetSettings
                    {
                        ocean = false, seaLevel = -0.1f, heightScale = 0.09f, ridgeStrength = 1.1f, iceCaps = 0f,
                        craterCount = 6, colorVariation = 0.1f, seed = 90210
                    };
                    s.landGradient = TwoToneGradient(new Color(0.86f, 0.71f, 0.45f), new Color(0.78f, 0.46f, 0.26f), new Color(0.52f, 0.28f, 0.18f));
                    p.Settings = s;
                }));
            return schema;
        }

        private static Gradient TwoToneGradient(Color low, Color mid, Color high)
        {
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(low, 0f), new GradientColorKey(mid, 0.5f), new GradientColorKey(high, 1f) },
                      new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
            return g;
        }

        // ------------------------------------------------------------------ Wave Function Collapse

        private static GeneratorPresetSchema CreateWaveFunction()
        {
            var schema = new GeneratorPresetSchema(WaveFunctionCollapseKind, "Wave Function Collapse", typeof(WaveFunctionGenerator), null,
                nameof(WaveFunctionGenerator.ruleSet), nameof(WaveFunctionGenerator.width), nameof(WaveFunctionGenerator.height),
                nameof(WaveFunctionGenerator.seed), nameof(WaveFunctionGenerator.maxAttempts), nameof(WaveFunctionGenerator.spacing),
                nameof(WaveFunctionGenerator.useXZPlane), nameof(WaveFunctionGenerator.generateOnStart),
                nameof(WaveFunctionGenerator.buildNavigation), nameof(WaveFunctionGenerator.navigationSettings));

            schema.SetDefault("Default (2D Sample)", "Default grid settings with the starter floor/wall rule set on the XY plane.",
                () => CaptureWaveFunction(schema, "Default (2D Sample)", GenerationDefaults.LoadWaveFunctionSample(), false, null));
            schema.AddBuiltIn("3D Modular Tiles", "Two-unit XZ tiles with 3D navigation.",
                () => CaptureWaveFunction(schema, "3D Modular Tiles",
                    WaveFunctionEditorUtility.LoadSample(WaveFunctionEditorUtility.SampleKind.Modular3D), true, Vector2.one * 2));
            return schema;
        }

        /// <summary>
        /// Builds a WFC preset from default component values plus a rule set (e.g. for a 3D sample:
        /// <c>WaveFunctionCollapse.AddBuiltIn("3D Sample", tip, () => CaptureWaveFunction(WaveFunctionCollapse, "3D Sample", ruleSet3D, true, Vector2.one * 2))</c>).
        /// </summary>
        public static GeneratorPreset CaptureWaveFunction(GeneratorPresetSchema schema, string name, WaveFunctionRuleSet ruleSet, bool useXZPlane, Vector2? spacing)
        {
            return GeneratorPresetSerializer.CaptureFromTemporary<WaveFunctionGenerator>(schema ?? WaveFunctionCollapse, name, g =>
            {
                g.ruleSet = ruleSet;
                g.useXZPlane = useXZPlane;
                g.buildNavigation = useXZPlane;
                if (spacing.HasValue) g.spacing = spacing.Value;
            });
        }

        // ------------------------------------------------------------------ Cellular Automata

        private static GeneratorPresetSchema CreateCellularAutomata()
        {
            var schema = new GeneratorPresetSchema(CellularAutomataKind, "Cellular Automata", typeof(global::CellularAutomata), null,
                nameof(global::CellularAutomata.Width), nameof(global::CellularAutomata.Height), nameof(global::CellularAutomata.nSteps),
                nameof(global::CellularAutomata.FillRate), nameof(global::CellularAutomata.floor), nameof(global::CellularAutomata.wall),
                nameof(global::CellularAutomata.portal), nameof(global::CellularAutomata.rules), nameof(global::CellularAutomata.useDataAssetRules));

            foreach (var entry in GenerationDefaults.CaveRules)
            {
                var e = entry;
                schema.AddBuiltIn(e.name, e.tooltip + " Uses the prefabs of the shared CellularAutomataData asset.",
                    () => GeneratorPresetSerializer.CaptureFromTemporary<global::CellularAutomata>(schema, e.name, ca =>
                    {
                        var data = GenerationDefaults.LoadCellularAutomataData();
                        if (data != null)
                        {
                            ca.floor = data.floorAutoomata;
                            ca.wall = data.wall;
                            ca.portal = data.Portal;
                        }
                        ca.rules = GenerationDefaults.LoadCaveRules(e.resource);
                    }));
            }
            return schema;
        }

        private static GeneratorPresetSchema CreateCaveRules()
        {
            var schema = new GeneratorPresetSchema(CellularAutomataRulesKind, "Cave Rules", typeof(global::CellularAutomataRules), null,
                "useFixedSeed", "seed", "overrideFillRate", "fillRate", "overrideSteps", "smoothingSteps", "birthThreshold",
                "survivalThreshold", "countCenterCell", "outOfBoundsMode", "forceBorderWalls", "minCaveSize", "clusterHandling",
                "maxMergeIterations");
            foreach (var entry in GenerationDefaults.CaveRules)
            {
                var e = entry;
                schema.AddBuiltIn(e.name, e.tooltip,
                    () => GeneratorPresetSerializer.CaptureFromObject(schema, GenerationDefaults.LoadCaveRules(e.resource), e.name));
            }
            return schema;
        }

        private static GeneratorPresetSchema CreateDungeonRules()
        {
            var schema = new GeneratorPresetSchema(DungeonRulesKind, "Dungeon Rules", typeof(DungeonGenerationRules), null,
                "useFixedSeed", "seed", "gridSizeMultiplier", "roomSpacing", "branchingMode", "minBranches", "maxBranches",
                "guaranteeRoomCount", "connectionMode", "loopChance", "teleportPlacement");
            foreach (var entry in GenerationDefaults.DungeonRules)
            {
                var e = entry;
                schema.AddBuiltIn(e.name, e.tooltip,
                    () => GeneratorPresetSerializer.CaptureFromObject(schema, GenerationDefaults.LoadDungeonRules(e.resource), e.name));
            }
            return schema;
        }

        // ------------------------------------------------------------------ Legacy level window

        /// <summary>
        /// Field names on the legacy window (global::CustomEditor). Private ones must carry [SerializeField]
        /// or they are reported as missing and skipped.
        /// </summary>
        public static readonly string[] LegacyLevelFieldNames =
        {
            "typeOfCreation", "floor", "GameDifficult",
            "horizontalSizeOfTheGrid", "verticalSizeeOfTheGrid", "maxHeight", "maxWidth", "minHeight", "minWidth", "roomPlacementSettings",
            "dungeonRules",
            "automataWidth", "automataHeight", "automatanSteps", "fillRate", "cellularAutomataRules",
        };

        private static GeneratorPreset CaptureLevel(GeneratorPresetSchema schema, string name, TypeOfCreation type, Action<LegacyLevelEditorPresetDefaults> configure)
        {
            return GeneratorPresetSerializer.CaptureFromTemporary<LegacyLevelEditorPresetDefaults>(schema, name, d =>
            {
                d.typeOfCreation = type;
                var menu = GenerationDefaults.LoadLevelMenuData();
                if (menu != null) d.floor = menu.FloorOfTheGrid;
                d.dungeonRules = GenerationDefaults.LoadDungeonRules();
                d.cellularAutomataRules = GenerationDefaults.LoadCaveRules();
                configure?.Invoke(d);
            });
        }

        private static GeneratorPresetSchema CreateConnectedRoomsLevel()
        {
            var schema = new GeneratorPresetSchema(ConnectedRoomsLevelKind, "Connected Rooms", typeof(global::CustomEditor), null,
                "typeOfCreation", "floor", "horizontalSizeOfTheGrid", "verticalSizeeOfTheGrid",
                "maxHeight", "maxWidth", "minHeight", "minWidth", "roomPlacementSettings", "GameDifficult");
            schema.SetDefault("Default", "100x50 grid, rooms 4-10 cells, original placement, physical corridors.",
                () => CaptureLevel(schema, "Default", TypeOfCreation.RoomsConnetedWithAStar, null));
            schema.AddBuiltIn("Spaced Rooms", "120x60 grid, 2-cell padding between rooms for corridors, failed rooms are skipped.",
                () => CaptureLevel(schema, "Spaced Rooms", TypeOfCreation.RoomsConnetedWithAStar, d =>
                {
                    d.horizontalSizeOfTheGrid = 120;
                    d.verticalSizeeOfTheGrid = 60;
                    d.roomPlacementSettings.roomPadding = 2;
                    d.roomPlacementSettings.placementRetriesPerRoom = 8;
                    d.roomPlacementSettings.rerollSizeOnRetry = true;
                    d.roomPlacementSettings.onPlacementFailure = RoomPlacementFailureMode.SkipRoom;
                }));
            return schema;
        }

        private static GeneratorPresetSchema CreateRogueliteLevel()
        {
            var schema = new GeneratorPresetSchema(RogueliteLevelKind, "Roguelite Dungeon", typeof(global::CustomEditor), null,
                "typeOfCreation", "dungeonRules", "GameDifficult");
            foreach (var entry in GenerationDefaults.DungeonRules)
            {
                var e = entry;
                schema.AddBuiltIn(e.name, e.tooltip,
                    () => CaptureLevel(schema, e.name, TypeOfCreation.RogueLite, d => d.dungeonRules = GenerationDefaults.LoadDungeonRules(e.resource)));
            }
            return schema;
        }

        private static GeneratorPresetSchema CreateCellularAutomataLevel()
        {
            var schema = new GeneratorPresetSchema(CellularAutomataLevelKind, "Cellular Automata Level", typeof(global::CustomEditor), null,
                "typeOfCreation", "automataWidth", "automataHeight", "automatanSteps", "fillRate", "cellularAutomataRules", "GameDifficult");
            foreach (var entry in GenerationDefaults.CaveRules)
            {
                var e = entry;
                schema.AddBuiltIn(e.name, e.tooltip,
                    () => CaptureLevel(schema, e.name, TypeOfCreation.Automata, d => d.cellularAutomataRules = GenerationDefaults.LoadCaveRules(e.resource)));
            }
            return schema;
        }
    }
}
