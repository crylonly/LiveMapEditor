using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Monocle;

namespace Celeste.Mod.LiveMapEditor;

internal sealed partial class EditorOverlay
{
    private const int ShelfTileWidth = 33;
    private readonly int[,] shelfOffsets = new int[6, 2];

    private static MaterialKind CategoryKind(MapInspection map) => map.Category switch
    {
        MapInspection.ForegroundTiles => MaterialKind.ForegroundTile,
        MapInspection.BackgroundTiles => MaterialKind.BackgroundTile,
        MapInspection.Stylegrounds => MaterialKind.Styleground,
        MapInspection.Entities => MaterialKind.Entity,
        MapInspection.Triggers => MaterialKind.Trigger,
        _ => MaterialKind.Decal
    };

    private ShelfItem[] QuickItems(DecalEditor editor, MaterialKind kind) =>
        editor.Materials.Get(preferences?.ShelfRecent == true ? MaterialView.Recent : MaterialView.Favorites, kind)
            .Select(entry => new ShelfItem(entry, editor.Materials.FindPreset(entry.Key))).ToArray();

    private static Rectangle ShelfButton(float width, int index) => new(index < 2 ? 5 + 24 * index : (int)width - 99 + 24 * (index - 2), 6, 23, 24);
    private static Rectangle ShelfTile(int visible) => new(55 + ShelfTileWidth * visible, 2, ShelfTileWidth - 3, EditorTheme.Shelf - 4);
    private static int ShelfCapacity(float width) => Math.Max(0, ((int)width - 155) / ShelfTileWidth);

    private static string ShelfScrollKey(MaterialKind kind, int view) => $"Quick shelf/{kind}/{view}";
    private ScrollView QuickShelfScroll(float width, MaterialKind kind, int view, int total) =>
        ReadScroll(ShelfScrollKey(kind, view), new(55, 1, ShelfCapacity(width) * ShelfTileWidth, EditorTheme.Shelf - 2),
            total - ShelfCapacity(width), ShelfTileWidth, shelfOffsets[(int)kind, view], horizontal: true);

    private void ToggleShelf()
    {
        if (preferences == null) return;
        preferences.ShelfOpen = !preferences.ShelfOpen;
        if (!preferences.ShelfOpen) ClearTooltip();
        persistPreferences?.Invoke();
    }

    public bool PanelGestureActive => StyleDragging || numberGesture != null;

    public bool InputQuickShelf(EditorLayout layout, Vector2 pixel, EditorInput input, MapInspection map, DecalEditor editor)
    {
        bool dragging = capturedScroll?.StartsWith("Quick shelf/", StringComparison.Ordinal) == true;
        if (preferences?.ShelfOpen != true || layout.Shelf.IsEmpty ||
            !dragging && (!EditorLayout.Contains(layout.Shelf, pixel) || EditorLayout.Contains(layout.Bottom, pixel))) return false;
        Point point = Local(layout, layout.Shelf, pixel);
        float width = layout.Shelf.Width / layout.UiScale;
        MaterialKind kind = CategoryKind(map);
        var items = QuickItems(editor, kind);
        int view = preferences.ShelfRecent ? 1 : 0;
        var scroll = QuickShelfScroll(width, kind, view, items.Length);
        ref int offset = ref shelfOffsets[(int)kind, view];
        if (InputScroll(ShelfScrollKey(kind, view), scroll, point, input, offset, out offset, wheel: 2)) return true;
        if (!input.LeftPressed) return true;
        editor.AcceptText();
        for (int i = 0; i < 6; i++)
            if (ShelfButton(width, i).Contains(point))
            {
                switch (i)
                {
                    case 0: preferences.ShelfRecent = false; break;
                    case 1: preferences.ShelfRecent = true; break;
                    case 2: OpenLibrary(editor, tiles.Active, map.Category == MapInspection.Stylegrounds, map.IsObject); return true;
                    case 3: preferences.ShelfPinned = !preferences.ShelfPinned; break;
                    case 4: preferences.ShelfDocked = !preferences.ShelfDocked; break;
                    case 5: preferences.ShelfOpen = false; ClearTooltip(); break;
                }
                persistPreferences?.Invoke();
                return true;
            }
        int first = scroll.First;
        for (int i = 0; i < scroll.Visible && first + i < items.Length; i++)
            if (scroll.Content.Contains(point) && scroll.Move(ShelfTile(i)).Contains(point))
            {
                ResolveShelf(editor, items[first + i])?.Select();
                return true;
            }
        return true;
    }

