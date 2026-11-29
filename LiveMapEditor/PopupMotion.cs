using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Monocle;

namespace Celeste.Mod.LiveMapEditor;

internal sealed partial class EditorOverlay
{
    private enum WindowMotion { None, Recovery, Gizmo, Overlap, Environment, Layers, Inspector, Palette, Variables, Settings, Library, Overflow, Save }
    private sealed class WindowLayer
    {
        public UiTrack Track;
        public float Reveal;
        public RenderTarget2D? Texture;
        public Rectangle Bounds;
        public void Dispose() { Texture?.Dispose(); Texture = null; }
    }

    private readonly Dictionary<WindowMotion, WindowLayer> windowLayers = [];
    private readonly WindowLayer leftSurface = new(), rightSurface = new(), shelfSurface = new(),
        topSurface = new(), bottomSurface = new(), chapterSurface = new(), materialPageSurface = new();
    private IEnumerable<WindowLayer> TransientSurfaces =>
        [leftSurface, rightSurface, shelfSurface, topSurface, bottomSurface, chapterSurface, materialPageSurface];
    private WindowMotion windowMotion;
    private UiTrack wheelTrack;
    private bool wheelWasOpen;
    private float wheelReveal;
    private Vector2? closingWheelWorld;
    private Point closingWheelAnchor;
    private WindowMotion ActiveWindow(DecalEditor decals) => SavePopupOpen ? WindowMotion.Save : settingsOpen ? WindowMotion.Settings :
        toolbarOverflow.Length != 0 ? WindowMotion.Overflow : Recovery?.Open == true ? WindowMotion.Recovery :
        gizmoField != null ? WindowMotion.Gizmo : context == DecalContext.Overlap ? WindowMotion.Overlap :
        ContextOpen ? WindowMotion.None : Environment.Open ? WindowMotion.Environment : layerPanel ? WindowMotion.Layers :
        LibraryOpen ? WindowMotion.Library : choices != null || multiline != null ? WindowMotion.Inspector :
        Palette(decals).PaletteOpen ? WindowMotion.Palette : WindowMotion.None;

    private float Reveal(WindowMotion kind) => windowLayers.TryGetValue(kind, out var layer) ? layer.Reveal : 0;
    private float runtimeReveal => Reveal(WindowMotion.Variables);
    private float librarySlide => Reveal(WindowMotion.Library);

    public void AnimatePopup(DecalEditor decals, EditorInput input)
    {
        WindowMotion next = ActiveWindow(decals);
        bool wheel = context == DecalContext.Radial;
        bool wasWheel = wheelWasOpen;
        wheelWasOpen = wheel;
        if (next != windowMotion || !input.LeftHeld) capturedScroll = null;
        if (next != windowMotion || wasWheel && !wheel ||
            !RuntimeOpen && runtimeReveal == 1) ClearTooltip();
        windowMotion = next;
        AdvanceWindow(next);
        if (RuntimeOpen) AdvanceWindow(WindowMotion.Variables);
        foreach (var (kind, layer) in windowLayers)
        {
            if (kind == next || kind == WindowMotion.Variables && RuntimeOpen) continue;
            layer.Reveal = Step(ref layer.Track, 0, .15f);
            if (layer.Reveal <= 0) layer.Dispose();
        }
        if (wheel) { closingWheelWorld = radialWorld; closingWheelAnchor = contextAnchor; }
        wheelReveal = Step(ref wheelTrack, wheel ? 1 : 0, wheel ? .18f : .15f, initial: 0);
        if (wheelReveal <= 0) closingWheelWorld = null;

        void AdvanceWindow(WindowMotion kind)
        {
            if (kind == WindowMotion.None) return;
            if (!windowLayers.TryGetValue(kind, out var layer))
                windowLayers.Add(kind, layer = new());
            layer.Reveal = Step(ref layer.Track, 1, .20f, initial: 0);
        }
    }

    private void ClearTooltip()
    {
        tooltip = tooltipTarget = visibleTooltip = null;
        tooltipMotion = default;
    }

    private static Point WindowOffset(EditorLayout layout, WindowMotion kind, float reveal)
    {
        float remaining = layout.UiScale * (1 - reveal);
        return kind == WindowMotion.Library ? new(-(int)MathF.Round(45 * remaining), 0) :
            new(0, (int)MathF.Round((kind == WindowMotion.Settings ? 10 : 6) * remaining));
    }

    private Vector2 WindowInput(EditorLayout layout, WindowMotion kind, Vector2 pixel) =>
        kind == WindowMotion.None ? pixel : pixel - WindowOffset(layout, kind, Reveal(kind)).ToVector2();

    private static Rectangle PhysicalBounds(EditorLayout layout, Rectangle box)
    {
        int Edge(int units) => (int)MathF.Round(units * layout.UiScale);
        return new(layout.Frame.X + Edge(box.X), layout.Frame.Y + Edge(box.Y),
            Edge(box.Right) - Edge(box.X), Edge(box.Bottom) - Edge(box.Y));
    }

