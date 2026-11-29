using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Monocle;

namespace Celeste.Mod.LiveMapEditor;

internal sealed partial class EditorOverlay
{
    private static readonly string[] TileToolLabels = ["Brush", "Erase", "Rect", "Fill", "Pick", "Select"];
    private int tileScroll;
    private bool tileLibrary;
    private readonly string[] tileQueries = ["", ""];

    private IReadOnlyList<TileAsset> VisibleTiles()
    {
        string search = tileQueries[(int)tiles.Layer];
        return search.Length == 0 ? tiles.Catalog : tiles.Catalog.Where(asset => asset.Name.Contains(search, StringComparison.OrdinalIgnoreCase)
            || asset.Path.Contains(search, StringComparison.OrdinalIgnoreCase) || asset.Id.ToString() == search).ToArray();
    }

    private void TileBrowser(float width)
    {
        if (tiles.Asset is not { } asset)
            return;
        if (asset.Thumbnail is { } texture)
            DrawThumbnail(texture, new Rectangle(8, CategoryEnd + 4, (int)width - 16, 82));
        Text(Trim($"[{asset.Id}] {asset.Name}", width - 14, 0.17f), 7, CategoryEnd + 93, Accent, 0.17f);
    }

    private void TileProperties(float width, Point? hover)
    {
        string layer = L(TileEditor.LayerNames[(int)tiles.Layer]);
        Text(layer, 7, 8, Accent);
        if (hover is { } p)
        {
            Point local = tiles.ToLocal(p);
            Text(F($"Room {local.X}, {local.Y}"), 7, 32, Muted, 0.16f);
            if (tiles.Data is { } data && data.Bounds.Contains(local))
                Text(F($"Tile ID  {data.At(local)}"), 7, 49, Color.White, 0.16f);
        }
        if (tiles.Asset is { } asset)
            Text(Trim($"[{asset.Id}] {asset.Name}", width - 14, 0.16f), 7, 70, Accent, 0.16f);
        if (tiles.Selection is { } area)
            Text(F($"{area.Width} × {area.Height} selected"), 7, 99, Muted, 0.16f);
    }

    private void RenderWorldTiles(GraphicsDevice graphics, ViewCoordinates coordinates, Vector2? world)
    {
        Rectangle clip = coordinates.Content;
        if (clip.Width < 1 || clip.Height < 1)
            return;
        graphics.Viewport = new Viewport(clip);
        Begin(Matrix.CreateTranslation(-clip.X, -clip.Y, 0));
        try
        {
            if (tiles.Selection is { } selected) Area(selected, Accent, 0.10f);
            if (tiles.DragArea is { } drag) Area(drag, Color.White, 0.17f);
            else if (world is { } p && tiles.TryCell(p, out Point tile) &&
                (tiles.Tool == TileTool.Erase || tiles.Tool == TileTool.Brush && tiles.Asset != null) &&
                !tiles.Hidden(tiles.Layer))
                Area(new Rectangle(tile.X, tile.Y, 1, 1), tiles.Tool == TileTool.Erase ? new Color(255, 144, 141) : Accent, 0.15f);
        }
        finally { Draw.SpriteBatch.End(); }

        void Area(Rectangle rect, Color color, float opacity)
        {
            Vector2 a = coordinates.GridVertex(MapInspection.TileToWorld(tiles.ToWorld(rect.Location)));
            Vector2 b = coordinates.GridVertex(MapInspection.TileToWorld(tiles.ToWorld(new Point(rect.Right, rect.Bottom))));
            Vector2 min = Vector2.Min(a, b), size = Vector2.Max(a, b) - min;
            Draw.Rect(min, size.X, size.Y, color * opacity);
            Draw.HollowRect(min, size.X, size.Y, color);
        }
    }

    private void InputTileLibrary(LibraryLayout lib, Point p, EditorInput input, DecalEditor decals)
    {
        decals.UpdateText(input);
        var assets = VisibleTiles();
        var gallery = GalleryView(lib, assets.Count, tileScroll);
        if (InputScroll(GalleryKey, gallery, p, input, tileScroll, out tileScroll, wheel: 2)) return;
        lib = lib with { GalleryOffset = gallery.Remainder };
        if (!input.LeftPressed)
            return;
        if (lib.Search.Contains(p))
        {
            int layer = (int)tiles.Layer;
            decals.FocusExternal("Tiles/Search", tileQueries[layer], query => { tileQueries[layer] = query.Trim(); tileScroll = 0; }, live: true);
            return;
        }
        decals.AcceptText();
        if (lib.FolderRow(0).Contains(p) || lib.FolderRow(1).Contains(p))
        {
            tiles.SetLayer(lib.FolderRow(0).Contains(p) ? TileLayer.Foreground : TileLayer.Background);
            tileScroll = 0;
        }
        else if (gallery.Content.Contains(p))
        {
            int first = gallery.First * lib.Columns;
            for (int i = 0; i < lib.Columns * gallery.Visible && first + i < assets.Count; i++)
                if (lib.Tile(i).Contains(p))
                {
                    TileAsset item = assets[first + i];
                    if (FavoriteClick(decals, lib.Tile(i), p, MaterialKey.Tile(tiles.Layer, item), $"[{item.Id}] {item.Name}")) return;
                    tiles.Choose(item);
                    if (!libraryPinned) CloseLibrary(decals);
                    break;
                }
        }
    }

    private void RenderTileGallery(LibraryLayout lib, DecalEditor decals)
    {
        Text(L("Tileset library"), lib.Tree.X, lib.Frame.Y + 11, Accent, EditorTheme.Group);
        string search = decals.EditingField("Tiles/Search") ? decals.FieldCaption("Tiles/Search") : tileQueries[(int)tiles.Layer];
        FieldBox(lib.Search, search.Length == 0 ? L("Tile name or ID") : search, decals.EditingField("Tiles/Search"));
        Button(lib.FolderRow(0), L(TileEditor.LayerNames[0]), tiles.Layer == TileLayer.Foreground, alignment: UiTextAlignment.Left);
        Button(lib.FolderRow(1), L(TileEditor.LayerNames[1]), tiles.Layer == TileLayer.Background, alignment: UiTextAlignment.Left);
        var assets = VisibleTiles();
        var gallery = GalleryView(lib, assets.Count, tileScroll);
        lib = lib with { GalleryOffset = gallery.Remainder };
        int first = gallery.First * lib.Columns;
        ClipUi(gallery.Content, () =>
        {
            for (int i = 0; i < gallery.Visible * lib.Columns && first + i < assets.Count; i++)
            {
                TileAsset asset = assets[first + i];
                Rectangle rect = lib.Tile(i);
                MaterialCard(lib, rect, $"[{asset.Id}] {asset.Name}", asset.Path, null, null,
                    asset.Thumbnail, EditorIcon.Tiles, asset == tiles.Asset);
                FavoriteButton(decals, rect, MaterialKey.Tile(tiles.Layer, asset));
                MarkLocated(rect, MaterialKey.Tile(tiles.Layer, asset));
            }
        });
        DrawScroll(GalleryKey, gallery);
        string caption = tiles.Asset is { } selected ? $"[{selected.Id}] {selected.Path}" : F($"{tiles.Catalog.Count} tiles");
        LibraryFooter(lib, caption);
    }
}
