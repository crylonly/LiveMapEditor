using Microsoft.Xna.Framework;
using Monocle;

namespace Celeste.Mod.LiveMapEditor;

internal sealed partial class EditorOverlay
{
    private string? locateName;
    private string? locateTexture;
    private MaterialKey? locatedMaterial;

    private static Rectangle LocateButton(float width) => new((int)width - 23, 4, 17, 18);
    private bool HasLocate(MapInspection map, DecalEditor editor) => map.IsDecal ? editor.HasInspectorDecal :
        map.IsObject ? objects.Selected != null : tiles.Active ? tiles.Asset != null || map.SelectedTile.HasValue :
        map.Category == MapInspection.Stylegrounds && styles.Row != null;

    private void DrawLocate(float width, MapInspection map, DecalEditor editor)
    {
        if (HasLocate(map, editor)) IconButton(LocateButton(width), EditorIcon.FolderLocate, L("Locate in asset library"));
    }

    private void LocateMaterial(MapInspection map, DecalEditor editor)
    {
        bool tile = tiles.Active;
        bool style = map.Category == MapInspection.Stylegrounds;
        bool mapObject = map.IsObject;
        string? name;
        string? texture = null;
        if (tile)
        {
            TileAsset? asset = tiles.Asset;
            if (map.SelectedTile is { } selected && tiles.Data is { } data && data.Bounds.Contains(tiles.ToLocal(selected)))
                asset = tiles.Catalog.FirstOrDefault(item => item.Id == data.At(tiles.ToLocal(selected))) ?? asset;
            name = asset?.Id.ToString();
        }
        else if (style)
        {
            name = styles.Row?.Element.Name;
            texture = styles.Row?.Element.Attr("texture");
        }
        else if (mapObject) name = objects.Selected?.Name;
        else name = editor.Placing ? editor.PresetDecal?.Texture : editor.Selected.FirstOrDefault()?.Texture;
        if (name == null) { editor.QuietStatus("No matching material in this library."); return; }
        OpenLibrary(editor, tile, style, mapObject, LibraryForm.Floating);
        materialViews[(int)LibraryKind] = MaterialView.Browse;
        ResetMaterialPage();
        locateName = name;
        locateTexture = texture;
        if (mapObject && objects.LocateAsset(name) is { } target)
            locatedMaterial = MaterialKey.Object(target);
    }

    private void ApplyLocate(LibraryLayout layout, DecalEditor editor)
    {
        if (locateName is not { } name) return;
        if (tileLibrary)
        {
            tileQueries[(int)tiles.Layer] = "";
            var items = tiles.Catalog.ToArray();
            int index = Array.FindIndex(items, asset => asset.Id.ToString() == name);
            if (index >= 0)
            {
                tileScroll = index / layout.Columns;
                locatedMaterial = MaterialKey.Tile(tiles.Layer, items[index]);
            }
        }
        else if (objectLibrary)
        {
            if (objects.Loading) return;
            var selected = locatedMaterial;
            var choice = selected == null ? objects.LocateAsset(name) :
                objects.AllAssets.FirstOrDefault(asset => MaterialKey.Object(asset) == selected) ?? objects.LocateAsset(name);
            if (choice != null)
            {
                objects.Search = "";
                objects.Source = choice.Source;
                objects.Filter();
                int index = Array.IndexOf(objects.Assets.ToArray(), choice);
                objects.Scroll = Math.Max(0, index) / layout.Columns;
                objects.SourceScroll = Math.Max(0, Array.IndexOf(new[] { "" }.Concat(objects.Sources).ToArray(), choice.Source));
                locatedMaterial = MaterialKey.Object(choice);
            }
        }
        else if (styleLibrary)
        {
            if (styles.Loading) return;
            var choices = styles.AllAssets.Where(asset => asset.Definition.Name == name).ToArray();
            var choice = string.IsNullOrEmpty(locateTexture) ? choices.FirstOrDefault() :
                choices.FirstOrDefault(asset => asset.Placement.Data.TryGetValue("texture", out object? path) &&
                    string.Equals(path?.ToString(), locateTexture, StringComparison.OrdinalIgnoreCase));
            if (choice != null)
            {
                styles.Search = "";
                styles.Source = choice.Source;
                styles.Filter();
                int index = Array.IndexOf(styles.Assets.ToArray(), choice);
                styles.CatalogScroll = Math.Max(0, index) / layout.Columns;
                styles.SourceScroll = Math.Max(0, Array.IndexOf(new[] { "" }.Concat(styles.Sources).ToArray(), choice.Source));
                locatedMaterial = MaterialKey.Style(choice);
            }
        }
        else if (editor.Catalog.Resolve(name) is { } decal)
        {
            editor.Navigate(decal.Folder);
            for (string path = decal.Folder; path.Length > 0; path = Parent(path)) expanded.Add(path);
            UpdateLibrary(editor);
            RebuildTree();
            treeScroll = Math.Max(0, treeRows.FindIndex(row => row.Path == decal.Folder));
            editor.Scroll = Math.Max(0, Array.IndexOf(galleryItems, decal)) / layout.Columns;
            locatedMaterial = MaterialKey.Decal(decal);
        }
        if (locatedMaterial == null) editor.QuietStatus("Material unavailable in the loaded library.");
        locateName = locateTexture = null;
    }

    private void MarkLocated(Rectangle rect, MaterialKey key)
    {
        if (locatedMaterial == key) Draw.HollowRect(rect, Accent);
    }
}
