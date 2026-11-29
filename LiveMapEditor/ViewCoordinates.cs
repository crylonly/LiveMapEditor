using Microsoft.Xna.Framework;

namespace Celeste.Mod.LiveMapEditor;

internal readonly struct ViewCoordinates
{
    // The native 2D rasterizer snaps triangle positions to a subpixel
    // lattice before the top/left coverage test (D3D11 §3.2.4 and §3.4).
    private const float Subpixels = 256;
    public ViewCoordinates(Matrix worldToBuffer, Matrix bufferToScreen, Rectangle viewport, Rectangle source)
    {
        WorldToBuffer = worldToBuffer;
        BufferToWorld = Matrix.Invert(worldToBuffer);
        BufferToScreen = bufferToScreen;
        ScreenToBuffer = Matrix.Invert(bufferToScreen);
        Viewport = viewport;
        Source = source;
    }

    public Matrix WorldToScreen => WorldToBuffer * BufferToScreen;
    public Matrix WorldToBuffer { get; }
    public Matrix BufferToWorld { get; }
    public Matrix BufferToScreen { get; }
    public Matrix ScreenToBuffer { get; }
    public Rectangle Viewport { get; }
    public Rectangle Source { get; }
    public Rectangle Content
    {
        get
        {
            if (BufferToScreen.M12 != 0 || BufferToScreen.M21 != 0)
                return Viewport;
            Vector2 a = Vector2.Transform(Source.Location.ToVector2(), BufferToScreen);
            Vector2 b = Vector2.Transform(new Vector2(Source.Right, Source.Bottom), BufferToScreen);
            Vector2 min = NativeRasterEdge(Vector2.Min(a, b));
            Vector2 max = NativeRasterEdge(Vector2.Max(a, b));
            return Rectangle.Intersect(Viewport,
                new Rectangle((int)min.X, (int)min.Y, (int)(max.X - min.X), (int)(max.Y - min.Y)));
        }
    }

    public Vector2 BufferAt(Vector2 screen) => Vector2.Transform(screen, ScreenToBuffer);
    public Vector2 WorldAtBuffer(Vector2 buffer) => Vector2.Transform(buffer, BufferToWorld);
    public Vector2 WorldAtScreenPixel(Vector2 pixel) => WorldAtBuffer(BufferAt(pixel + new Vector2(.5f)));

    public bool TryPick(Vector2 screen, out Vector2 world)
    {
        // FNA mouse coordinates identify a back-buffer pixel. The blit samples
        // its center with PointClamp, then picks one native render-target texel.
        Vector2 center = screen + new Vector2(0.5f);
        Vector2 sample = BufferAt(center);
        Vector2 texel = BufferToScreen.M12 == 0 && BufferToScreen.M21 == 0
            ? new Vector2(
                TexelAt(center.X, sample.X, BufferToScreen.M11, BufferToScreen.M41),
                TexelAt(center.Y, sample.Y, BufferToScreen.M22, BufferToScreen.M42))
            : new Vector2(MathF.Floor(sample.X), MathF.Floor(sample.Y));
        Vector2 texelCenter = texel + new Vector2(0.5f);
        world = WorldAtBuffer(texelCenter);
        if (AxisAligned)
        {
            world.X = WorldInRasterizedTile(world.X, texelCenter.X, WorldToBuffer.M11, WorldToBuffer.M41);
            world.Y = WorldInRasterizedTile(world.Y, texelCenter.Y, WorldToBuffer.M22, WorldToBuffer.M42);
        }
        return EditorLayout.Contains(Viewport, screen) && EditorLayout.Contains(Source, texel);
    }

    public bool AxisAligned => WorldToBuffer.M12 == 0 && WorldToBuffer.M21 == 0
        && BufferToScreen.M12 == 0 && BufferToScreen.M21 == 0;

    public Vector2 GridVertex(Vector2 world)
    {
        Vector2 buffer = Vector2.Transform(world, WorldToBuffer);
        if (!AxisAligned)
            return Vector2.Transform(buffer, BufferToScreen);

        // A native texel is covered when its center lies inside the tile.
        // Project that texel boundary through the same point-sampled blit.
        return Vector2.Transform(NativeRasterEdge(buffer), BufferToScreen);
    }

    private static Vector2 NativeRasterEdge(Vector2 point) =>
        new(MathF.Ceiling(SnapRasterVertex(point.X) - 0.5f), MathF.Ceiling(SnapRasterVertex(point.Y) - 0.5f));

    private static float SnapRasterVertex(float coordinate) => MathF.Round(coordinate * Subpixels) / Subpixels;

    private static float WorldInRasterizedTile(float world, float texelCenter, float scale, float translation)
    {
        float size = MapInspection.TileSize;
        float edge = MathF.Round(world / size) * size;
        float bufferEdge = SnapRasterVertex(edge * scale + translation);
        return (texelCenter >= bufferEdge) == (scale > 0)
            ? MathF.Max(world, edge)
            : MathF.Min(world, MathF.BitDecrement(edge / size) * size);
    }

    private static float TexelAt(float pixelCenter, float approximateTexel, float scale, float translation)
    {
        // Compare in screen space so the inverse matrix cannot independently
        // round a sample across the boundary. A center on the boundary keeps
        // the preceding screen texel, including when presentation is mirrored.
        float edge = MathF.Round(approximateTexel);
        float screenEdge = edge * scale + translation;
        return (pixelCenter > screenEdge) == (scale > 0) ? edge : edge - 1;
    }
}

