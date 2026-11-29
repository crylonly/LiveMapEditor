using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Monocle;

namespace Celeste.Mod.LiveMapEditor;

internal sealed partial class EditorOverlay
{
    private const float InnerRing = .79f;
    private static readonly Vector2 WhiteVertex = new(-.34f, -.5889f);
    private static readonly Vector2 HueVertex = new(.68f, 0);
    private static readonly Vector2 BlackVertex = new(-.34f, .5889f);

    private static Vector2 WheelCenter(Rectangle board) => board.Location.ToVector2() +
        new Vector2((board.Width - 1) / 2f, (board.Height - 1) / 2f);

    private static float WheelRadius(Rectangle board) => Math.Max(1, (Math.Min(board.Width, board.Height) - 1) / 2f);
    private static Vector2 WheelPoint(Rectangle board, Vector2 pixel) =>
        (new Vector2(MathF.Floor(pixel.X), MathF.Floor(pixel.Y)) - WheelCenter(board)) / WheelRadius(board);

    private static float WheelHue(Vector2 point) =>
        (MathF.Atan2(point.Y, point.X) / MathHelper.TwoPi + 1) % 1;

    private static bool WheelRing(Rectangle board, Vector2 pixel)
    {
        float radius = WheelPoint(board, pixel).Length();
        return radius >= InnerRing && radius <= 1;
    }

    private readonly record struct PaletteTriangle(Vector2 White, Vector2 Hue, Vector2 Black)
    {
        public static PaletteTriangle From(Rectangle board)
        {
            Vector2 center = WheelCenter(board);
            float radius = WheelRadius(board);
            Vector2 Snap(Vector2 vertex)
            {
                Vector2 pixel = center + vertex * radius;
                return new(MathF.Round(pixel.X), MathF.Round(pixel.Y));
            }
            return new(Snap(WhiteVertex), Snap(HueVertex), Snap(BlackVertex));
        }

        public bool Sample(Vector2 point, out Vector2 saturationAndDark)
        {
            Vector2 edge = Hue - White, side = Black - White, offset = point - White;
            float determinant = Cross(edge, side);
            if (MathF.Abs(determinant) < .00001f) { saturationAndDark = default; return false; }
            float hue = Cross(offset, side) / determinant;
            float black = Cross(edge, offset) / determinant;
            float white = 1 - hue - black;
            float value = Math.Clamp(1 - black, 0, 1);
            saturationAndDark = new(value <= .00001f ? 0 : Math.Clamp(hue / value, 0, 1), 1 - value);
            return hue >= -.00001f && white >= -.00001f && black >= -.00001f;
        }

        private static float Cross(Vector2 a, Vector2 b) => a.X * b.Y - a.Y * b.X;

        public Vector2 Closest(Vector2 point)
        {
            Vector2 a = ProjectSegment(point, White, Hue);
            Vector2 b = ProjectSegment(point, Hue, Black);
            Vector2 c = ProjectSegment(point, Black, White);
            if (Vector2.DistanceSquared(point, b) < Vector2.DistanceSquared(point, a)) a = b;
            if (Vector2.DistanceSquared(point, c) < Vector2.DistanceSquared(point, a)) a = c;
            return a;
        }

        private static Vector2 ProjectSegment(Vector2 point, Vector2 a, Vector2 b)
        {
            Vector2 edge = b - a;
            return a + edge * Math.Clamp(Vector2.Dot(point - a, edge) / Math.Max(1, edge.LengthSquared()), 0, 1);
        }

        public Vector2 At(float saturation, float value) => Vector2.Lerp(Black, Vector2.Lerp(White, Hue, saturation), value);
    }

    private static bool WheelTriangle(Rectangle board, Vector2 pixel, out Vector2 sample)
    {
        var triangle = PaletteTriangle.From(board);
        Vector2 point = new(MathF.Floor(pixel.X), MathF.Floor(pixel.Y));
        if (triangle.Sample(point, out sample)) return true;
        triangle.Sample(triangle.Closest(point), out sample);
        return false;
    }

    private void RenderSvBoard(GraphicsDevice graphics, EditorLayout layout, Rectangle board, IEditorPalette palette)
    {
        if (board.Width < 2 || board.Height < 2) return;
        Vector3 hue = DecalEditor.HueRgb(palette.Hue);
        bool resize = svTexture == null || svTexture.IsDisposed ||
            svTexture.Width != board.Width || svTexture.Height != board.Height;
        if (resize)
        {
            svTexture?.Dispose();
            svTexture = new Texture2D(graphics, board.Width, board.Height);
            svPixels = new Color[board.Width * board.Height];
        }
        Rectangle local = new(0, 0, board.Width, board.Height);
        Vector2 center = WheelCenter(local);
        float radius = WheelRadius(local);
        var triangle = PaletteTriangle.From(local);
        if (resize || hue != svHue)
        {
            for (int y = 0; y < board.Height; y++)
            for (int x = 0; x < board.Width; x++)
            {
                Vector2 point = (new Vector2(x, y) - center) / radius;
                float length = point.Length();
                Color color = length >= InnerRing && length <= 1
                    ? DecalEditor.FromHsv(WheelHue(point), 1, 1)
                    : triangle.Sample(new Vector2(x, y), out var sv) ? DecalEditor.FromHsv(hue, sv.X, 1 - sv.Y) : Color.Transparent;
                svPixels[y * board.Width + x] = color;
            }
            svTexture!.SetData(svPixels);
            svHue = hue;
        }

        board.Offset(-layout.Frame.X, -layout.Frame.Y);
        center += board.Location.ToVector2();
        Rectangle clip = captureBounds ?? layout.Frame;
        if (clip.Width <= 0 || clip.Height <= 0) return;
        graphics.Viewport = new Viewport(captureBounds.HasValue ? new Rectangle(0, 0, clip.Width, clip.Height) : clip);
        Draw.SpriteBatch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp,
            DepthStencilState.None, RasterizerState.CullNone, null,
            Matrix.CreateTranslation(layout.Frame.X - clip.X, layout.Frame.Y - clip.Y, 0));
        try
        {
            Draw.SpriteBatch.Draw(svTexture!, board, Color.White);
            float angle = palette.Hue * MathHelper.TwoPi;
            Marker(center + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * radius * .895f, layout.UiScale);
            Marker(board.Location.ToVector2() + triangle.At(palette.Saturation, palette.Brightness), layout.UiScale);
        }
        finally { Draw.SpriteBatch.End(); }
    }

    private static void Marker(Vector2 point, float scale)
    {
        int radius = Math.Max(2, (int)MathF.Round(2 * scale));
        var box = new Rectangle((int)MathF.Round(point.X) - radius, (int)MathF.Round(point.Y) - radius, radius * 2 + 1, radius * 2 + 1);
        Draw.HollowRect(box, Color.Black);
        box.Inflate(-1, -1);
        Draw.HollowRect(box, Color.White);
    }
}
