# ProceduralGenerationTool 2.0

A Unity project for generating tile maps, caves, connected rooms, roguelite dungeons, and planets. The editor window brings the methods and their examples together.

## Open the tool

Open the repository folder in Unity. The project is saved in Unity 2022.3 format and was checked with **2022.3.54f1** and **Unity 6.3.6f1**. On first open in Unity 6, Unity updates the project packages and imports the existing assets. The original 3D examples include `.blend` models, which Unity imports through Blender.

In Unity, choose **Tools > Procedural Generation > Open Tool Window**. Select a generator from the method picker. The same menu opens the **Planet Generator**, **Level Editor**, and **Manual Room Editor** directly.

## Wave Function Collapse

1. Select **Wave Function Collapse**, then choose **Create > 2D Sprites** or **Create > 3D Modular Tiles** in **Scene Generator**. Use **Apply 2D Sample** or **Apply 3D Sample** to switch the rule set and grid layout of an existing generator.
2. Set the grid width, height, spacing, and seed. The 3D starter kit uses 2 × 2 unit tiles on the XZ plane and includes floors, straight corridors, corners, junctions, dead ends, and solid rock.
3. Click **Generate** to create prefab instances under **Wave Function Output**, then **Frame** to see them in the Scene view. In Edit mode, generating and clearing support Undo.

Use **New…** in **Rule Set** to copy a sample or start with an empty asset. Add a prefab and a positive weight for each tile. A tile's north edge must match the south edge of its upper neighbour, and its east edge must match the west edge of its right neighbour. Labels are case-sensitive, blank matches blank, and the outer boundary is open.

The seed reproduces the layout for the same grid and rule set. The solver tries up to **Max Attempts** times on a contradiction and reports when it cannot find a layout. A failed generation preserves the previous result. The grid supports up to 65,536 cells. Enable **Generate On Start** to run the component when the scene starts.

For 3D prefabs, place the prefab pivot at the cell centre on the XZ plane and size the geometry to the grid spacing. North is local +Z and east is local +X. Use the rule's **Quarter Turns** to reuse a prefab in multiple orientations. Enter the labels for the edges after the turn. A rule set can carry its spacing and plane so **Use Rule Set Layout** can apply them together.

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

Open **Tools > Procedural Generation > Manual Room Editor** and choose **Create Workspace**. Use the tools in the Scene view or on the **Rooms** tab.

- **Place Room** previews a snapped footprint. Click to place it. Room size and anchoring are configurable before placing.
- **Select** picks an existing room or corridor. Use the room handles to move, resize, or adjust doors. Shift-click picks an individual prefab instance.
- **Connect Doors** takes two door or wall clicks. A valid route becomes a corridor and creates any required doors in the same Undo step. The router uses a clear L path or searches for a detour around rooms and corridors. For hand-drawn routes, use **Paint Cells In Scene** in the corridor Inspector.

Press **Esc** to cancel the current selection or leave the active tool. Use **Gameplay** to bake navigation or populate the workspace.

In **Gameplay > Room Triggers**, choose an action and click **Place in Scene**, then click a grid cell. For **Open Doors** or **Activate Objects**, click the targets in the Scene view and choose **Done**. A manual doorway uses its own interactive panel when available, or gets a blocking gate that follows the doorway when you edit the room. Inactive objects in the workspace have yellow pick markers. Select a trigger and choose **Pick Targets in Scene** to add more targets, or edit the lists and **On Triggered** callbacks in Gameplay or the Inspector.

In **Palette**, inspect the floor, wall, corner, door, and corridor prefabs. Choose **Save Copy As…** to make a workspace-specific palette. Changes made to prefab slots in the panel update the managed pieces that use them. Select an individual piece in the scene to apply a swap to that cell. **Refresh All** applies edits made to the palette elsewhere in Unity.

Use **Legacy > Convert All** to make editable copies of rooms and corridors built by the original generator. The conversion retains the original scene objects. The new layout and its prefab assignments are saved with the scene.

## Presets and default rules

