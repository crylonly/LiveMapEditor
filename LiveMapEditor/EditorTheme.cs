using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Monocle;

namespace Celeste.Mod.LiveMapEditor;

internal static class EditorTheme
{
    public static LiveMapEditorSettings? Settings { get; private set; }
    public static bool IsCanvas => Settings?.CanvasTheme == true;
    public static Color Canvas => IsCanvas ? new(24, 26, 27) : new(12, 15, 21);
    public static Color Panel => IsCanvas ? new(33, 35, 36) : new(22, 27, 35);
    public static Color Input => IsCanvas ? new(46, 49, 50) : new(42, 50, 63);
    public static Color Border => IsCanvas ? new(73, 77, 78) : new(61, 73, 88);
    public static Color Accent { get; private set; } = new(116, 224, 213);
    public static Color Selected => Color.Lerp(Panel, Accent, IsCanvas ? .10f : .22f);
    public static Color Hover => IsCanvas ? Color.White * .095f : new(48, 62, 76);
    public static Color Pressed => Color.Lerp(Panel, Accent, .33f);
    public static float ControlOpacity => Fraction(Settings?.ControlOpacity ?? 70);
    public static Color ControlFill(bool over, bool active, bool pressed, bool input) =>
        pressed ? Color.Lerp(Input, Accent, IsCanvas ? .19f : .25f) :
        active ? Color.Lerp(Input, Accent, input ? .10f : .19f) * .86f :
        over ? Color.Lerp(Input, Color.White, .11f) * .72f :
        input ? Input * .72f : Color.Transparent;
    public static Color Card => IsCanvas ? new Color(56, 59, 60) * Fraction(Settings?.CardOpacity ?? 35) : Input;
    public static readonly Color Text = new(241, 245, 249), Muted = new(180, 192, 205),
        Subtle = new(139, 153, 169), Disabled = new(113, 129, 147), Warning = new(254, 196, 113),
        GizmoUnderlay = new(14, 19, 29);
    public static Color GizmoEdge => Color.Lerp(Accent, Color.White, .2f);
    public static float Fraction(int percent) => Math.Clamp(percent, 0, 100) / 100f;
    private static Texture2D? arc;
    private static string? accentText;
    private static string? language;
    private const int ArcSize = 32;

    public const int Toolbar = 28, Footer = 21, Header = 21, Shelf = 36, Padding = 7, Gap = 4, Hit = 24,
        LeftWidth = 105, RightWidth = 150, InputHeight = 17, Radius = 2, BorderWidth = 1;
    public const float SolidOpacity = 1f, OverlayOpacity = .93f, Title = .21f, Group = .17f, Body = .16f,
        Small = .14f, IconSize = 14, IconStroke = 1.4f, Handle = 7, GizmoStroke = 1.5f;

    public static void Configure(LiveMapEditorSettings settings)
    {
        if (language != settings.Language)
        {
            language = settings.Language;
            UiText.ReloadLanguage();
        }
        Settings = settings;
        if (accentText == settings.UiAccent) return;
        accentText = settings.UiAccent;
        Accent = TryAccent(accentText, out Color accent) ? accent : new(116, 224, 213);
    }

    public static bool TryAccent(string? text, out Color color)
    {
        color = Color.White;
        string hex = (text ?? "").Trim().TrimStart('#');
        if (hex.Length != 6 || !uint.TryParse(hex, System.Globalization.NumberStyles.HexNumber, null, out uint value))
            return false;
        color = new((int)(value >> 16), (int)(value >> 8 & 255), (int)(value & 255));
        return true;
    }

    public static void Surface(Rectangle box, Color color, int radius = -1)
    {
        if (box.Width <= 0 || box.Height <= 0 || color.A == 0) return;
        radius = Math.Clamp(radius < 0 ? Settings?.CornerRadius ?? 4 : radius, 0, Math.Min(box.Width, box.Height) / 2);
        if (radius == 0) { Draw.Rect(box, color); return; }
        SpriteBatch batch = Draw.SpriteBatch;
        if (arc == null || arc.IsDisposed || arc.GraphicsDevice != batch.GraphicsDevice)
        {
            arc?.Dispose();
            arc = new Texture2D(batch.GraphicsDevice, ArcSize, ArcSize);
            var pixels = new Color[ArcSize * ArcSize];
            for (int y = 0; y < ArcSize; y++)
                for (int x = 0; x < ArcSize; x++)
                {
                    float distance = Vector2.Distance(new(x + .5f, y + .5f), new(ArcSize));
                    pixels[y * ArcSize + x] = Color.White * Math.Clamp((ArcSize - distance) / 4 + .5f, 0, 1);
                }
            arc.SetData(pixels);
        }
        var solid = new Rectangle(ArcSize - 1, ArcSize - 1, 1, 1);
        batch.Draw(arc, new Rectangle(box.X + radius, box.Y, box.Width - 2 * radius, radius), solid, color);
        batch.Draw(arc, new Rectangle(box.X, box.Y + radius, box.Width, box.Height - 2 * radius), solid, color);
        batch.Draw(arc, new Rectangle(box.X + radius, box.Bottom - radius, box.Width - 2 * radius, radius), solid, color);
        batch.Draw(arc, new Rectangle(box.X, box.Y, radius, radius), null, color, 0, Vector2.Zero, SpriteEffects.None, 0);
        batch.Draw(arc, new Rectangle(box.Right - radius, box.Y, radius, radius), null, color, 0, Vector2.Zero, SpriteEffects.FlipHorizontally, 0);
        batch.Draw(arc, new Rectangle(box.X, box.Bottom - radius, radius, radius), null, color, 0, Vector2.Zero, SpriteEffects.FlipVertically, 0);
        batch.Draw(arc, new Rectangle(box.Right - radius, box.Bottom - radius, radius, radius), null, color, 0, Vector2.Zero,
            SpriteEffects.FlipHorizontally | SpriteEffects.FlipVertically, 0);
    }

