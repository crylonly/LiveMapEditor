# LiveMapEditor v0.9.4.2 Beta

[简体中文](README.md) · [User guide](docs/UserGuide.en.md) · [Quick reference](docs/QuickReference.en.md) · [Release notes](docs/Release-v0.9.4.2.md#english)

LiveMapEditor is an Everest mod for editing rooms while Celeste is running. See collision, lighting, and background effects in the game as you edit, then save a standalone chapter map for further work in Lönn.

<!-- Demo screenshot placement. Add the user-supplied image and alt text here. -->

## Features

- Paint foreground and background tiles with native autotiling. Place, transform, and batch-edit decals.
- Edit entities, triggers, nodes, and fields, with Property Gizmos for numeric properties.
- Edit foreground and background Stylegrounds. Preview lighting, bloom, and color grades. Inspect Session Flags and optional AuspiciousHelper Channels.
- Browse materials, favorites, and presets. Navigate rooms on the minimap, undo and redo across layers, and recover work from autosaves.

## Install and get started

1. Install **Everest 1.6662.0** or a version that satisfies the dependency. Close Celeste, put the LiveMapEditor release ZIP in `Mods`, and enable one version. Custom maps still require their usual helpers and asset packs.
2. Enter a room and press **F8**. For a first edit, select **FG Decals**, click it again to open the library, choose an asset, and left-click the viewport to place it. Right-click or press **Esc** to return to selection.
3. Press **P** to pause or resume and **Tab** to toggle the panels. Middle-drag to pan, scroll to zoom, and use **Ctrl+Z / Ctrl+Y** to undo or redo. Bindings can be changed in Everest's mod settings.
4. **Ctrl+S** saves to the source map when it is a writable folder-mod map. Stock and ZIP maps open Save As. **Ctrl+Shift+S** saves a standalone chapter `.bin` and defaults to `LiveMapEditor Exports`. The first overwrite keeps a `.lme-original.bak` copy.

## Known limitations

- Complex Lönn rendering callbacks or Lua syntax extensions can fall back to generic previews. Some entities and effects require a room reload to apply edits.
- Use Lönn for chapter structure and for adding, removing, or resizing rooms. Exported maps retain their helper and asset dependencies.
- See the [release notes](docs/Release-v0.9.4.2.md#english) for the Beta's runtime verification status.

LiveMapEditor is released under the [MIT License](LICENSE). Bundled resources keep their [third-party licenses](THIRD-PARTY-NOTICES.md).
