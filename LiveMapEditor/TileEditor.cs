using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace Celeste.Mod.LiveMapEditor;

internal enum TileTool { Brush, Erase, Rectangle, Fill, Pick, Select }

internal sealed class TileEditor(DecalEditor document, MapInspection map)
{
    public static readonly string[] LayerNames = ["FG Tiles", "BG Tiles"];
    private readonly TileAsset[][] catalogs = [[], []];
    private readonly Autotiler?[] loaded = new Autotiler?[2];
    private readonly char?[] chosen = new char?[2];
    private readonly bool[] hidden = new bool[2];
    private readonly Rectangle?[] selection = new Rectangle?[2];
    private readonly Dictionary<int, TileChange> stroke = new();
    private Point roomOrigin;
    private Point? anchor, end, lastBrush;
    private char[,]? clipboard;

    public TileTool Tool { get; private set; }
    public TileLayer Layer => map.Category == 2 ? TileLayer.Background : TileLayer.Foreground;
    public bool Active => map.Category is 0 or 2;
    public bool CapturesPointer => anchor.HasValue || lastBrush.HasValue;
    public RoomTileLayer? Data => document.Room?.Tiles(Layer);
    public IReadOnlyList<TileAsset> Catalog => catalogs[(int)Layer];
    public TileAsset? Asset => Catalog.FirstOrDefault(asset => asset.Id == chosen[(int)Layer]);
    public Rectangle? Selection => selection[(int)Layer];
    public Rectangle? DragArea => anchor is { } first && end is { } last ? Area(first, last) : null;
    private Func<TileLayer, bool?>? layerFilter;
    public bool OwnHidden(TileLayer layer) => hidden[(int)layer];
    public bool Hidden(TileLayer layer) => layerFilter?.Invoke(layer) ?? OwnHidden(layer);
    public void SetLayerFilter(Func<TileLayer, bool?>? filter)
    {
        layerFilter = filter;
        foreach (TileLayer layer in Enum.GetValues<TileLayer>()) document.Tiles.SetVisible(layer, !Hidden(layer));
    }

    public void Open(Level level)
    {
        roomOrigin = level.Session.LevelData.TileBounds.Location;
        Array.Clear(selection);
        for (int i = 0; i < 2; i++)
        {
            TileLayer layer = (TileLayer)i;
            Autotiler tiler = NativeTileRules.Autotiler(layer);
            if (loaded[i] != tiler)
            {
                catalogs[i] = NativeTileRules.Catalog(level.Session.MapData, layer);
                loaded[i] = tiler;
                if (!catalogs[i].Any(asset => asset.Id == chosen[i]))
                    chosen[i] = null;
            }
            document.Tiles.SetVisible(layer, !Hidden(layer));
        }
    }

    public void Close()
    {
        Finish();
        anchor = end = null;
        foreach (TileLayer layer in Enum.GetValues<TileLayer>())
            document.Tiles.SetVisible(layer, true);
    }

    public void SetLayer(TileLayer layer)
    {
        Finish();
        anchor = end = null;
        if (Layer != layer) map.SelectedTile = null;
        map.Category = layer == TileLayer.Foreground ? 0 : 2;
    }

    public void SetTool(TileTool tool)
    {
        Finish();
        anchor = end = null;
        Tool = tool;
    }

    public void Choose(TileAsset asset)
    {
        chosen[(int)Layer] = asset.Id;
        if (Tool is TileTool.Pick or TileTool.Select or TileTool.Erase)
            SetTool(TileTool.Brush);
    }

    public void ToggleHidden(TileLayer layer)
    {
        Finish();
        anchor = end = null;
        hidden[(int)layer] = !OwnHidden(layer);
        document.Tiles.SetVisible(layer, !Hidden(layer));
    }

    public Point ToLocal(Point world) => world - roomOrigin;
    public Point ToWorld(Point local) => local + roomOrigin;
    public bool TryCell(Vector2 world, out Point local)
    {
        local = ToLocal(MapInspection.WorldToTile(world));
        return Data?.Bounds.Contains(local) == true;
    }

