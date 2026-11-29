# LiveMapEditor v0.9.4 User Guide

[简体中文](UserGuide.zh-CN.md) · [Mod overview](../README.en.md) · [Quick reference](QuickReference.en.md)

For Celeste mappers familiar with rooms, tiles, decals, entities, triggers, and stylegrounds. The guide follows **v0.9.4** as its workflow baseline. See the [v0.9.4.2 Beta release notes](Release-v0.9.4.2.md) for verification status. Bold UI names refer to on-screen labels or tooltips.

## Contents

1. [Installation and first edit](#start)
2. [Workspace and interface](#workspace)
3. [Selection, input, and camera](#basics)
4. [FG and BG Tiles](#tiles)
5. [FG and BG Decals](#decals)
6. [Decal radial menu](#radial)
7. [Stylegrounds](#styles)
8. [Entities and Triggers](#objects)
9. [Property Gizmos](#property-gizmo)
10. [Inspector controls](#inspector)
11. [Environment](#environment)
12. [Runtime Variables](#variables)
13. [Materials](#materials)
14. [Minimap and room navigation](#chapter)
15. [Saving, exporting, and recovery](#saving)
16. [Complete shortcut reference](#keys)
17. [Mapping walkthroughs](#examples)
18. [Troubleshooting](#troubleshooting)
19. [Compatibility and limits](#compatibility)

<a id="start"></a>
## 1. Installation and first edit

1. Use a Celeste installation with **Everest 1.6662.0 or a version that satisfies that dependency**. The v0.9.4 save flows were tested on Celeste 1.4.0.0-fna with Everest 6696. Close the game and put the Release ZIP in that installation's **Mods** folder. Leave the archive intact and enable one copy of LiveMapEditor. Also load the map and its usual helpers and asset packs. **AuspiciousHelper** is optional for the Channels tab. **Lönn** is a separate tool for working with exports.
2. Enter a playable room after any transition or respawn. Press **F8**, the factory shortcut, to enter the editor. Press it again or click **Exit editor** to leave. If the side panels are closed, use the panel icons on the right of the toolbar to open **Resources** and **Inspector**. The world starts paused. Press **P** or use the play button in the footer to run it, and press again to pause.
3. Click **FG Decals** in Resources, then click the active category again for the full library or use the folder button in the toolbar. Choose a thumbnail, move over the scene, and click to place. Right-click or press **Esc** to leave placement. Click the placed decal, drag it, or change **Rotation**, **Color**, or **Alpha** in Inspector. Use **Ctrl+Z** to undo and **Ctrl+Y** to redo.
4. Use the toolbar disk icon or **Ctrl+S** to save. Use **Ctrl+Shift+S** to choose a separate .bin for Lönn. See [saving and recovery](#saving).

<a id="workspace"></a>
## 2. Workspace and interface

| Area | What it does |
| --- | --- |
| Left of toolbar | **Save map**, **Undo**, **Redo**, **Grid**, the folder for **Browse current category**, and **Quick shelf**. The remaining controls on that side belong to the current category. |
| Right of toolbar | **Layers** opens visibility and solo controls. The lighting icon opens **Environment** and the waveform opens **Runtime variables**. The remaining icons switch layout, open side panels, and exit. |
| Resources | Choose FG/BG Tiles, FG/BG Decals, Stylegrounds, Entities, or Triggers. The first click changes category. Click the active category to open its full library. The panel can also show the active material or styleground list. |
| Inspector | Shows placement draft or selection fields. Search and collapsible groups keep long lists manageable. The folder next to the object name is **Locate in asset library**. |
| Bottom | The **Quick shelf** can dock or overlay and shows Favorites or Recent. The status bar carries coordinates, tile cell, zoom, pause state, relevant layer controls, unsaved-edit status, and runtime update notices. Pause or resume at the far right. |

Use the workspace icon to switch **Docked** and **Overlay**. In Docked, use the adjacent **Fit / Crop** icon. Fit scales the complete native picture and can leave black bars. Crop preserves the native display scale and clips the edges. The camera center and editor zoom carry over. Overlay panels sit over the edges and retain your Docked preference for later. Open, close, or **Pin** the left and right panels independently. Narrow windows can temporarily float panels and restore the saved Pin choices when widened. **Tab** temporarily stows the main UI and preserves your workspace choices.

Materials have three forms. Use **Quick shelf**, the **Floating browser**, or the **Full library**. The toolbar folder normally opens the floating browser. The library also has form buttons, and texture replacement offers floating and full browsers. Variables, the focused chapter map, Environment, and other modal tools keep the current scene projection when opened. Their controls receive the mouse while under the relevant window. Hover an icon for the tooltip. In **Mod Options → LiveMapEditor**, turn **UI Animations** off or change **UI Animation Speed** (100 is baseline, range 25–300). These settings change how the UI transitions while scene edits and coordinate readings remain immediate. Tooltips appear after a brief hover. In a narrow window, close the other panel or bring the relevant panel forward.

<a id="basics"></a>
## 3. Selection, input, and camera

- Left-click a decal, entity, or trigger to select it. **Shift+click** adds or removes an object. Drag empty space to box-select, **Ctrl+left-drag** forces a box, and **Ctrl+Shift+left-drag** adds box hits to the selection. Drag a selection to move it. Repeated clicks at an overlap cycle the candidates. With at least two candidates under the pointer, default **F10** brings up a picker that can also switch to the chosen category.
- **Middle-drag** pans once the movement threshold is reached. This works while paused or running. While running, releasing the button returns camera control to normal follow. A **middle-button tap** or default **F6** is for the [radial menu](#radial). With the world paused, scroll over the scene to zoom around the pointer. Use pause when you need persistent editor zoom. Scrolling over a modal, browser, or focused map acts on that UI.
- The footer labels **World** and **Screen**. The source icon distinguishes pointer, single object anchor, and group transform center. Screen coordinates use the native 320×180 picture and can extend beyond it for selected objects. Black bars and UI do not report pointer coordinates. Hover to see available precision and click to copy. Snap does not quantize this readout.
- **G** toggles the 8×8 grid overlay. Decals, entities, and triggers have a separate **Toggle 8-pixel snap** toolbar control. Disable it for pixel placement. Tiles use the native tile grid.
- **Ctrl+C / Ctrl+V** copy and paste supported selections. Keep the pointer over the scene for object paste. Tile paste can fall back to the current selection. **Delete** removes the applicable selection and **Ctrl+Z / Ctrl+Y** undo and redo across categories. **Esc** first handles the focused field, popup, or gesture, then the active tool's placement or selection.
- While paused, edit the scene or variables with gameplay input suspended. While running, control Madeline to test movement, collision, triggers, and animation. Text fields take the relevant keystrokes, including Delete. Wind, particles, triggers, and helpers still follow their ordinary game rules.

<a id="tiles"></a>
## 4. FG and BG Tiles

Select **FG Tiles** or **BG Tiles** in Resources. Click the active category again or use the folder to open the **Tileset library**. The library follows the map's active FG/BG Tileset XML and loaded textures. Cards show the full texture, Tile ID, and name. The library supports switching FG/BG, Favorites, Recent, and thumbnail sizing. Everest must be able to load the map's custom XML and textures.

| Tool | Scene action |
| --- | --- |
| **Brush** | Click one cell or left-drag continuously. The stroke fills gaps between sampled cells. |
| **Erase** | Click or drag across cells to clear. |
| **Rect** | Left-drag the rectangle and release to fill it with the active tile. |
| **Fill** | Click to flood the four-connected region with the same original Tile ID. |
| **Pick** | Click an existing tile in the active layer to pick its material. |
| **Select** | Drag a region. **Ctrl+C** copies, **Ctrl+X** cuts, **Ctrl+V** pastes, and **Delete** clears. **Esc** or right-click over the scene clears the region selection. |

Edits are clipped to the room. Cross-layer paste only uses IDs the destination tileset recognizes. A stroke, rectangle, or paste is one history step. Live autotiling uses Celeste's rules, including custom rules. A native room reload may pick different random variants. FG updates collision and the native lighting inputs. BG is decorative. New foreground solids skip empty cells intersecting the player, so move Madeline aside before filling them. Hiding FG only changes the editor preview and leaves collision in effect.

<a id="decals"></a>
## 5. FG and BG Decals

1. **Browse and place.** Open the relevant category, browse the folder tree, search paths, and choose a thumbnail. The tree and tile grid scroll independently. Static decals and recognized animations are grouped as assets. **Pin open** keeps the browser up after selection. Choosing an asset creates a **Placement preview** with editable layer, scale, angle, color, Alpha, and Depth. Click repeatedly to place. Right-click or Esc returns to **Select**. Each placement is one map edit. The draft stays out of map history.
2. **Select and transform.** Click, Shift-click, or box-select. On the **Transform Gizmo**, drag inside to move, the corners for uniform scale, side handles for single-axis scale, and the upper handle to rotate. Shift fine-tunes scaling or snaps rotation to 15°. Use corner handles when scaling differently rotated decals along one axis would shear the selection. Toolbar controls flip horizontally or vertically and rotate 90° clockwise. With **Delete tool**, clicking a selected decal deletes that selection.
3. **Color and opacity.** Click the swatch for the hue ring, saturation/value triangle, and vertical Alpha control. Color accepts six-digit **RRGGBB** and keeps the current alpha, or eight-digit **RRGGBBAA** including alpha. The palette's RGB field accepts three 0–255 values. Exact decal Alpha is a whole percentage from 0 to 100. Zero is fully transparent and 100 is fully opaque. The palette eyedropper samples the final scene RGB and preserves alpha. One continuous adjustment is one undo step.
4. **Depth and layer.** Smaller Depth draws closer to the front. Without a registry override, FG defaults to −10500 and BG to 9000. Depth accepts signed 32-bit integers. It is separate from the FG/BG map list. Use **Layer** in Inspector for a selection or placement draft. Changing category changes the current editing target. Exports use Everest's native depth field. See [radial controls](#radial).
5. **Batch editing.** **Mixed** indicates divergent values. **Offset** adjusts each decal from its own value and is useful for moving X or Y without breaking spacing. **Set value** assigns the same value to the active field. Using an absolute X or Y on a group lines up that axis. Edits to color, alpha, depth, and layer are also scoped to the selected decals and the requested field. Exact relative Alpha takes −100 to 100 percentage points. The chain next to Scale Y links the two scale axes.
6. **Replacement and eyedroppers.** Select placed decals and use **Replace selected decal textures**. Hover to preview in the live scene. Click or press Enter to confirm, or Escape to cancel. The rest of the object data carries over. **Locate in asset library** highlights the source. For ordinary material selection use the library or locate feature. Use **Pick decal and attributes** to lift the texture and reusable properties into a placement draft. The palette has its own RGB-only eyedropper.
7. **Visibility and compatibility.** Use the eye and **Solo** star in **Layers**. Hidden decal layers are excluded from editing. Leaving Solo restores the prior visibility state. **Show all layers** restores visibility. Check complex Decal Registry effects, custom rendering, and unusual hitboxes with the target mod set. Exported alpha uses RRGGBBAA. Retain LiveMapEditor when checking equivalent alpha blending on the tested Everest build.

<a id="radial"></a>
## 6. Decal radial menu

With a placement draft or selected decals, move over the scene and tap middle click or use default **F6**. Either can open or close the radial menu. A middle-button gesture that passes the drag threshold pans the scene. While adjusting a draft, the preview stays at the point where you opened the menu. For placed objects, preview occurs at their scene positions and only committed changes enter history.

| Action | Use |
| --- | --- |
| **Scale / Rotation** | Show scene transform handles and drag to preview. Shift fine-tunes scale or snaps rotation to 15°. |
| **Flip X / Flip Y** | Flip immediately along the corresponding axis. |
| **Color** | Open the hue ring, saturation/value triangle, vertical Alpha control, and scene color sampler. |
| **Alpha / Depth** | Move the pointer horizontally. Shift fine-tunes Alpha. Depth accumulates at the rates below. Click the adjustment area or press Enter to commit the numeric gesture. |
| **Reset** | Restore the draft baseline from the asset or picked decal. For placed decals, restore baseline position, rotation, and scale. |

| Depth modifier | Change per logical pixel |
| --- | ---: |
| **Shift** | 1 |
| None | 10 |
| **Ctrl** | 100 |
| **Ctrl+Shift** | 1000 |

Switch rates during the drag without jumping at a stationary pointer. Double-click the numeric box at the top while adjusting radial Depth, or double-click Depth in Inspector, to type an exact integer and press Enter. Esc or right-click cancels an uncommitted radial adjustment. Closing the wheel leaves draft placement separate from the gesture.

<a id="styles"></a>
## 7. Stylegrounds

1. In **Stylegrounds**, Resources turns into a single icon navigation strip. The teal icon and short underline indicate the selected category. Hover for the category name. Use **BG / FG** above the tree to switch layers. Reclick the category or use the folder to open the library. Browse by source, texture, or Placement. Clicking a material adds it immediately to the active chapter-level list. A plugin may only allow a particular side of the scene.
2. Select an item on the left. Toolbar controls **Duplicate styleground**, **Delete styleground**, **Move earlier / Move later**, and **Move to other layer** act on that selection. Delete also works from the keyboard. Drag to reorder siblings on the same layer and in the same group. The eye toggles the selected styleground's editor preview.
3. Inspector exposes native fields and supported helper metadata. Native Parallax Alpha is a numeric field with integrated progress. Drag in the same row or double-click to type a percentage. Room and flag conditions use native **only / exclude / flag / notflag** fields. Test a live condition in [Variables](#variables). Edit the condition itself to save it with the map.
4. **Apply** is the native Lönn group. Use **New Apply group** and edit its **_name** and shared fields in Inspector. Shift-click adjacent siblings and use **Group selected siblings**. Drop on the center of a group to nest, on the top of a row to insert before it, or on the empty canvas below the tree to move to the end of the root list. Use **Move out of group** for an ordinary item. Dissolving a group with shared fields is blocked until you move its children explicitly and check their effective fields. Search retains the ancestors of matches and restores the saved expansion display when cleared. Groups support copying, deletion, ordering, temporary visibility, and Solo.
5. The .bin preserves nested Apply and its names using the Lönn format. The tested Everest native loader only expands one level. When LiveMapEditor is enabled, it projects the nested hierarchy into native runtime backdrops. For playback with LiveMapEditor disabled, arrange groups into one level and check the resulting conditions and order.
5. Native Parallax can often update in place. A backdrop that needs reparsing is rebuilt locally on commit, which can reset particles, random state, or animation phase. Resume the game to watch the effect update and test the room conditions. **Conditions off** means the requirements are unmet, **Eligible** means the native instance is eligible but has not appeared, and **Visible** means it is showing. Check the layer, conditions, and editor visibility. In this category, foreground effects suppressed by ExtendedVariantMode's zero-opacity setting can still appear for preview. Leaving the category returns to the actual Variant setting.

<a id="objects"></a>
## 8. Entities and Triggers

- Open the relevant library, browse by helper or name, and choose a **Placement**. Click the scene to place, then right-click or Escape to stop. **Select objects** returns to selection. Available fields come from loaded Lönn definitions plus existing map data.
- Drag an object to move it. Resizable objects expose the edges and corners allowed by their definitions and keep the opposite side fixed. You can edit x, y, width, and height directly. Shift selection and box selection support moving, copying, pasting, and deleting a group. Inspector takes its fields from the active object. Ordinary field edits can apply to selected objects of the same type and layer. Other types keep their values.
- Drag an individual node or type its coordinates. The node toolbar presents **+ / Del / Up / Dn** when valid for that object. Delete removes the selected node first. Moving the base object preserves the coordinates of unselected nodes. Pasting a copy preserves the nodes' offsets from the copied object.
- In **v0.9.1**, a region whose plugin draws a recognized closed boundary can be moved as a whole. Drag its vertices independently, or Alt-click an edge to insert a vertex. The Inspector still accepts exact coordinates. Open paths retain independent node movement.
- In **Triggers**, use the outline to inspect its region and nodes. Resume the world and send the player through the region to test actual behavior. The overlay marks the editing geometry. Invocation follows the native trigger logic.
- After a drag or committed field change, supported objects update in place or rebuild locally. **Native instance** indicates a live instance. Look for distinct notices for a queued change, a player overlap, a needed reload, or a failed update. For **Reset room to apply**, use **Reload current room**, **Ctrl+R** in Entities/Triggers, or **Reload** on the chapter map. Some chapter-global objects need a full chapter re-entry. Keep the world paused while laying out objects, then press P to test gameplay.

<a id="property-gizmo"></a>
## 9. Property Gizmos

A **Property Gizmo** maps an existing numeric field to an on-canvas handle. With one entity or trigger selected, click the arrow beside an eligible number. Choose **Radius**, **Angle**, **Rectangle**, or **Vector**. Rectangle and Vector require a second, distinct numeric field. You can bind multiple gizmos for one object type, one per primary field.

Each handle shares its color with the matching Inspector icon. Equal-radius handles point in different directions. Hover a handle or its field icon to highlight its counterpart. A drag affects just that binding and commits one undo entry. Escape or right-click cancels. Shift fine-tunes distances and snaps angles to 15°. Click the shape icon to edit, **Hide / Show**, or **Remove binding**. **Advanced** sets pixels or degrees per field unit and reverse direction. For radians, use approximately 57.29578 degrees per unit. Bindings are stored locally by object type and introduce no map fields.

**InvisibleLight example.** With DBBHelper loaded, select **DBBHelper/InvisibleLight**. Search the Inspector, if needed, for **bloomRadius**, **startFade**, and **endFade**. Open the icon beside each one and choose **Radius** three times. Clear the search. Give all three the same valid value, then drag each colored handle separately and verify the matching field, light, and undo. The binding is your mapping. The helper owns the fields' meaning and the effect's initialization and update behavior.

<a id="inspector"></a>
## 10. Inspector controls

| Control | Use |
| --- | --- |
| Numbers | Drag ordinary numeric fields. Click to type. Double-click ranged progress fields and Depth to type exactly. Shift fine-tunes while dragging. Passive floating-point labels use fewer decimals than the editable value. |
| Booleans and options | Click a true Boolean switch. Click an option field to open its list and scroll as needed. Fields declared as free text remain text. |
| Text and colors | Enter commits a single line, Ctrl+Enter commits multiline, and Esc cancels. Click a swatch for the color controls available on that field. |
| Search and groups | Filter by field name. Click a group heading to expand or collapse. Matching groups open during a search. Property Gizmo **Advanced** starts collapsed. |
| Reset | The circular arrow returns a modified field to its editing baseline. Alt+click uses the Placement default for an Entity, Trigger, or Styleground field when LiveMapEditor has a reliable one. |
| Helper fields | Supported metadata renders numbers, Booleans, options, colors, multiline text, and raw scalars. When editing a value as raw text, follow the helper's format. Unknown source fields are preserved. |

<a id="environment"></a>
## 11. Environment

Use the lighting icon to open **Environment · chapter preview**. Adjust **Darkness**, **Bloom base**, **Bloom strength**, and choose a **Color Grade**. Darkness and Bloom Base use bounded percentages. Bloom Strength is non-negative. **Light / Bloom / Grade / Distort** toggle effects for preview.

| Action | What it does |
| --- | --- |
| Preview while open | Draw the room with the draft values. |
| **Apply** | Commit supported chapter defaults into history and close. Save and Save As write them with the map. |
| **Reset** | Return to the applied chapter settings captured when the panel opened, with unset values following live defaults. Restore the four preview toggles. |
| **Cancel / Esc / click outside** | Discard the draft and close. While typing, Esc first clears text focus. Use Undo to reverse already-applied chapter edits. |

Native export fields are **DarknessAlpha, BloomBase, BloomStrength, and ColorGrade**. Preview toggles stay in the editor. Room logic, triggers, events, and helper controllers can still override chapter defaults at runtime. Test with the world running and across room transitions. Distortion can displace rendered pixels while the grid still represents undistorted world coordinates.

<a id="variables"></a>
## 12. Runtime Variables

Click **Runtime variables** in the toolbar. Drag the header to move it and the right edge to resize it. Click the cross to close. The header pin is **Keep**, which keeps the window available when using Tab or leaving the editor. Each row has its own **Pin** to move it to the top. **Watch** adds a name without replacing the search query. Watches are runtime state. The window width is a local editor setting.

- **Session Flags** shows observed and watched flags. Click **True / False** to toggle. A watched flag can remain visible while false. Search also filters pinned rows.
- **AUSP Channels** requires a compatible AuspiciousHelper API. Click a writable value, enter a finite number, and press Enter. You can watch a valid writable name and assign its initial value. $ channels take 0 or 1, # channels take signed 32-bit integers, and ? channels use single-precision values. **RO** means read-only. Some internal or computed channels and @ flag aliases are owned by the helper.
- Variables work while paused and running. Runtime logic can write over your manual change. Debug writes live in the current game state. To make an initial value repeatable in a map, edit the object or condition that initializes it. Runtime debug writes do not enter export or map undo history.

<a id="materials"></a>
## 13. Materials

- **Thumbnail grid / Compact cards / Text list** at the bottom of the library change the material arrangement. Each category remembers a view. Triggers and Stylegrounds start with compact cards. The separate window-form buttons still open the Quick shelf, Floating browser, or Full library.
- An **Info** icon appears when a sourced description is available. Hover for a short view or click to read and scroll the original text in the library. It remains open across layout changes. Hover annotated field labels in Inspector to read original field descriptions. The editor sources those strings from recognized Lönn language entries or available field metadata.
- **Browse** shows materials for the active category. Decals use a path tree, tiles show Tile ID and name, and Entities, Triggers, and Stylegrounds can be filtered by source and Placement. Scroll in a pane to browse and use the plus/minus thumbnail controls where available. Library forms share the category and relevant browsing state.
- Use the **+ / ★** control on a card to toggle **Favorites**. **Recent** tracks actual use, such as placing, painting, or adding a material. Browsing by itself is not recorded. Entity, Trigger, and Styleground favorites identify a specific Placement, and FG/BG tiles have separate lists.
- Select one decal, entity, trigger, or the current styleground. Open its library and use **Save selection**. Name it and press Enter. In **Presets**, click the card to reuse it. The small **R** renames it, and two clicks on **X** confirm deletion. Object presets preserve fields, native data types, size, and relative node layout. New placements receive new object IDs.
- **Locate in asset library** on Inspector highlights the source material. Records for missing resources or helpers can appear as **Unavailable** and resolve again after the dependency is restored. Favorites, Recent, and presets are local to **LiveMapEditor-materials.jsonl** in the active Everest settings directory.

<a id="chapter"></a>
## 14. Minimap and room navigation

The corner **Minimap** shows room terrain, current room, and player position, including unexported terrain edits. In corner mode it leaves mouse input alone. Default **M** toggles focus. Esc or the close button returns to the corner. In focus, pan with middle or right drag and zoom around the pointer with the wheel. Type a name in **Search rooms** and press Enter or click **Next**. **Locate** finds the active room and **Overview** fits the chapter.

Click to select and double-click a room with a valid spawn to travel. **Reload** uses the native current-room load to apply pending edits. Navigation keeps the current Session and in-memory chapter edits and history. Normal room initialization can still change runtime values. Use **Show mini / Hide mini**, **Corner**, **Size**, and **Alpha** to adjust the minimap. This view is read-only. Create, remove, rename, move, or resize rooms in Lönn.

<a id="saving"></a>
## 15. Saving, exporting, and recovery

1. **Save** (**Ctrl+S**) writes the full chapter to the .bin Everest loaded from a folder mod. If the source is an original Celeste map, a mounted ZIP, an unverified file, or a file that changed externally or cannot be written, the editor explains the issue and opens **Save As**. Everest keeps mounted ZIP archives open for asset reads.
2. **Save As** (**Ctrl+Shift+S**) opens a path field with a suggested .bin in **LiveMapEditor Exports** under the current Celeste installation. Enter a full path or a path relative to that folder, including the file name. Existing destinations require a separate **Overwrite** confirmation. **Save As** leaves the source binding in place for the next **Save**. Both commands are available from the toolbar disk icon. Everest may reload the chapter after a source write. Reopen the editor to continue the same history. Change the shared letter key in **Settings → Shortcuts**.
3. Before the first overwrite, LiveMapEditor preserves the destination's original bytes in a sibling file ending in **.lme-original.bak**. Keep that file to restore the original. The editor writes and validates a temporary file before replacing the destination. Successful writes update **Unsaved changes** and retain Undo/Redo. Failed writes retain the edits and recovery points.
4. The saved .bin preserves untouched rooms, native chapter structure and unknown fields. Open it in Lönn with the map's helpers and assets available. See the [native loader limit](#styles) for nested Apply. Within a game process, edits and history persist across editor entry, death and room changes in the chapter.
5. **Auto save** writes recovery points under **LiveMapEditor Recovery** in Everest's Saves directory. After an unexpected exit, open the same chapter and use **Restore** or **View points**. **Ignore** or Esc keeps the points. **Discard** requires **Confirm**. Recovery restores edits without restoring the previous process's undo stack, and it only applies compatible points. Successful manual saves mark the recovery points they cover as handled.

| Data scope | Examples | Where it goes |
| --- | --- | --- |
| Persistent map data | Tiles, decals, entities, triggers, nodes, stylegrounds, applied chapter defaults | Map history and exported .bin |
| Local editor settings | Bindings, workspace, Property Gizmos, Favorites, Recent, presets | Everest settings and the materials file |
| Game runtime state | Flags, Channels, temporary instance positions, current trigger state | The live Session and the original helper's runtime |
| Preview state | Unplaced draft, texture candidate, Environment draft and effect toggles, visibility and Solo | Current editor interaction until a map change is committed |

<a id="keys"></a>
## 16. Complete shortcut reference

See the [full bindings table](QuickReference.en.md#bindings) for global controls, camera, objects, tiles, decals, the radial menu, gizmos, materials, chapter navigation, numeric editing, and popups. **F8, Tab, M, F6, and F10** are factory defaults and are rebindable through LiveMapEditor in Everest Mod Options. F7 and CapsLock only apply if a user's configuration maps them there.

<a id="examples"></a>
## 17. Mapping walkthroughs

1. **Dress a wall with decals.** Pick a material in BG Decals, set draft Alpha, and place it three times. Leave placement, box-select the group, and Offset its Y. Replace one texture. Each placement should have its own history step and the offset should be one step. Replacement should preserve scale and color. To hide the player behind a detail, test the actual Depth.
2. **Set three InvisibleLight radii.** Follow the [Gizmo steps](#property-gizmo), assign the same valid value to all three fields, and drag two differently colored handles. Undo the last drag. The three outlines should share a center, each handle should change one field, and the last drag alone should undo. Requires DBBHelper.
3. **Set up atmosphere.** Add a BG Parallax and set only for the intended room. Try Darkness, Bloom, and Color Grade in Environment. Cancel once to compare, then adjust again and Apply. Resume and move to another room to test conditions and overrides before exporting. The background should observe its conditions. The applied defaults should be undoable.
4. **Test a flag or channel.** Use a backdrop or object already configured to read a flag or channel. Watch and Pin the name in Variables, then toggle it or set a writable value. The effect should react when its game logic next runs. If only the number changes while paused, press P. Use existing map initialization to reproduce it on future loads.
5. **Playtest an entity.** Place a Zip Mover, move its base, then drag one node. Resume and ride it with Madeline. Unmoved nodes should stay in place. If Inspector asks for a reload, preserve your edits, then use Ctrl+R and test again.
6. **Export room-to-room edits.** Paint a tile in room A, double-click room B on the chapter map, and place a decal. Return to A and verify the cross-room history. Export and open the .bin in Lönn, then inspect both rooms. To playtest without the editor, load that export through Everest with its original dependencies.

<a id="troubleshooting"></a>
## 18. Troubleshooting

| Symptom | Try this |
| --- | --- |
| F8 does nothing or conflicts with another mod | Check the editor is loaded, the game is focused and in a room, and you are outside text entry or the console. Check the current binding in Everest Mod Options and rebind conflicting commands. |
| Cannot select a scene item or tile | Close the popup, check the category, visibility, and Solo. Use F10 for overlaps. Leave text focus first. In a distorted room, use the undistorted grid as the world reference. |
| Material is missing | Check the search, source, filter, and current layer. Load the original helper or graphics pack. Unsupported plugin APIs may produce fallback previews or fields. Check the Everest log. |
| Entity outline moved but the object did not | Read the status notice. Waiting for player clearance, a needed reload, and a failed update are different cases. Use Ctrl+R or Reload when prompted. Chapter-global entities may need a chapter re-entry. |
| Environment values are overridden | Compare draft, applied chapter defaults, and current runtime values. Check room logic, triggers, flags, helpers, and player Variant settings in the target room. |
| Panels crowd or cover the picture | Switch Docked/Overlay, close one side, or use Tab. Docked changes the visible slice. Overlay covers the edge. Narrow windows can float panels temporarily. |
| Ctrl+S did not write the source | Read the reason in Save As and choose a writable .bin path. For an external conflict, keep both versions and compare them before replacing either file. |
| Game crashed or closed | Reopen the same chapter and enter the editor, check recovery points, and export immediately after a successful restore. If there is no valid point, use the last manual export. |
| Roll back safely | Save As, close the game, and replace the Beta in Mods with the v0.9.4 baseline. To restore an overwritten map, keep the edited file separately and copy the matching .lme-original.bak back to the original .bin path. |

<a id="compatibility"></a>
## 19. Compatibility and limits

- **Implemented.** FG/BG Tiles and Decals, Entities, Triggers, chapter-level Stylegrounds, native map export, chapter navigation, and runtime debugging. Room structure, independent Scenery/Object Tiles editing, a Command Palette, and combined presets are outside this release.
- **Previous verified baseline (v0.8.4).** Middle panning and radial controls in the original game and FarShore N-03, three InvisibleLight radius bindings with DBBHelper 1.1.3, custom key retention, window/input handling, GPU depth occlusion, color sampling, and recovery. Lönn's GUI opened an Environment export. Everest reloaded tested environment, recovery, and object exports with LiveMapEditor disabled. These checks describe the tested maps and versions.
- **Partial compatibility.** Placement definitions, common field types, and some sprite definitions can be parsed. Complex custom drawing, Lua syntax extensions, LÖVE-specific UI, full map context, and unsupported modules can fall back. Special entity lifecycles, Decal Registry behaviors, and Variant effects depend on the actual mod set. Everest reads the custom decal depth field. Keep LiveMapEditor and validate the visual result where alpha blending needs to match exactly.
- **Pending targeted checks.** Complex Decal Registry setups, third-party environment controllers, isolated Distortion comparisons, source-version conflicts, long helper names at the narrowest Inspector widths, and draft sorting with custom renderers that bypass GameplayRenderer.