    private Rectangle WindowBounds(EditorLayout layout, DecalEditor decals, WindowMotion window) => window switch
    {
        WindowMotion.Recovery => RecoveryBox(layout.Frame.Width / layout.UiScale, layout.Frame.Height / layout.UiScale),
        WindowMotion.Save => SaveBox(layout),
        WindowMotion.Gizmo => GizmoBox(layout),
        WindowMotion.Overlap => new(contextAnchor.X - 114, contextAnchor.Y - 57, 228, 124),
        WindowMotion.Environment => EnvironmentBox(layout),
        WindowMotion.Layers => LayerBox(layout.Frame.Width / layout.UiScale),
        WindowMotion.Inspector => StylePopup(layout),
        WindowMotion.Palette => ActivePaletteFrame(layout, decals),
        WindowMotion.Variables => RuntimeFrame(layout),
        WindowMotion.Settings => SettingsFrame(layout),
        WindowMotion.Library => LibraryBounds(layout).Frame,
        _ => OverflowFrame(layout.Frame.Width / layout.UiScale)
    };

    // Capture the complete surface before translating it. The closing frame stays
    // available after its input, temporary selections and document bindings are released.
    private Rectangle? captureBounds;
    private Point captureShift;

    private void DrawWindow(GraphicsDevice graphics, EditorLayout layout, WindowMotion kind, bool open,
        Rectangle bounds, Action? draw)
    {
        if (!windowLayers.TryGetValue(kind, out var layer) || layer.Reveal <= 0) return;
        Point shift = WindowOffset(layout, kind, layer.Reveal);
        if (open && draw != null && !CaptureUi(graphics, layout, layer, PhysicalBounds(layout, bounds), shift, draw)) return;
        PaintUi(graphics, layout, layer, shift, layer.Reveal);
    }

    private bool CaptureUi(GraphicsDevice graphics, EditorLayout layout, WindowLayer layer, Rectangle bounds, Point shift, Action draw)
    {
        var targets = graphics.GetRenderTargets();
        if (MotionDuration(.2f) <= 0 || targets.Length != 0 && captureBounds == null)
        {
            draw();
            return false;
        }
        var region = bounds;
        if (region.IsEmpty || region.Width <= 0 || region.Height <= 0) return false;
        if (layer.Texture is not { IsDisposed: false } texture || texture.GraphicsDevice != graphics ||
            texture.Width < region.Width || texture.Height < region.Height ||
            texture.Width - region.Width >= 128 || texture.Height - region.Height >= 128)
        {
            layer.Dispose();
            int width = (region.Width + 31) / 32 * 32, height = (region.Height + 31) / 32 * 32;
            layer.Texture = new RenderTarget2D(graphics, width, height, false,
                SurfaceFormat.Color, DepthFormat.None, 0, RenderTargetUsage.PreserveContents);
        }
        layer.Bounds = region;
        var viewport = graphics.Viewport;
        var scissor = graphics.ScissorRectangle;
        var presentation = graphics.PresentationParameters;
        var usage = presentation.RenderTargetUsage;
        var parentBounds = captureBounds;
        var parentShift = captureShift;
        graphics.SetRenderTarget(layer.Texture);
        try
        {
            graphics.Clear(Color.Transparent);
            captureBounds = region;
            captureShift = parentShift + shift;
            draw();
        }
        finally
        {
            captureBounds = parentBounds;
            captureShift = parentShift;
            presentation.RenderTargetUsage = RenderTargetUsage.PreserveContents;
            try { graphics.SetRenderTargets(targets); }
            finally { presentation.RenderTargetUsage = usage; }
            graphics.Viewport = viewport;
            graphics.ScissorRectangle = scissor;
        }
        return true;
    }

    private void TransientUi(GraphicsDevice graphics, EditorLayout layout, WindowLayer layer, Rectangle bounds,
        float opacity, Action draw, Point shift = default)
    {
        if (opacity >= 1 || bounds.IsEmpty) { layer.Dispose(); draw(); return; }
        if (opacity <= 0) { layer.Dispose(); return; }
        if (CaptureUi(graphics, layout, layer, bounds, shift, draw))
            PaintUi(graphics, layout, layer, shift, opacity, shift == Point.Zero ? null : bounds);
    }

    private void PaintUi(GraphicsDevice graphics, EditorLayout layout, WindowLayer layer, Point shift, float opacity,
        Rectangle? clip = null)
    {
        if (layer.Texture is not { IsDisposed: false } image) return;
        Rectangle target = layer.Bounds;
        target.Offset(shift);
        var source = new Rectangle(0, 0, target.Width, target.Height);
        if (clip is { } bounds)
        {
            Rectangle intersection = Rectangle.Intersect(target, bounds);
            if (intersection.IsEmpty) return;
            source = new(intersection.X - target.X, intersection.Y - target.Y, intersection.Width, intersection.Height);
            target = intersection;
        }
        Rectangle viewport = captureBounds is { } parent ? new Rectangle(0, 0, parent.Width, parent.Height) : layout.Frame;
        target.Offset(Point.Zero - (captureBounds ?? layout.Frame).Location);
        graphics.Viewport = new Viewport(viewport);
        Begin(Matrix.Identity, SamplerState.PointClamp);
        try { Draw.SpriteBatch.Draw(image, target, source, Color.White * opacity); }
        finally { Draw.SpriteBatch.End(); }
    }

    private void RuntimeAt(GraphicsDevice graphics, EditorLayout layout, DecalEditor decals) =>
        DrawWindow(graphics, layout, WindowMotion.Variables, RuntimeOpen, RuntimeFrame(layout),
            () => PanelAt(graphics, layout, layout.Frame, _ => RenderRuntime(layout, decals)));
}