    public void Input(EditorInput input, Vector2? world)
    {
        Point p = default;
        bool valid = world is { } position && TryCell(position, out p);
        bool control = input.Held(Keys.LeftControl) || input.Held(Keys.RightControl);
        if (control && input.Pressed(Keys.C)) Copy(cut: false);
        if (control && input.Pressed(Keys.X)) Copy(cut: true);
        if (control && input.Pressed(Keys.V))
        {
            if (valid) Paste(p);
            else if (Selection is { } area) Paste(area.Location);
        }
        if (input.Pressed(Keys.Delete) && Selection is { } selected)
            Change(Points(selected), '0', batch: false);
        if (input.Pressed(Keys.Escape) || input.RightPressed && valid)
        {
            Finish();
            anchor = end = null;
            selection[(int)Layer] = null;
            return;
        }

        if (anchor.HasValue && !input.LeftHeld)
        {
            if (DragArea is { } area)
            {
                if (Tool == TileTool.Select) selection[(int)Layer] = area;
                else if (Asset is { } asset) Change(Points(area), asset.Id, batch: false);
            }
            anchor = end = null;
        }
        if (!input.LeftHeld)
        {
            Finish();
            return;
        }
        if (!valid)
        {
            lastBrush = null;
            return;
        }
        if (input.LeftPressed)
        {
            switch (Tool)
            {
                case TileTool.Select:
                case TileTool.Rectangle:
                    anchor = end = p;
                    break;
                case TileTool.Fill:
                    if (Asset is { } fill) Fill(p, fill.Id);
                    break;
                case TileTool.Pick:
                    if (Catalog.FirstOrDefault(asset => asset.Id == Data!.At(p)) is { } picked)
                        Choose(picked);
                    break;
                case TileTool.Brush:
                case TileTool.Erase:
                    lastBrush = p;
                    break;
            }
        }
        if (anchor.HasValue)
            end = p;
        if (lastBrush is { } last && !Hidden(Layer))
        {
            char? value = Tool == TileTool.Erase ? '0' : Asset?.Id;
            if (value.HasValue)
                Change(Line(last, p), value.Value, batch: true);
            lastBrush = p;
        }
    }

    public void Finish()
    {
        if (stroke.Count > 0 && document.Room is { } room)
            document.CommitTiles(new TileEdit(room, Layer, stroke.Values.Where(change => change.Before != change.After).ToArray()));
        stroke.Clear();
        lastBrush = null;
    }

    public void FinishPointer()
    {
        Finish();
        anchor = end = null;
    }

    public void CancelPointer()
    {
        anchor = end = null;
        if (stroke.Count == 0 || document.Room is not { } room)
        {
            Finish();
            return;
        }

        var edit = new TileEdit(room, Layer, stroke.Values.ToArray());
        edit.Apply(false);
        try
        {
            if (document.Tiles.Sync(edit, false))
            {
                stroke.Clear();
                lastBrush = null;
                return;
            }
        }
        catch (Exception error)
        {
            document.Report("Tile gesture cancellation could not restore the previous collision: " + error.Message);
        }
        // Restoring a tile may now overlap a moving player. Keep the safe, already-applied edit.
        edit.Apply(true);
        Finish();
    }

    private void Fill(Point from, char id)
    {
        RoomTileLayer data = Data!;
        if (data.At(from) == id || Hidden(Layer))
            return;
        char before = data.At(from);
        HashSet<Point> seen = [from];
        Queue<Point> queue = new();
        queue.Enqueue(from);
        while (queue.TryDequeue(out Point point))
        {
            Add(new Point(point.X - 1, point.Y));
            Add(new Point(point.X + 1, point.Y));
            Add(new Point(point.X, point.Y - 1));
            Add(new Point(point.X, point.Y + 1));
        }
        Change(seen, id, batch: false);

        void Add(Point point)
        {
            if (data.Bounds.Contains(point) && data.At(point) == before && seen.Add(point))
                queue.Enqueue(point);
        }
    }