Use **Presets > Save New…** to save settings to a project asset. Select it from the preset picker and choose **Apply** to restore the values, or **Reset to Default** to load the method's starter configuration. Applying a preset supports Undo. Presets save references to reusable assets such as rule sets. To experiment with the rules themselves, make a copy of the rule asset first.

The **Level Editor** has preset lists for **Cellular Automata**, **Connected Rooms**, and **Roguelite Dungeon**. It also lets you assign the included Classic, Open Caverns, Single Cave, Branching, and Loops rule assets. Select a method from the main window to open its example scene.

| Method | Where to configure rules | Scene in `Assets/ProceduralGeneration/Scenes/` |
| --- | --- | --- |
| Cellular Automata | **Cellular Automata Rules** controls the seed, birth and survival thresholds, borders, and how caves are joined or filtered. | `ExempleAutomata.unity` |
| Connected Rooms | **Room Placement Settings** controls placement retries, room padding, corridor attempts, and NavMesh generation. | `ExempleRandoomRoomsWaveFunction.unity` |
| Roguelite Dungeon | **Dungeon Rules** controls the seed, branching, loops, room spacing, and portal placement. | `ExempleDungeonRogueLite.unity` |

## Level content and navigation

In **Level Editor > Level Content**, add an entry for each prefab or empty spawn point. Set its requested **Count** and **Height Offset** from the floor surface. Use **Bounds Bottom** to align the bottom of the model, or **Pivot** to offset the prefab origin. Automatic height uses +Y for XZ maps and −Z for XY maps viewed from the front. Choose +Y for platformer prefabs that need vertical clearance. The default placement fills distinct anchors first and can share them to reach the requested count. **Distinct Only** reports a shortfall when there are fewer valid anchors than requested.

Store reusable entries in an **Assets > Create > Procedural Generation > Level Population Profile** asset. Assign a profile to a level, a manual workspace in **Gameplay**, or a WFC generator in **Level Content**. WFC places content on baked walkable cells or on explicit **Level Population Anchor Point** components in tile prefabs. In manual rooms, floor cells are used automatically and authored anchor points can override them per room.

Connected rooms bake a NavMesh after corridor routing when **Build Nav Mesh** is enabled. The 3D WFC sample enables **Build Navigation**. In the manual editor, choose **Gameplay > Bake Navigation** after editing the layout. Navigation is scoped to the generated layout's geometry, with layer, geometry and agent settings available. Use **Exclude From Generated Nav Mesh** on scenery that should be omitted. For a manually baked scene, the generated surface can rebuild when entering Play Mode.

Open **Tools > Procedural Generation > Enemy Examples** to create a playable sandbox for the 2D top-down pursuer, 2D platform patroller, or 3D shooter. Press **Play** to see the enemies and spawners act. The folder `Assets/ProceduralGeneration/Resources/EnemyExamples` contains the example prefabs. Assign a target or tag the scene's player `Player`. The 3D shooter can use a baked NavMesh for pursuit.

## Room prefabs and triggers

In **Level Editor**, expand a room or map, then choose **Room Prefabs and Triggers > Add…**. **Place Prefab** places a prefab on the generated floor using **Placement Chance**, including entries saved with older versions.

- **Trigger – Open Doors** calls **Open** on the assigned **Room Event Door** components. Leave the door list empty to find these components under the generated room prefab. Assign each door component a separate blocking panel to hide when opened.
- **Trigger – Activate Objects** enables the listed scene objects. They can start inactive.
- **Trigger – Custom Unity Event** runs your **On Triggered** callbacks. The door and activation actions also support additional callbacks in this same field.

By default the trigger runs once when a collider tagged `Player`, or a collider under a parent tagged `Player`, enters. Enable **Repeat On Enter** to run it on subsequent entries. For hand-built layouts, use **GameObject > Procedural Generation > Room Trigger (2D)** or **Room Trigger (3D)**. To see all three actions together, open **Tools > Procedural Generation > Room Events > Create Demo** and press **Play**.

For the original tools and illustrations, see the [Spanish manual in the original repository](https://github.com/edu1010/ProceduralGenerationTool#readme).
