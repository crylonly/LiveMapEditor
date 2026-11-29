using System.Globalization;
using System.Text;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Monocle;

namespace Celeste.Mod.LiveMapEditor;

internal enum UiTextAlignment { Center, Left, Right }

internal static class UiTypography
{
    private readonly record struct Glyph(int Page, Rectangle Source, float X, float Y, float Advance);
    private static readonly Dictionary<int, Glyph> Glyphs = [];
    private static readonly Dictionary<int, Texture2D> Pages = [];
    private static int loadedWeight;
    public static float Size => Math.Clamp(EditorTheme.Settings?.FontScale ?? 100, 85, 120) / 100f;

    internal static Stream? Resource(string name) => typeof(UiTypography).Assembly.GetManifestResourceStream("UI/" + name);

    internal static Texture2D LoadMask(GraphicsDevice graphics, Stream stream)
    {
        Texture2D.TextureDataFromStreamEXT(stream, out int width, out int height, out byte[] pixels);
        for (int i = 0; i < pixels.Length; i += 4)
        {
            byte alpha = pixels[i + 3];
            pixels[i] = pixels[i + 1] = pixels[i + 2] = alpha;
        }
        var texture = new Texture2D(graphics, width, height);
        texture.SetData(pixels);
        return texture;
    }

    private static bool Load()
    {
        int weight = 400 + 100 * Math.Clamp(EditorTheme.Settings?.FontWeight ?? 1, 0, 3);
        if (loadedWeight == weight) return Glyphs.Count != 0;
        Dispose();
        Glyphs.Clear();
        loadedWeight = weight;
        using var stream = Resource($"glyphs-{weight}.tsv");
        if (stream == null) return false;
        using var reader = new StreamReader(stream);
        while (reader.ReadLine() is { } line)
        {
            string[] cells = line.Split('\t');
            int N(int i) => int.Parse(cells[i], CultureInfo.InvariantCulture);
            float F(int i) => float.Parse(cells[i], CultureInfo.InvariantCulture);
            Glyphs.Add(N(0), new(N(1), new(N(2), N(3), N(4), N(5)), F(6), F(7), F(8)));
        }
        return true;
    }

    private static Glyph Resolve(Rune rune) => Glyphs.GetValueOrDefault(rune.Value, Glyphs[0xFFFD]);

    public static Vector2 Measure(string value)
    {
        if (!Load()) return ActiveFont.Measure(value) * Size;
        float width = 0;
        foreach (Rune rune in value.EnumerateRunes()) width += Resolve(rune).Advance;
        return new(width * Size, 54 * Size);
    }

    public static int Fit(string value, float width, float scale)
    {
        if (width <= 0) return 0;
        if (!Load())
        {
            int length = value.Length;
            while (length > 0 && Measure(value[..length]).X * scale > width) length--;
            return length;
        }
        int count = 0;
        float remaining = width / (Size * scale);
        foreach (Rune rune in value.EnumerateRunes())
        {
            remaining -= Resolve(rune).Advance;
            if (remaining < 0) break;
            count += rune.Utf16SequenceLength;
        }
        return count;
    }

    public static Vector2 AlignedOrigin(string value, Rectangle area, float scale, UiTextAlignment alignment)
    {
        var (min, max) = InkBounds(value, scale);
        float x = alignment switch
        {
            UiTextAlignment.Left => area.Left - min.X,
            UiTextAlignment.Right => area.Right - max.X,
            _ => area.X + (area.Width - min.X - max.X) * .5f
        };
        return new(x, area.Y + (area.Height - min.Y - max.Y) * .5f);
    }

    internal static (Vector2 Min, Vector2 Max) InkBounds(string value, float scale)
    {
        if (!Load()) return (Vector2.Zero, ActiveFont.Measure(value) * (Size * scale));
        Vector2 min = new(float.PositiveInfinity), max = new(float.NegativeInfinity);
        float pen = 0;
        foreach (Rune rune in value.EnumerateRunes())
        {
            Glyph glyph = Resolve(rune);
            if (glyph.Source.Width > 0 && glyph.Source.Height > 0)
            {
                Vector2 corner = new(pen + glyph.X, glyph.Y);
                min = Vector2.Min(min, corner);
                max = Vector2.Max(max, corner + new Vector2(glyph.Source.Width, glyph.Source.Height));
            }
            pen += glyph.Advance;
        }
        if (float.IsPositiveInfinity(min.X)) return (Vector2.Zero, Vector2.Zero);
        return (min * (Size * scale), max * (Size * scale));
    }

    public static void Write(string value, float x, float y, Color color, float scale)
    {
        scale *= Size;
        if (!Load())
        {
            ActiveFont.Draw(value, new(x, y), Vector2.Zero, new Vector2(scale), color);
            return;
        }
        var batch = Draw.SpriteBatch;
        foreach (Rune rune in value.EnumerateRunes())
        {
            Glyph glyph = Resolve(rune);
            if (glyph.Source.Width > 0 && glyph.Source.Height > 0)
            {
                if (!Pages.TryGetValue(glyph.Page, out Texture2D? page) || page.IsDisposed || page.GraphicsDevice != batch.GraphicsDevice)
                {
                    page?.Dispose();
                    using var stream = Resource($"font-{loadedWeight}-{glyph.Page}.png")!;
                    Pages[glyph.Page] = page = LoadMask(batch.GraphicsDevice, stream);
                }
                batch.Draw(page, new Vector2(x + glyph.X * scale, y + glyph.Y * scale), glyph.Source,
                    color, 0, Vector2.Zero, scale, SpriteEffects.None, 0);
            }
            x += glyph.Advance * scale;
        }
    }

    public static void Dispose()
    {
        foreach (Texture2D page in Pages.Values) page.Dispose();
        Pages.Clear();
    }
}