    private void Copy(bool cut)
    {
        if (Data is not { } data || Selection is not { } area)
            return;
        clipboard = new char[area.Width, area.Height];
        foreach (Point p in Points(area))
            clipboard[p.X - area.X, p.Y - area.Y] = data.At(p);
        if (cut) Change(Points(area), '0', batch: false);
    }

    private void Paste(Point at)
    {
        if (clipboard == null || Data is not { } data)
            return;
        Rectangle area = Rectangle.Intersect(new Rectangle(at.X, at.Y, clipboard.GetLength(0), clipboard.GetLength(1)), data.Bounds);
        var validIds = Catalog.Select(asset => asset.Id).ToHashSet();
        var values = Points(area).Select(p => (p, Id: clipboard[p.X - at.X, p.Y - at.Y]))
            .Where(cell => cell.Id == '0' || validIds.Contains(cell.Id));
        if (Change(values, batch: false))
            selection[(int)Layer] = area;
    }

    private void Change(IEnumerable<Point> points, char id, bool batch) => Change(points.Select(point => (point, id)), batch);

    private bool Change(IEnumerable<(Point Point, char Value)> cells, bool batch)
    {
        if (document.Room is not { } room || Data is not { } data || Hidden(Layer))
            return false;
        if (!batch)
            Finish();
        Dictionary<int, TileChange> changes = new();
        bool blocked = false;
        foreach (var (p, value) in cells)
        {
            int index = data.Index(p);
            char before = data[index];
            if (before == value || changes.ContainsKey(index))
                continue;
            if (Layer == TileLayer.Foreground && before == '0' && value != '0' && document.Tiles.OverlapsPlayer(ToWorld(p)))
            {
                blocked = true;
                continue;
            }
            changes[index] = new TileChange(index, before, value);
        }
        if (changes.Count == 0)
        {
            if (blocked) document.Report("Player occupies the tile.");
            return false;
        }

        TileEdit edit = new(room, Layer, changes.Values.ToArray());
        edit.Apply(true);
        try
        {
            if (!document.Tiles.Sync(edit, true))
            {
                edit.Apply(false);
                document.Report("Player occupies the tile.");
                return false;
            }
        }
        catch (Exception error)
        {
            edit.Apply(false);
            document.Report("Tile update failed: " + error.Message);
            return false;
        }

        if (!batch) document.CommitTiles(edit);
        else
            foreach (TileChange change in edit.Changes)
                stroke[change.Index] = stroke.TryGetValue(change.Index, out TileChange original)
                    ? change with { Before = original.Before } : change;
        foreach (char id in edit.Changes.Select(change => change.After).Where(id => id != '0').Distinct())
            if (Catalog.FirstOrDefault(item => item.Id == id) is { } used)
                document.Materials.Used(MaterialKey.Tile(Layer, used), $"[{used.Id}] {used.Name}");
        return true;
    }

    private static Rectangle Area(Point a, Point b) => new(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y),
        Math.Abs(a.X - b.X) + 1, Math.Abs(a.Y - b.Y) + 1);

    private static IEnumerable<Point> Points(Rectangle r)
    {
        for (int y = r.Top; y < r.Bottom; y++)
            for (int x = r.Left; x < r.Right; x++)
                yield return new Point(x, y);
    }

    private static IEnumerable<Point> Line(Point a, Point b)
    {
        int dx = Math.Abs(b.X - a.X), dy = -Math.Abs(b.Y - a.Y);
        int sx = Math.Sign(b.X - a.X), sy = Math.Sign(b.Y - a.Y);
        int error = dx + dy;
        while (true)
        {
            yield return a;
            if (a == b) yield break;
            int twice = 2 * error;
            if (twice >= dy) { error += dy; a.X += sx; }
            if (twice <= dx) { error += dx; a.Y += sy; }
        }
    }
}
