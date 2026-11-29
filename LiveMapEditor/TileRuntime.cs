using Microsoft.Xna.Framework;
using Monocle;

namespace Celeste.Mod.LiveMapEditor;

internal sealed class TileRuntime
{
    private Level? level;
    private TileMapLayout? layout;
    private readonly VirtualMap<char>?[] projections = new VirtualMap<char>?[2];
    private HashSet<Point>? backgroundScenery;
    private readonly Dictionary<Component, bool> hiddenComponents = new();

    public void Bind(Level target, MapDocument document)
    {
        if (level == target)
            return;
        if (level != null) End(level);
        level = target;
        layout = new TileMapLayout(target.Session.MapData, document);
        Array.Clear(projections);
        backgroundScenery = null;
    }

    public void End(Level target)
    {
        if (level != target)
            return;
        SetVisible(TileLayer.Foreground, true);
        SetVisible(TileLayer.Background, true);
        level = null;
        layout = null;
        Array.Clear(projections);
        backgroundScenery = null;
    }

    public void SetVisible(TileLayer layer, bool visible)
    {
        if (level == null)
            return;
        var (grid, animated) = Graphics(level, layer);
        UpdateVisibility(grid);
        UpdateVisibility(animated);

        void UpdateVisibility(Component component)
        {
            if (visible)
            {
                if (hiddenComponents.Remove(component, out bool original))
                    component.Visible = original;
            }
            else
            {
                hiddenComponents.TryAdd(component, component.Visible);
                component.Visible = false;
            }
        }
    }

    public bool Sync(TileEdit edit, bool forward)
    {
        if (level == null || layout == null || edit.Changes.Length == 0)
            return true;
        bool foreground = edit.Layer == TileLayer.Foreground;
        VirtualMap<char> live = foreground ? level.SolidsData : level.BgData;
        LevelData room = layout.Room(edit.Room.Name);
        Point offset = layout.Offset(room);
        RoomTileLayer model = edit.Room.Tiles(edit.Layer);
        Rectangle affected = Rectangle.Empty;
        var cells = new List<(Point Position, char Value)>(edit.Changes.Length);
        var projection = projections[(int)edit.Layer];
        VirtualMap<char>? nextProjection = null;

        foreach (TileChange change in edit.Changes)
        {
            Point p = model.PointAt(change.Index);
            Rectangle cell = new(p.X, p.Y, 1, 1);
            affected = affected.IsEmpty ? cell : Rectangle.Union(affected, cell);
        }

        if (layout.RequiresProjection(room, affected))
        {
            if (projection == null)
            {
                edit.Apply(!forward);
                try { projection = layout.Project(edit.Layer); }
                finally { edit.Apply(forward); }
            }
            nextProjection = layout.Project(edit.Layer);
            for (int x = 0; x < live.Columns; x += VirtualMap<char>.SegmentSize)
                for (int y = 0; y < live.Rows; y += VirtualMap<char>.SegmentSize)
                {
                    if (!projection.AnyInSegmentAtTile(x, y) && !nextProjection.AnyInSegmentAtTile(x, y))
                        continue;
                    int right = Math.Min(x + VirtualMap<char>.SegmentSize, live.Columns);
                    int bottom = Math.Min(y + VirtualMap<char>.SegmentSize, live.Rows);
                    for (int px = x; px < right; px++)
                        for (int py = y; py < bottom; py++)
                            if (projection[px, py] != nextProjection[px, py])
                                cells.Add((new Point(px, py), nextProjection[px, py]));
                }
        }
        else
        {
            foreach (TileChange change in edit.Changes)
                cells.Add((offset + model.PointAt(change.Index), forward ? change.After : change.Before));
        }

        if (foreground && level.Tracker.GetEntity<Player>() is { Dead: false, Collider: { } collider }
            && cells.Any(cell => cell.Value != '0' && !level.SolidTiles.Grid[cell.Position.X, cell.Position.Y]
                && collider.Collide(WorldCell(level, cell.Position))))
            return false;

        if (edit.Layer == TileLayer.Background)
            backgroundScenery ??= SceneryCells(level);
        var before = cells.Select(cell => (cell.Position, Value: live[cell.Position.X, cell.Position.Y],
            Solid: foreground && level.SolidTiles.Grid[cell.Position.X, cell.Position.Y])).ToArray();
        Point[] changed = cells.Select(cell => cell.Position).ToArray();
        try
        {
            foreach (var (p, value) in cells)
            {
                live[p.X, p.Y] = value;
                if (foreground)
                    level.SolidTiles.Grid[p.X, p.Y] = value != '0';
            }
            Refresh(level, edit.Layer, live, changed);
        }
        catch
        {
            foreach (var (p, value, solid) in before)
            {
                live[p.X, p.Y] = value;
                if (foreground)
                    level.SolidTiles.Grid[p.X, p.Y] = solid;
            }
            try { Refresh(level, edit.Layer, live, changed); }
            catch (Exception rollback)
            {
                Logger.Log(LogLevel.Error, "LiveMapEditor", $"Could not restore the native tile graphics: {rollback.Message}");
            }
            throw;
        }

        if (nextProjection != null)
            projections[(int)edit.Layer] = nextProjection;
        else if (projection != null)
            foreach (var (p, value) in cells)
                projection[p.X, p.Y] = value;
        if (foreground && cells.Count > 0)
            foreach (Component component in level.Tracker.GetComponents<VertexLight>())
                ((VertexLight)component).Dirty = true;
        return true;
    }

