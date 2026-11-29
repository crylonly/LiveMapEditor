# LiveMapEditor v0.9.4 Quick Reference

[简体中文](QuickReference.zh-CN.md) · [Mod overview](../README.en.md) · [Full user guide](UserGuide.en.md)

## Contents

- [Start editing](#first)
- [Complete bindings table](#bindings)
- [Status messages](#status)

<a id="first"></a>
## Start editing

- **F8** enters or exits, **P** pauses or resumes, **Tab** stows or restores the UI, and **G** toggles the grid.
- Click a material category to switch to it. Click it again for the full library. Choose a material, left-click the scene to place, and right-click to stop.
- **Ctrl+Z / Ctrl+Y** undo or redo. **Ctrl+S** saves to the source where supported. **Ctrl+Shift+S** saves a separate .bin.
- These are factory bindings. Rebind F8, Tab, M, F6, or F10 under **LiveMapEditor** in Everest Mod Options. F7 and CapsLock are custom bindings. The radial middle-click gesture also has an enable toggle.

<a id="bindings"></a>
## Complete bindings table

| Action | Default key | Mouse | Context | Rebindable |
| --- | --- | --- | --- | --- |
| Toggle editor | F8 | Exit editor (close) | In a room, outside text entry | Yes |
| Stow or restore UI | Tab | — | Editor | Yes |
| Pause or resume | P | Footer play/pause | Editor, normal input focus | No |
| Toggle grid | G | Toolbar Grid | Editor | No |
| Toggle chapter focus | M | X closes focused map | Active chapter | Yes |
| Open or close decal radial | F6 | Middle tap | Decal category, over scene with a draft or selection | Yes |
| Pick overlapping objects | F10 | Click a candidate. Wheel to scroll | Over at least two eligible scene objects | Yes |
| Pan scene | — | Middle-drag past threshold | Paused or live. Start over scene | No |
| Zoom scene | — | Wheel over scene | Paused. Anchored at pointer | No |
| Toggle 8-pixel snap | — | Toolbar Toggle 8-pixel snap | Decals, Entities, Triggers | No |
| Select or move | — | Left-click. Drag selection | Decal, entity, or trigger in Select | No |
| Add or remove objects | Shift | Hold and left-click | Decals, Entities, Triggers | No |
| Box-select or add box hits | Ctrl / Ctrl+Shift | Drag empty space. Ctrl forces a box and Shift adds | Decals, Entities, Triggers. Use Select for tiles | No |
| Copy or paste | Ctrl+C / Ctrl+V | Aim over scene for object paste | Decal, entity, trigger, or tile selection | No |
| Cut tiles | Ctrl+X | Select a region first | Tile region selection | No |
| Delete | Delete | Decal Delete tool clicks to remove. Stylegrounds have toolbar delete | Object, node, tile region, or current styleground. Text focus edits text | No |
| Cancel or back | Esc | Right-click over scene cancels placement, selection, or supported drags | Focused field, popup, or gesture handles it first | No |
| Undo or redo | Ctrl+Z / Ctrl+Y | Toolbar Undo / Redo | Current chapter map history | No |
| Save / Save As | Ctrl+S / Ctrl+Shift+S | Toolbar disk icon | Current map editing session | Shared key |
| Reload room | Ctrl+R | Reload current room. Map Reload | Keyboard in Entities or Triggers. Map button is separate | No |
| Paint, erase, or sample tiles | — | Brush/Erase click or drag. Rect drag and release. Fill/Pick click | Active FG/BG Tile tool | No |
| Place a decal or object | — | Pick the asset, then click the scene repeatedly | Decal, entity, or trigger draft | No |
| Quick decal transforms | — | Toolbar/radial Flip X/Y. Toolbar Rotate 90° | Decal selection or draft | No |
| Scale and rotate decals | Shift (fine) | Drag corners, sides, or top rotation handle | Transform Gizmo. Shift rotation snaps to 15° | No |
| Drag a Property Gizmo | Shift (fine) | Drag colored handle. Release to commit | Bound. Shift angle snaps to 15° | No |
| Resize entity or move node | — | Drag enabled edges or nodes. + / Del / Up / Dn on node toolbar | Supported entity or trigger definition | No |
| Replace decal textures | Enter / Esc | Hover to preview. Click to commit | Placed decal selected in Replace browser | No |
| Sample decal or scene RGB | — | Activate the relevant eyedropper, then click scene | Decal toolbar / palette | No |
| Radial numeric adjustment | Enter / Esc | Move horizontally. Click to commit, right-click to cancel | Alpha or Depth adjustment. Double-click exact Depth box | No |
| Depth rates | Shift / None / Ctrl / Ctrl+Shift | Horizontal movement. 1 / 10 / 100 / 1000 per logical pixel | Radial and Inspector | No |
| Fine-tune a number | Shift | Hold while dragging horizontally | Ordinary and ranged numeric fields. See separate Depth row | No |
| Type an exact number | Enter / Esc | Single-click ordinary number. Double-click ranged value or Depth | Relevant field available | No |
| Reset baseline or Placement value | Alt (optional) | Click reset arrow | Baseline available. Alt requires a reliable Placement default | No |
| Text entry | Enter / Ctrl+Enter / Esc | Click text field | Commit single-line / multiline, or cancel. Enter adds a multiline line break | No |
| Text caret and deletion | Ctrl+A / ← / → / Home / End / Backspace / Delete | — | Select all, move caret, or delete text while focused | No |
| Open or close materials | Esc (close) | Toolbar folder. Reclick active category. X closes | Esc clears library text focus first | No |
| Quick shelf and filters | — | Click Quick shelf, Favorites/Recent. Wheel to browse or scroll across | Current category. Shelf can pin or dock | No |
| Manage presets | Enter (commit) | Save selection. Card R to rename. X twice to delete | One supported object selected in its library | No |
| Layer visibility and Solo | — | Eye and star in Layers | Editor | No |
| Pan or zoom chapter map | — | Middle/right drag. Wheel to zoom | Focused map canvas | No |
| Find and travel to a room | Enter (search) | Next to find. Click to select. Double-click to travel | Focused map. Travel needs a valid spawn | No |
| Exit chapter focus | M / Esc | Top-right X | Esc clears search input first. M is rebindable | M only |
| Runtime Variables window | Esc (focus-dependent) | Waveform opens. Drag header or right edge. X closes | Window open. Keep retains it | No |
| Recovery points | Esc (keep and close) | Restore, View points, Ignore, or Discard → Confirm | Same chapter with recovery points | No |
 
| Docked viewport | — | Toolbar Fit / Crop icon | Docked. Preference is saved | No |
| Copy precise coordinates | — | Hover the footer readout, then click | Scene pointer or selection | No |
| Stylegrounds navigation and groups | Shift multi-select | Integrated Resources strip, BG/FG, drag to insert or nest | Stylegrounds | No |
| Material layout or annotation | — | Grid / cards / list. Click Info for original text | Library. Remembered per category | No |

<a id="status"></a>
## Status messages

- **Unsaved changes** means a manual save is still needed.
- **Reload / Waiting / Failed** are separate entity update statuses. See [Entities and Triggers](UserGuide.en.md#objects).
- **Mixed / Offset / Set value** mean divergent values, relative changes, or assignment of one value. See [Decal batch editing](UserGuide.en.md#decals).
- **RO / Unavailable / Source changed** indicate a read-only variable, a missing material dependency, or a recovery point from a different source. See [Variables](UserGuide.en.md#variables), [Materials](UserGuide.en.md#materials), and [Recovery](UserGuide.en.md#saving).
