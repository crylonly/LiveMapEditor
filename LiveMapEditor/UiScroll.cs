using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Monocle;

namespace Celeste.Mod.LiveMapEditor;

internal sealed partial class EditorOverlay
{
    private sealed class ScrollState
    {
        public int Target;
        public int Stride;
        public UiTrack Position, Visibility;
        public float Grab;
        public int? DragOffset;
    }

    private const int ScrollGutter = 8;
    public void ReleaseScrollPointer() => capturedScroll = null;
    private void ResetScroll(string key) => scrollStates.Remove(key);
    private readonly Dictionary<string, ScrollState> scrollStates = [];
    private string? capturedScroll;
    private Matrix panelTransform;
    private SamplerState? panelSampler;
    private RasterizerState? scrollRasterizer;

    private readonly record struct ScrollView(Rectangle Area, int Maximum, int Stride, int Offset, bool Horizontal)
    {
        public int First => Offset / Stride;
        public int Remainder => Offset % Stride;
        public int Visible => ((Horizontal ? Area.Width : Area.Height) + Remainder + Stride - 1) / Stride;
        public Rectangle Track => Horizontal
            ? new(Area.X, Area.Bottom - ScrollGutter, Area.Width, ScrollGutter)
            : new(Area.Right - ScrollGutter, Area.Y, ScrollGutter, Area.Height);
        public Rectangle Content => Horizontal
            ? new(Area.X, Area.Y, Area.Width, Area.Height - ScrollGutter)
            : new(Area.X, Area.Y, Area.Width - ScrollGutter, Area.Height);
        public Rectangle Move(Rectangle row) { row.Offset(Horizontal ? -Remainder : 0, Horizontal ? 0 : -Remainder); return row; }
        public int Axis(Point point) => Horizontal ? point.X : point.Y;
        public int TrackStart => Axis(Track.Location);
        private int Length => Horizontal ? Track.Width : Track.Height;
        public int ThumbLength => Math.Clamp((int)MathF.Round(Length * (float)Length / Math.Max(1, Length + Maximum * Stride)),
            Math.Min(14, Length), Length);
        public int Travel => Length - ThumbLength;
        public Rectangle Thumb
        {
            get
            {
                int at = Maximum > 0 ? (int)MathF.Round(Travel * Offset / (float)(Maximum * Stride)) : 0;
                return Horizontal ? new(Track.X + at, Track.Y + 2, ThumbLength, 4)
                    : new(Track.X + 2, Track.Y + at, 4, ThumbLength);
            }
        }
    }

    private ScrollView RowScroll(string key, Rectangle first, int stride, int capacity, int total, int target) =>
        ReadScroll(key, new(first.X, first.Y, first.Width, Math.Max(0, capacity) * stride), total - capacity, stride, target);

    private static Rectangle ScrollRow(ScrollView view, Rectangle row)
    {
        row.Width = view.Content.Width;
        return view.Move(row);
    }

    private ScrollView ReadScroll(string key, Rectangle area, int maximum, int stride, int target, bool horizontal = false)
    {
        maximum = Math.Max(0, maximum);
        target = Math.Clamp(target, 0, maximum);
        if (!scrollStates.TryGetValue(key, out var state))
            scrollStates.Add(key, state = new ScrollState { Stride = stride, Target = target });
        if (state.Target != target || state.Stride != stride)
        {
            state.Position = default;
            state.DragOffset = null;
            state.Target = target;
            state.Stride = stride;
        }
        int offset = state.DragOffset ?? (int)MathF.Round(Step(ref state.Position, target * stride, .18f));
        return new(area, maximum, stride, Math.Clamp(offset, 0, maximum * stride), horizontal);
    }

    private bool InputScroll(string key, ScrollView view, Point point, EditorInput input, int target, out int next, int wheel = 3)
    {
        var state = scrollStates[key];
        next = target;
        if (view.Maximum <= 0 || view.Area.Width <= 0 || view.Area.Height <= 0 || !input.Focused)
        {
            if (capturedScroll == key) capturedScroll = null;
            return false;
        }
        bool dragging = capturedScroll == key;
        if (dragging && !input.LeftHeld)
        {
            capturedScroll = null;
            return true;
        }
        bool press = input.LeftPressed && view.Track.Contains(point);
        if (dragging || press)
        {
            int position = view.Axis(point);
            if (press)
            {
                state.Grab = position >= view.Axis(view.Thumb.Location) && position < view.Axis(view.Thumb.Location) + view.ThumbLength ? position - view.Axis(view.Thumb.Location) : view.ThumbLength / 2f;
                capturedScroll = key;
            }
            float fraction = Math.Clamp((position - view.TrackStart - state.Grab) / Math.Max(1, view.Travel), 0, 1);
            int pixel = (int)MathF.Round(fraction * view.Maximum * view.Stride);
            state.Target = next = (int)MathF.Round(pixel / (float)view.Stride);
            // Pointer drags operate in pixels, while the model retains its row anchor.
            state.DragOffset = pixel;
            return true;
        }
        if (input.WheelSteps == 0 || !view.Area.Contains(point)) return false;
        int amount = Math.Max(1, (int)MathF.Round(MathF.Abs(input.WheelSteps) * wheel)) * Math.Sign(input.WheelSteps);
        state.Target = next = Math.Clamp(state.Target - amount, 0, view.Maximum);
        if (state.DragOffset.HasValue) { state.Position = default; state.DragOffset = null; }
        Step(ref state.Position, next * view.Stride, .18f, initial: view.Offset);
        return true;
    }

    private void DrawScroll(string key, ScrollView view)
    {
        var state = scrollStates[key];
        float opacity = Step(ref state.Visibility, view.Maximum > 0 && view.Area.Width > 0 && view.Area.Height > 0 ? 1 : 0,
            .15f, initial: 0);
        if (opacity <= 0 || view.Area.Width <= 0 || view.Area.Height <= 0) return;
        if (view.Maximum > 0) HoverControl(view.Track);
        EditorTheme.Surface(view.Track, EditorTheme.Canvas * (.55f * opacity));
        EditorTheme.Surface(view.Thumb, (capturedScroll == key || PointOver(view.Track) ? Accent : EditorTheme.Muted) * (.60f * opacity));
    }

    private void ClipUi(Rectangle content, Action draw)
    {
        var graphics = Draw.SpriteBatch.GraphicsDevice;
        Rectangle oldHover = hoverClip;
        Rectangle physical = PhysicalBounds(new EditorLayout { Frame = hoverPanel, UiScale = hoverScale }, content);
        hoverClip = Rectangle.Intersect(hoverClip, physical);
        physical.Offset(-captureShift.X, -captureShift.Y);
        if (captureBounds is { } capture) physical.Offset(-capture.X, -capture.Y);
        Rectangle clipped = Rectangle.Intersect(graphics.Viewport.Bounds, physical);
        if (clipped.Width <= 0 || clipped.Height <= 0) { hoverClip = oldHover; return; }
        var previous = graphics.ScissorRectangle;
        Draw.SpriteBatch.End();
        graphics.ScissorRectangle = clipped;
        scrollRasterizer ??= new RasterizerState { ScissorTestEnable = true, CullMode = CullMode.None };
        Begin(panelTransform, panelSampler, scrollRasterizer);
        try { draw(); }
        finally
        {
            Draw.SpriteBatch.End();
            graphics.ScissorRectangle = previous;
            hoverClip = oldHover;
            Begin(panelTransform, panelSampler);
        }
    }
}
