using System.Buffers.Binary;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Monocle;

namespace Celeste.Mod.LiveMapEditor;

internal static class UiBackground
{
    private const int MaxSide = 4096, MaxBytes = 24 * 1024 * 1024;
    private static Texture2D? image;
    private static string? attempted;
    public static string? Error { get; private set; }

    public static void Invalidate()
    {
        attempted = null;
        image?.Dispose();
        image = null;
        Error = null;
    }

    public static void Paint(Rectangle area, Rectangle panel, Rectangle frame, float scale, int radius, float visibility)
    {
        if (EditorTheme.Settings is not { CanvasTheme: true, BackgroundEnabled: true } settings)
        {
            if (attempted != null) Invalidate();
            return;
        }
        if (area.Width <= 0 || area.Height <= 0 || frame.Width <= 0 || frame.Height <= 0 || scale <= 0) return;
        var batch = Draw.SpriteBatch;
        if (attempted != settings.BackgroundPath || image?.IsDisposed == true ||
            (image != null && image.GraphicsDevice != batch.GraphicsDevice))
            Open(settings.BackgroundPath, batch.GraphicsDevice);
        if (image is not { } texture || settings.BackgroundOpacity <= 0) return;

        // Crop in frame coordinates so all panels sample the same image.
        float sx = (float)frame.Width / texture.Width, sy = (float)frame.Height / texture.Height;
        float fit = settings.BackgroundFit switch { 1 => Math.Min(sx, sy), 2 => 1, _ => Math.Max(sx, sy) };
        int align = Math.Clamp(settings.BackgroundAlignment, 0, 8);
        Vector2 size = new(texture.Width * fit, texture.Height * fit);
        Vector2 origin = frame.Location.ToVector2() + (new Vector2(frame.Width, frame.Height) - size) * new Vector2(align % 3 / 2f, align / 3 / 2f);
        float opacity = EditorTheme.Fraction(settings.BackgroundOpacity) * visibility;
        float brightness = 1 - Math.Clamp(settings.BackgroundDim, 0, 95) / 100f;
        Color tint = new(new Vector4(brightness * opacity, brightness * opacity, brightness * opacity, opacity));
        Vector2 panelOrigin = panel.Location.ToVector2();
        Slice(new(area.X, area.Y + radius, area.Width, area.Height - 2 * radius));
        for (int row = 0; row < radius; row++)
        {
            float distance = radius - row;
            int inset = Math.Clamp((int)MathF.Ceiling(radius - MathF.Sqrt(radius * radius - distance * distance)), 0, radius);
            Slice(new(area.X + inset, area.Y + row, area.Width - 2 * inset, 1));
            Slice(new(area.X + inset, area.Bottom - row - 1, area.Width - 2 * inset, 1));
        }

        void Slice(Rectangle part)
        {
            if (part.Width <= 0 || part.Height <= 0) return;
            Vector2 position = panelOrigin + part.Location.ToVector2() * scale;
            Vector2 lower = Vector2.Max(position, origin);
            Vector2 upper = Vector2.Min(position + new Vector2(part.Width, part.Height) * scale, origin + size);
            if (upper.X <= lower.X || upper.Y <= lower.Y) return;
            Vector2 texel = (lower - origin) / fit, extent = (upper - origin) / fit;
            int x = Math.Clamp((int)MathF.Round(texel.X), 0, texture.Width - 1);
            int y = Math.Clamp((int)MathF.Round(texel.Y), 0, texture.Height - 1);
            var source = new Rectangle(x, y,
                Math.Clamp((int)MathF.Round(extent.X), x + 1, texture.Width) - x,
                Math.Clamp((int)MathF.Round(extent.Y), y + 1, texture.Height) - y);
            batch.Draw(texture, (lower - panelOrigin) / scale, source, tint, 0, Vector2.Zero,
                (upper - lower) / new Vector2(source.Width * scale, source.Height * scale), SpriteEffects.None, 0);
        }
    }

    private static void Open(string path, GraphicsDevice graphics)
    {
        Invalidate();
        attempted = path;
        if (string.IsNullOrWhiteSpace(path)) return;
        try
        {
            using var file = File.OpenRead(Path.GetFullPath(path.Trim().Trim('"')));
            if (file.Length is < 24 or > MaxBytes) throw new InvalidDataException("Image must be at most 24 MB.");
            Point size = ReadDimensions(file);
            if (size.X is <= 0 or > MaxSide || size.Y is <= 0 or > MaxSide)
                throw new InvalidDataException("Use a PNG or JPEG up to 4096 × 4096.");
            file.Position = 0;
            Texture2D.TextureDataFromStreamEXT(file, out int width, out int height, out byte[] pixels);
            if (width != size.X || height != size.Y || pixels.Length != width * height * 4)
                throw new InvalidDataException("Could not decode background image.");
            for (int i = 0; i < pixels.Length; i += 4)
            {
                int alpha = pixels[i + 3];
                if (alpha == 255) continue;
                pixels[i] = (byte)((pixels[i] * alpha + 127) / 255);
                pixels[i + 1] = (byte)((pixels[i + 1] * alpha + 127) / 255);
                pixels[i + 2] = (byte)((pixels[i + 2] * alpha + 127) / 255);
            }
            image = new Texture2D(graphics, width, height);
            image.SetData(pixels);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or
            NotSupportedException or InvalidOperationException || error.GetType() == typeof(Exception))
        {
            image?.Dispose();
            image = null;
            Error = error.Message;
        }
    }

    private static Point ReadDimensions(Stream file)
    {
        Span<byte> header = stackalloc byte[24];
        file.ReadExactly(header);
        if (header[..8].SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }))
            return new(BinaryPrimitives.ReadInt32BigEndian(header[16..]), BinaryPrimitives.ReadInt32BigEndian(header[20..]));
        if (header[0] != 0xff || header[1] != 0xd8) return Point.Zero;
        file.Position = 2;
        while (file.Position < file.Length - 4 && file.ReadByte() == 0xff)
        {
            int marker = file.ReadByte();
            while (marker == 0xff) marker = file.ReadByte();
            if (marker is -1 or 0xDA or 0xD9) break;
            file.ReadExactly(header[..2]);
            int length = BinaryPrimitives.ReadUInt16BigEndian(header);
            if (length < 2 || file.Position + length - 2 > file.Length) break;
            if (marker is 0xC0 or 0xC1 or 0xC2 or 0xC3 or 0xC5 or 0xC6 or 0xC7 or 0xC9 or 0xCA or 0xCB or 0xCD or 0xCE or 0xCF)
            {
                if (length < 7) break;
                file.ReadExactly(header[..5]);
                return new(BinaryPrimitives.ReadUInt16BigEndian(header[3..]), BinaryPrimitives.ReadUInt16BigEndian(header[1..]));
            }
            file.Position += length - 2;
        }
        return Point.Zero;
    }
}
