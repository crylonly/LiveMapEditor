using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Monocle;

namespace Celeste.Mod.LiveMapEditor;

internal sealed class ChapterNavigator : IDisposable
{
    internal readonly record struct View(Vector2 Center, float Scale, Rectangle Canvas)
    {
        public Vector2 Project(Vector2 world) => Canvas.Center.ToVector2() + (world - Center) * Scale;
        public Vector2 Unproject(Vector2 local) => Center + (local - Canvas.Center.ToVector2()) / Scale;
        public Rectangle Project(Rectangle bounds)
        {
            Vector2 a = Project(bounds.Location.ToVector2()), b = a + new Vector2(bounds.Width, bounds.Height) * Scale;
            int x = (int)MathF.Floor(a.X), y = (int)MathF.Floor(a.Y);
            return new(x, y, Math.Max(1, (int)MathF.Ceiling(b.X) - x), Math.Max(1, (int)MathF.Ceiling(b.Y) - y));
        }
    }

    internal sealed class Preview(LevelData data)
    {
        public LevelData Data { get; } = data;
        public Texture2D? Texture;
        public RoomDocument? Source;
        public int Foreground, Background;
        public MapObject[]? Objects;
    }

    private readonly List<Preview> rooms = [];
    private MapData? map;
    private MapDocument? document;
    private Rectangle extent;
    private int scan, searchIndex = -1;
    private Vector2 center, anchorWorld, anchorScreen, lastMouse;
    private float zoom = 1, target = 1, clickTime;
    private string? clicked;
    private bool panning;
    public IReadOnlyList<Preview> Rooms => rooms;
    public bool Focused { get; private set; }
    public bool Capturing => Focused || Progress > 0;
    public float Progress { get; private set; }
    public string? Selected { get; private set; }
    public string Search { get; private set; } = "";
    public string Status { get; set; } = "";

    public void Bind(MapData? value, MapDocument? edits)
    {
        document = edits;
        if (ReferenceEquals(map, value)) return;
        Dispose();
        map = value;
        scan = 0;
        if (value == null) return;
        foreach (LevelData room in value.Levels.Where(r => r.Bounds.Width > 0 && r.Bounds.Height > 0))
        {
            extent = rooms.Count == 0 ? room.Bounds : Rectangle.Union(extent, room.Bounds);
            rooms.Add(new Preview(room));
        }
        Overview();
    }

    public void SetFocus(bool value)
    {
        Focused = value && rooms.Count > 0;
        ReleasePointer();
        if (value) Status = "";
    }

    public void ReleasePointer()
    {
        panning = false;
        clicked = null;
    }

    private UiTrack focusMotion;
    private double focusClock;

    public void Tick(float delta, float uiDelta, float speed)
    {
        float next = MathHelper.Lerp(zoom, target, 1 - MathF.Exp(-19 * delta));
        if (Math.Abs(next - target) < .001f) next = target;
        if (zoom != next) center = anchorWorld - anchorScreen / next;
        zoom = next;
        focusClock += uiDelta;
        Progress = focusMotion.To(new(Focused ? 1 : 0, 0, 0, 0), focusClock, speed <= 0 ? 0 : .25f / speed,
            UiEase.Linear, Vector4.Zero).X;
        clickTime -= delta;
    }

    public void Overview()
    {
        center = extent.Center.ToVector2();
        zoom = target = 1;
    }

    public void Locate(string name)
    {
        if (rooms.FirstOrDefault(room => room.Data.Name == name) is not { } item) return;
        Selected = name;
        center = item.Data.Bounds.Center.ToVector2();
        zoom = target = 2;
        clicked = null;
    }

    public void Filter(string value)
    {
        Search = value;
        searchIndex = -1;
        clicked = null;
    }

