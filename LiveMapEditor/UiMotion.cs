using Microsoft.Xna.Framework;

namespace Celeste.Mod.LiveMapEditor;

internal enum UiEase { Linear, In, Out, InOut }

internal struct UiTrack
{
    private Vector4 start, target;
    private double at;
    private float duration;
    private UiEase curve;
    private bool initialized;

    public Vector4 Read(double clock)
    {
        if (!initialized || duration <= 0) return target;
        var t = Math.Clamp((float)((clock - at) / duration), 0, 1);
        if (t >= 1) return target;
        float eased = curve switch
        {
            UiEase.In => t * t,
            UiEase.Out => 1 - (1 - t) * (1 - t),
            UiEase.InOut => t * t * (3 - 2 * t),
            _ => t
        };
        return Vector4.Lerp(start, target, eased);
    }

    public Vector4 To(Vector4 value, double clock, float seconds, UiEase easing, Vector4? initial = null)
    {
        if (!initialized || target != value)
        {
            start = initialized ? Read(clock) : initial ?? value;
            initialized = true;
            target = value;
            at = clock;
            duration = seconds;
            curve = easing;
        }
        if (seconds <= 0) duration = 0;
        return Read(clock);
    }
}

internal sealed partial class EditorOverlay
{
    private UiTrack workspaceMotion, tooltipMotion, toolbarMotion, categoryMotion;
    private double motionClock;
    private readonly record struct MotionKey(Point Panel, Rectangle Control, string Channel, string? Identity = null);
    private readonly Dictionary<MotionKey, (UiTrack Track, double Seen)> controlMotion = [];
    private readonly List<MotionKey> staleMotion = [];
    private double nextMotionCleanup;
    private float MotionDuration(float seconds) => preferences?.UiAnimations == false ? 0 :
        seconds / (Math.Clamp(preferences?.UiAnimationSpeed ?? 100, 25, 300) * .01f);

    private float Step(ref UiTrack track, float target, float seconds, UiEase ease = UiEase.Out, float? initial = null) =>
        track.To(new(target, 0, 0, 0), motionClock, MotionDuration(seconds), ease,
            initial is { } origin ? new Vector4(origin, 0, 0, 0) : null).X;

    private Vector4 StepControl(Rectangle rect, string channel, Vector4 goal, float seconds, string? identity = null,
        bool followsBinding = true)
    {
        var key = identity == null || !followsBinding
            ? new MotionKey(hoverPanel.Location, rect, channel, identity)
            : new MotionKey(Point.Zero, Rectangle.Empty, channel, identity);
        var entry = controlMotion.GetValueOrDefault(key);
        Vector4 value = entry.Track.To(goal, motionClock, MotionDuration(seconds), UiEase.Out);
        controlMotion[key] = (entry.Track, motionClock);
        return value;
    }

    private void AdvanceMotion(float seconds)
    {
        motionClock += seconds;
        if (motionClock < nextMotionCleanup) return;
        nextMotionCleanup = motionClock + 1;
        foreach (var entry in controlMotion)
            if (entry.Value.Seen + 2 < motionClock) staleMotion.Add(entry.Key);
        foreach (var key in staleMotion) controlMotion.Remove(key);
        staleMotion.Clear();
    }

    private Color ControlColor(Rectangle rect, string channel, Color target, float seconds, string? identity = null,
        bool followsBinding = true) =>
        new(StepControl(rect, channel, target.ToVector4(), seconds, identity, followsBinding));

    private float DrawControlSurface(Rectangle rect, bool active, bool enabled = true, bool input = false,
        string? identity = null, bool followsBinding = false, float reveal = 1)
    {
        bool over = enabled && PointOver(rect);
        bool pressed = over && chromeInput?.LeftHeld == true && !input;
        Color fill = ControlColor(rect, "control-surface", EditorTheme.ControlFill(over, active, pressed, input),
            .135f, identity, followsBinding);
        EditorTheme.Surface(rect, fill * (EditorTheme.ControlOpacity * chromeOpacity * reveal));
        if (input)
        {
            Color edge = ControlColor(rect, "input-focus", active ? Accent : Color.Transparent, .135f,
                identity, followsBinding);
            if (edge.A > 0 && rect.Width > 2)
                Monocle.Draw.Rect(rect.X + 1, rect.Bottom - 1, rect.Width - 2, 1,
                    edge * (EditorTheme.ControlOpacity * chromeOpacity));
            return 1;
        }
        return StepControl(rect, "control-scale", new(pressed ? .97f : 1f, 0, 0, 0), .135f,
            identity, followsBinding).X;
    }

    private static Vector2 ControlPosition(Rectangle rect, Vector2 point, float scale)
    {
        Vector2 center = new(rect.X + rect.Width * .5f, rect.Y + rect.Height * .5f);
        return center + (point - center) * scale;
    }
}
