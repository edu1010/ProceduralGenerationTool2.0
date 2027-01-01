# ProceduralGenerationTool 2.0

A Unity project for generating tile maps, caves, connected rooms, roguelite dungeons, and planets. The editor window brings the methods and their examples together.

## Open the tool

Open the repository folder in Unity. The project is saved in Unity 2022.3 format and was checked with **2022.3.54f1** and **Unity 6.3.6f1**. On first open in Unity 6, Unity updates the project packages and imports the existing assets. The original 3D examples include `.blend` models, which Unity imports through Blender.

In Unity, choose **Tools > Procedural Generation > Open Tool Window**. Select a method from the top of the window.

## Wave Function Collapse

1. Select **Wave Function Collapse**, then **Create New** in **Scene Generator**. The component starts with the included floor and wall rule set.
2. Set the grid width, height, spacing, and seed. Turn on **Use XZ Plane** for a ground grid, or leave it off for an XY grid.
3. Click **Generate** to create prefab instances under **Wave Function Output**, then **Frame Output** to see them in the Scene view. In Edit mode, generating and clearing support Undo.

Use **Create New…** in **Rule Set** to copy the sample or start with an empty asset. Add a prefab and a positive weight for each tile. A tile's north edge must match the south edge of its upper neighbour, and its east edge must match the west edge of its right neighbour. Labels are case-sensitive, blank matches blank, and the outer boundary is open. To use different rotations, author a prefab and matching edge labels for each orientation.

The seed reproduces the layout for the same grid and rule set. The solver tries up to **Max Attempts** times on a contradiction and reports when it cannot find a layout. A failed generation preserves the previous result. The grid supports up to 65,536 cells. Enable **Generate On Start** to run the component when the scene starts.

## Procedural planets

Open **Tools > Procedural Generation > Planet Generator** and click **Create**. Adjust the seed, radius, subdivisions, terrain, and colour gradients. Enable the ocean, add craters, or adjust the polar ice for different surfaces. Use **Generate** to rebuild the mesh and **Frame** to see it in the Scene view.

The component rebuilds its mesh from the saved scene settings. Use **Save Mesh…** to store the current result as a Unity mesh asset. The included surface material uses vertex colours with Unity's Built-in Render Pipeline.

The generator builds a welded icosphere and applies seeded radial displacement on the CPU. The project took general inspiration from [Sebastian Lague's Solar System experiment](https://github.com/SebLague/Solar-System/tree/Development).

### Terrain detail

In **Texturing**, set **Surface Mode** to **Terrain Detail**. The mode uses sea level, slope, and local curvature to blend soil, rock, deposits, and water. **Rock Slope**, **Blend Softness**, and **Curvature Strength** control where the layers appear. **Vertex Color** remains the default.

The included **Planet Surface** material adds procedural detail and accepts optional **Soil Detail** and **Rock Detail** textures. Duplicate the material to give one planet a different surface. Saved meshes retain the layer weights and display them with the Planet Surface shader. This option takes inspiration from the terrain texturing section of *Creating Spherical Worlds* by Kate Compton and colleagues.

## Connected rooms

**Connect Rooms** searches for walkable corridors between separate groups of rooms, trying nearby rooms and their available outward-facing doors first. The inspector reports how many groups remain disconnected and where to find their rooms. Use **Room Padding** to leave routing space, and **Use Fixed Seed** to reproduce placement in a new grid.

Turn on **Allow Portal Fallback** if you want to link the remaining groups with paired portals after corridor routing finishes.

## Manual room editor

Open **Tools > Procedural Generation > Manual Room Editor** and choose **Create Workspace**. In **Rooms**, add a room or select an existing one to change its footprint, position, and doors. **Connect Doors** lays an L-shaped corridor between two selected doors. For custom routes, use **Paint Cells In Scene** in the corridor's Inspector.

In **Palette**, inspect the floor, wall, corner, door, and corridor prefabs. Choose **Save Copy As…** to make a workspace-specific palette. Changes made to prefab slots in the panel update the managed pieces that use them. Select an individual piece in the scene to apply a swap to that cell. **Refresh All** applies edits made to the palette elsewhere in Unity.

Use **Legacy > Convert All** to make editable copies of rooms and corridors built by the original generator. The conversion retains the original scene objects. The new layout and its prefab assignments are saved with the scene.

## Rules and examples

The **Open Example Scene** button is available for each existing method. **Open Legacy Level Editor** opens the original multi-level workflow and exposes the new rule settings for those methods.

| Method | Where to configure rules | Scene in `Assets/ProceduralGeneration/Scenes/` |
| --- | --- | --- |
| Cellular Automata | Create **Assets > Create > Procedural Generation > Cellular Automata Rules**. Assign it on the component or in the legacy editor. The asset controls the seed, birth and survival thresholds, borders, and how caves are joined or filtered. | `ExempleAutomata.unity` |
| Connected Rooms | Expand **Room Placement Settings** in the legacy editor or on a `RandomRoomPlacementManager` with an initialized grid. Configure retries, room padding, corridor attempts, and NavMesh generation. | `ExempleRandoomRoomsWaveFunction.unity` |
| Roguelite Dungeon | Create **Assets > Create > Procedural Generation > Dungeon Generation Rules** and assign it to **Dungeon Rules** in the legacy editor. The asset controls the seed, branching, loops, room spacing, and portal placement. | `ExempleDungeonRogueLite.unity` |

For the original tools and illustrations, see the [Spanish manual in the original repository](https://github.com/edu1010/ProceduralGenerationTool#readme).