    public void NextMatch()
    {
        if (Search.Length == 0) return;
        string[] matches = rooms.Select(room => room.Data.Name).Where(Matches)
            .OrderByDescending(name => name.Equals(Search, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (matches.Length == 0) { Status = "No rooms match."; return; }
        searchIndex = (searchIndex + 1) % matches.Length;
        Locate(matches[searchIndex]);
        Status = $"{searchIndex + 1} / {matches.Length}  {Selected}";
    }

    public bool Matches(string name) => name.Contains(Search, StringComparison.OrdinalIgnoreCase);

    public View GetView(Rectangle canvas, bool interactive)
    {
        float fit = Math.Min(Math.Max(1, canvas.Width - 12) / (float)Math.Max(1, extent.Width),
            Math.Max(1, canvas.Height - 12) / (float)Math.Max(1, extent.Height));
        float blend = interactive ? Progress * Progress * (3 - 2 * Progress) : 0;
        return new(Vector2.Lerp(extent.Center.ToVector2(), center, blend), fit * MathHelper.Lerp(1, zoom, blend), canvas);
    }

    public string? Hit(View view, Point local)
    {
        Vector2 world = view.Unproject(local.ToVector2());
        return rooms.LastOrDefault(room => Matches(room.Data.Name) &&
            EditorLayout.Contains(room.Data.Bounds, world))?.Data.Name;
    }

    public string? Interact(EditorInput input, Point point, Rectangle canvas)
    {
        if (!Focused || Progress < .97f) return null;
        Vector2 cursor = point.ToVector2();
        var view = GetView(canvas, true);
        if (!input.MiddleHeld && !input.RightHeld) panning = false;
        if (canvas.Contains(point) && (input.MiddlePressed || input.RightPressed))
        {
            panning = true;
            lastMouse = cursor;
        }
        if (panning)
        {
            Vector2 delta = (lastMouse - cursor) / view.Scale;
            center += delta;
            anchorWorld += delta;
            lastMouse = cursor;
        }
        if (panning || !canvas.Contains(point)) return null;
        if (input.WheelSteps != 0)
        {
            anchorWorld = view.Unproject(cursor);
            anchorScreen = (cursor - canvas.Center.ToVector2()) / (view.Scale / zoom);
            target = Math.Clamp(target * MathF.Pow(1.22f, input.WheelSteps), .6f, 24);
        }
        if (!input.LeftPressed || Hit(view, point) is not { } room) return null;
        Selected = room;
        if (clicked == room && clickTime > 0) { clicked = null; return room; }
        clicked = room;
        clickTime = .42f;
        return null;
    }

    public void Refresh(GraphicsDevice device, string current)
    {
        if (rooms.Count == 0) return;
        if (rooms.FirstOrDefault(room => room.Data.Name == current) is { } active) Refresh(active);
        for (int n = 0; n < Math.Min(rooms.Count, Focused ? 4 : 2); n++)
        {
            Refresh(rooms[scan]);
            scan = (scan + 1) % rooms.Count;
        }

        void Refresh(Preview item)
        {
            RoomDocument? room = document?.ExistingRoom(item.Data.Name);
            var fg = room?.Tiles(TileLayer.Foreground);
            var bg = room?.Tiles(TileLayer.Background);
            int fore = fg?.Revision ?? 0, back = bg?.Revision ?? 0;
            if (item.Texture != null && item.Foreground == fore && item.Background == back &&
                ReferenceEquals(item.Objects, room?.Objects) && ReferenceEquals(item.Source, room)) return;
            item.Foreground = fore;
            item.Background = back;
            item.Objects = room?.Objects;
            item.Source = room;
            int cols = (item.Data.Bounds.Width + 7) / 8, rows = (item.Data.Bounds.Height + 7) / 8;
            int divider = Math.Max(1, (Math.Max(cols, rows) + 255) / 256);
            int width = (cols + divider - 1) / divider, height = (rows + divider - 1) / divider;
            var pixels = new Color[width * height];
            Array.Fill(pixels, new Color(25, 33, 50));
            Paint(bg, item.Data.Bg, new Color(68, 77, 108));
            Paint(fg, item.Data.Solids, new Color(153, 177, 199));
            if (room == null)
                foreach (EntityData entity in item.Data.Entities) Marker(entity.Position);
            else
                foreach (MapObject entity in room.Objects)
                    if (entity.Layer == ObjectLayer.Entities) Marker(entity.Position);
            item.Texture ??= new Texture2D(device, width, height);
            item.Texture.SetData(pixels);

            void Paint(RoomTileLayer? tiles, string raw, Color color)
            {
                string[]? lines = tiles == null ? RoomTileLayer.Split(raw ?? "") : null;
                int limit = Math.Min(rows, tiles?.Height ?? lines!.Length);
                for (int y = 0; y < limit; y++)
                {
                    int count = Math.Min(cols, tiles?.Width ?? lines![y].Length);
                    for (int x = 0; x < count; x++)
                    {
                        char value = tiles == null ? lines![y][x] : tiles[y * tiles.Width + x];
                        if (value is not ('0' or ' ')) pixels[y / divider * width + x / divider] = color;
                    }
                }
            }

            void Marker(Vector2 position)
            {
                int x = (int)MathF.Floor(position.X / (8 * divider)), y = (int)MathF.Floor(position.Y / (8 * divider));
                if ((uint)x < (uint)width && (uint)y < (uint)height) pixels[y * width + x] = new Color(191, 154, 105);
            }
        }
    }

    public void Dispose()
    {
        foreach (Preview room in rooms) room.Texture?.Dispose();
        rooms.Clear();
        map = null;
        Focused = false;
        Progress = 0;
        Selected = null;
        Search = Status = "";
        searchIndex = -1;
    }
}