    public static void Dispose()
    {
        arc?.Dispose();
        arc = null;
        UiTypography.Dispose();
        UiBackground.Invalidate();
        Settings = null;
        language = null;
    }
}

internal enum EditorIcon
{
    Select, Brush, Erase, Rectangle, Fill, Pick, Delete, Save, Undo, Redo, Pin, Grid, Play, Pause,
    FlipX, FlipY, Left, Right, Close, Overlay, Variables, Library, Copy, Up, Down, Visible, Lock, Replace,
    Rotate, Link, Tiles, Decal, Entity, Trigger, Style, Reset, Circle, Angle, Vector, Star, Recent, Unlink, Lighting,
    ForegroundTiles, BackgroundTiles, ForegroundDecal, BackgroundDecal, Search, FolderLocate, Chevron, Info, List,
    Settings, More, Plus, Minus, Monitor, Keyboard, Palette, Activity, Restore
}

internal static class EditorIcons
{
    private const int MaskSize = 64;
    private static readonly Dictionary<EditorIcon, Texture2D> Masks = [];
    private static Texture2D? atlas;
    private static Dictionary<EditorIcon, Rectangle>? sources;

    public static void DrawAt(EditorIcon icon, Vector2 center, Color color, float rotation = 0, float size = EditorTheme.IconSize)
    {
        var graphics = Draw.SpriteBatch.GraphicsDevice;
        if (sources == null)
        {
            sources = [];
            using var data = UiTypography.Resource("icons.tsv");
            if (data != null)
            {
                using var reader = new StreamReader(data);
                while (reader.ReadLine() is { } line)
                {
                    string[] cells = line.Split('\t');
                    sources.Add(Enum.Parse<EditorIcon>(cells[0]), new(int.Parse(cells[1]), int.Parse(cells[2]), MaskSize, MaskSize));
                }
            }
        }
        if (sources.TryGetValue(icon, out Rectangle source))
        {
            if (atlas == null || atlas.IsDisposed || atlas.GraphicsDevice != graphics)
            {
                atlas?.Dispose();
                using var data = UiTypography.Resource("icons.png")!;
                atlas = UiTypography.LoadMask(graphics, data);
            }
            Draw.SpriteBatch.Draw(atlas, center, source, color, rotation, new Vector2(MaskSize / 2f), size / MaskSize, SpriteEffects.None, 0);
            return;
        }
        if (!Masks.TryGetValue(icon, out var mask) || mask.IsDisposed || mask.GraphicsDevice != graphics)
        {
            mask?.Dispose();
            Masks[icon] = mask = Rasterize(graphics, icon);
        }
        Draw.SpriteBatch.Draw(mask, center, null, color, rotation, new Vector2(MaskSize / 2f),
            size / MaskSize, SpriteEffects.None, 0);
    }

    public static void Dispose()
    {
        foreach (var mask in Masks.Values) mask.Dispose();
        Masks.Clear();
        atlas?.Dispose();
        atlas = null;
    }

    private static Texture2D Rasterize(GraphicsDevice graphics, EditorIcon icon)
    {
        var strokes = new List<(Vector2 Start, Vector2 End)>();
        void Line(float a, float b, float c, float d) => strokes.Add((new(a, b), new(c, d)));
        void Path(ReadOnlySpan<int> points)
        {
            for (int i = 2; i < points.Length; i += 2) Line(points[i - 2], points[i - 1], points[i], points[i + 1]);
        }
        void Box(int a, int b, int c, int d) => Path([a,b,c,b,c,d,a,d,a,b]);
        switch (icon)
        {
            case EditorIcon.ForegroundTiles: case EditorIcon.BackgroundTiles:
            case EditorIcon.ForegroundDecal: case EditorIcon.BackgroundDecal:
                bool foreground = icon is EditorIcon.ForegroundTiles or EditorIcon.ForegroundDecal;
                bool tiles = icon is EditorIcon.ForegroundTiles or EditorIcon.BackgroundTiles;
                if (foreground) { Path([2,10,2,2,10,2]); Box(5,5,14,14); }
                else { Path([6,14,14,14,14,6]); Box(2,2,11,11); }
                int origin = foreground ? 5 : 2;
                if (tiles)
                {
                    Line(origin + 4, origin, origin + 4, origin + 9);
                    Line(origin, origin + 4, origin + 9, origin + 4);
                }
                else Path([origin+1,origin+7,origin+3,origin+4,origin+5,origin+6,origin+8,origin+3]);
                break;
            default: Box(2,3,14,13); break;
        }

        var pixels = new Color[MaskSize * MaskSize];
        const float step = 16f / MaskSize;
        const float radius = EditorTheme.IconStroke * 8f / EditorTheme.IconSize;
        for (int y = 0; y < MaskSize; y++)
        for (int x = 0; x < MaskSize; x++)
        {
            var point = new Vector2((x + .5f) * step, (y + .5f) * step);
            float cover = 0;
            foreach (var (start, end) in strokes)
            {
                Vector2 direction = end - start;
                float size = direction.LengthSquared();
                float along = size > 0 ? Math.Clamp(Vector2.Dot(point - start, direction) / size, 0, 1) : 0;
                float distance = Vector2.Distance(point, start + direction * along);
                cover = Math.Max(cover, Math.Clamp((radius - distance) / .8f + .5f, 0, 1));
            }
            pixels[y * MaskSize + x] = Color.White * cover;
        }
        var mask = new Texture2D(graphics, MaskSize, MaskSize);
        mask.SetData(pixels);
        return mask;
    }
}
