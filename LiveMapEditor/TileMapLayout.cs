using Microsoft.Xna.Framework;
using Monocle;

namespace Celeste.Mod.LiveMapEditor;

// Chapter topology assembled by LevelLoader before either Autotiler runs.
// Reproject it when an edge changes so padding and filler stay in sync.
internal sealed class TileMapLayout(MapData map, MapDocument document)
{
    private const int Padding = 3;
    private const int OpenVerticalEdge = 7;
    private readonly Rectangle bounds = map.TileBounds;
    private readonly Dictionary<string, LevelData> rooms = map.Levels.ToDictionary(room => room.Name);

    public LevelData Room(string name) => rooms[name];
    public Point Offset(LevelData room) => room.TileBounds.Location - bounds.Location;

    public bool RequiresProjection(LevelData room, Rectangle changed)
    {
        Rectangle area = room.TileBounds;
        if (changed.Left == 0 || changed.Top == 0 || changed.Right == area.Width || changed.Bottom == area.Height)
            return true;
        changed.Offset(area.X, area.Y);
        return map.Levels.Any(other => other != room && other.TileBounds.Intersects(changed))
            || map.Filler.Any(filler => filler.Intersects(changed));
    }

    public VirtualMap<char> Project(TileLayer layer)
    {
        bool foreground = layer == TileLayer.Foreground;
        var tiles = new VirtualMap<char>(bounds.Width, bounds.Height, '0');
        var occupied = new VirtualMap<bool>(bounds.Width, bounds.Height, false);
        var opened = document.OpenRooms.ToDictionary(room => room.Name);
        foreach (LevelData data in map.Levels)
        {
            Point offset = Offset(data);
            string text = foreground ? data.Solids : data.Bg;
            if (opened.TryGetValue(data.Name, out RoomDocument? room) && room.Tiles(layer).Changed)
                text = room.Tiles(layer).Text();
            string[] rows = RoomTileLayer.Split(text ?? "");
            for (int y = 0; y < rows.Length; y++)
                for (int x = 0; x < rows[y].Length; x++)
                    tiles[offset.X + x, offset.Y + y] = rows[y][x];

            Rectangle r = Local(data.TileBounds);
            for (int x = r.Left; x < r.Right; x++)
                for (int y = r.Top; y < r.Bottom; y++)
                    occupied[x, y] = true;
        }

        foreach (Rectangle filler in map.Filler)
        {
            Rectangle r = Local(filler);
            for (int x = r.Left; x < r.Right; x++)
                for (int y = r.Top; y < r.Bottom; y++)
                {
                    if (foreground)
                    {
                        char id = r.Top > 0 ? tiles[x, r.Top - 1] : '0';
                        if (id == '0' && r.Left > 0) id = tiles[r.Left - 1, y];
                        if (id == '0' && r.Right < tiles.Columns - 1) id = tiles[r.Right, y];
                        if (id == '0' && r.Bottom < tiles.Rows - 1) id = tiles[x, r.Bottom];
                        tiles[x, y] = id == '0' ? '1' : id;
                    }
                    occupied[x, y] = true;
                }
        }

        if (foreground)
            foreach (LevelData room in map.Levels)
            {
                Rectangle r = Local(room.TileBounds);
                for (int x = r.Left; x < r.Right; x++)
                {
                    Reserve(x, r.Top, -1);
                    Reserve(x, r.Bottom - 1, 1);
                }
            }

        foreach (LevelData room in map.Levels)
        {
            Rectangle r = Local(room.TileBounds);
            for (int x = r.Left; x < r.Right; x++)
            {
                Extend(x, r.Top, 0, -1);
                Extend(x, r.Bottom - 1, 0, 1);
            }
            for (int y = Math.Max(0, r.Top - Padding - 1); y < Math.Min(tiles.Rows, r.Bottom + Padding + 1); y++)
            {
                Extend(r.Left, y, -1, 0);
                Extend(r.Right - 1, y, 1, 0);
            }
        }
        return tiles;

        void Reserve(int x, int y, int step)
        {
            if (tiles[x, y] != '0')
                return;
            for (int i = 1; i <= OpenVerticalEdge && (uint)(y + i * step) < (uint)tiles.Rows; i++)
                occupied[x, y + i * step] = true;
        }

        void Extend(int x, int y, int dx, int dy)
        {
            char id = tiles[x, y];
            for (int i = 1; i <= Padding; i++)
            {
                int nextX = x + i * dx;
                int nextY = y + i * dy;
                if ((uint)nextX >= (uint)tiles.Columns || (uint)nextY >= (uint)tiles.Rows || occupied[nextX, nextY])
                    break;
                tiles[nextX, nextY] = id;
            }
        }
    }

    private Rectangle Local(Rectangle area) => new(area.X - bounds.X, area.Y - bounds.Y, area.Width, area.Height);
}