    private void Refresh(Level current, TileLayer layer, VirtualMap<char> data, IEnumerable<Point> changed)
    {
        Autotiler tiler = NativeTileRules.Autotiler(layer);
        Point radius = NativeTileRules.Radius(tiler);
        var (grid, animated) = Graphics(current, layer);
        HashSet<Point> dirty = [];
        foreach (Point p in changed)
            for (int y = Math.Max(0, p.Y - radius.Y); y <= Math.Min(data.Rows - 1, p.Y + radius.Y); y++)
                for (int x = Math.Max(0, p.X - radius.X); x <= Math.Min(data.Columns - 1, p.X + radius.X); x++)
                    dirty.Add(new Point(x, y));

        int seed = current.Session.MapData.LoadSeed;
        Calc.PushRandom(seed);
        try
        {
            foreach (Point p in dirty)
            {
                bool scenery = layer == TileLayer.Foreground
                    ? current.FgTilesLightMask.Tiles[p.X, p.Y] != null
                    : backgroundScenery!.Contains(p);
                NativeTileRules.Refresh(tiler, layer, data, grid, animated, p, scenery, seed);
            }
        }
        finally { Calc.PopRandom(); }
    }

    public bool OverlapsPlayer(Point world)
    {
        if (level?.Tracker.GetEntity<Player>() is not { Dead: false, Collider: { } collider })
            return false;
        return collider.Collide(new Rectangle(world.X * 8, world.Y * 8, 8, 8));
    }

    private static Rectangle WorldCell(Level level, Point cell) =>
        new((int)level.SolidTiles.X + cell.X * 8, (int)level.SolidTiles.Y + cell.Y * 8, 8, 8);

    private static (TileGrid, AnimatedTiles) Graphics(Level level, TileLayer layer) => layer == TileLayer.Foreground
        ? (level.SolidTiles.Tiles, level.SolidTiles.AnimatedTiles)
        : (level.BgTiles.Tiles, level.BgTiles.AnimatedTiles);

    private static HashSet<Point> SceneryCells(Level level)
    {
        HashSet<Point> cells = [];
        Point mapOrigin = level.TileBounds.Location;
        foreach (LevelData room in level.Session.MapData.Levels)
        {
            if (string.IsNullOrEmpty(room.BgTiles))
                continue;
            Rectangle r = room.TileBounds;
            int[,] ids = Calc.ReadCSVIntGrid(room.BgTiles, r.Width, r.Height);
            for (int y = 0; y < r.Height; y++)
                for (int x = 0; x < r.Width; x++)
                    if (ids[x, y] >= 0)
                        cells.Add(new Point(r.X + x, r.Y + y) - mapOrigin);
        }
        return cells;
    }
}