    private void DrawQuickShelf(GraphicsDevice graphics, EditorLayout layout, MapInspection map, DecalEditor editor)
    {
        if (preferences == null || layout.Shelf.IsEmpty) return;
        bool hoverBefore = collectHover;
        collectHover &= preferences.ShelfOpen;
        PanelAt(graphics, layout, layout.Shelf, width =>
        {
            UiSurface(new(0, 0, (int)MathF.Ceiling(width), EditorTheme.Shelf), dock: true, opacity: preferences.ShelfDocked ? 1f : EditorTheme.OverlayOpacity);
            Draw.Rect(0, 0, width, 1, EditorTheme.Border);
            IconButton(ShelfButton(width, 0), EditorIcon.Star, L("Favorites"), !preferences.ShelfRecent);
            IconButton(ShelfButton(width, 1), EditorIcon.Recent, L("Recent"), preferences.ShelfRecent);
            IconButton(ShelfButton(width, 2), EditorIcon.Library, L("Open full material library"));
            IconButton(ShelfButton(width, 3), EditorIcon.Pin, L("Keep shelf visible on editor re-entry"), preferences.ShelfPinned);
            IconButton(ShelfButton(width, 4), EditorIcon.Overlay, preferences.ShelfDocked ? L("Switch shelf to overlay") : L("Dock shelf"), preferences.ShelfDocked);
            IconButton(ShelfButton(width, 5), EditorIcon.Close, L("Hide quick materials"));
            MaterialKind kind = CategoryKind(map);
            var items = QuickItems(editor, kind);
            int view = preferences.ShelfRecent ? 1 : 0;
            var scroll = QuickShelfScroll(width, kind, view, items.Length);
            int first = scroll.First;
            ClipUi(scroll.Content, () =>
            {
                for (int i = 0; i < scroll.Visible && first + i < items.Length; i++)
                {
                    var item = items[first + i];
                    Rectangle box = scroll.Move(ShelfTile(i));
                    if (scroll.Maximum > 0) box.Height -= ScrollGutter;
                    if (PointOver(box)) TooltipAt(box, item.Entry.Label == item.Entry.Key.Name ? item.Entry.Label :
                        item.Entry.Label + " · " + item.Entry.Key.Name);
                    bool active = item.Entry.Key == CurrentShelfKey(kind, editor);
                    EditorTheme.Surface(box, ControlColor(box, "shelf-asset", active ? EditorTheme.Selected :
                        PointOver(box) ? EditorTheme.Hover : EditorTheme.Card, .12f, $"{kind}/{item.Entry.Key}"));
                    if (ResolveShelf(editor, item)?.Image() is { } image)
                        DrawThumbnail(image, new(box.X + 3, box.Y + 3, box.Width - 6, box.Height - 6));
                    if (active) Draw.Rect(box.X + 4, box.Bottom - 2, box.Width - 8, 1, Accent);
                }
            });
            DrawScroll(ShelfScrollKey(kind, view), scroll);
            if (items.Length == 0) Text(preferences.ShelfRecent ? L("No recent materials") : L("No favorites"), 60, 12, Muted, EditorTheme.Small);
        });
    }

    private MaterialKey? CurrentShelfKey(MaterialKind kind, DecalEditor editor) => kind switch
    {
        MaterialKind.Decal => editor.ActiveMaterial,
        MaterialKind.ForegroundTile or MaterialKind.BackgroundTile when tiles.Asset is { } tile => MaterialKey.Tile(tiles.Layer, tile),
        MaterialKind.Entity or MaterialKind.Trigger => objects.ActiveMaterial,
        MaterialKind.Styleground => styles.ActiveMaterial,
        _ => null
    };

    public void LeaveQuickShelf()
    {
        if (preferences is { ShelfPinned: false, ShelfOpen: true })
        {
            preferences.ShelfOpen = false;
            persistPreferences?.Invoke();
        }
    }
}
