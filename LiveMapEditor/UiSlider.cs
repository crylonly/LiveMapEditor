using Microsoft.Xna.Framework;
using Monocle;

namespace Celeste.Mod.LiveMapEditor;

internal sealed partial class EditorOverlay
{
    private void DrawSlider(Rectangle track, int value, int min, int max)
    {
        HoverControl(track);
        float ratio = (float)(Math.Clamp(value, min, max) - min) / (max - min);
        int position = track.X + (int)MathF.Round(track.Width * ratio);
        EditorTheme.Surface(new(track.X, track.Center.Y - 2, track.Width, 4), EditorTheme.Border * chromeOpacity);
        EditorTheme.Surface(new(track.X, track.Center.Y - 2, position - track.X, 4), Accent * chromeOpacity);
        EditorTheme.Surface(new(position - 3, track.Center.Y - 4, 7, 8), EditorTheme.Text * chromeOpacity);
    }

    private static int SliderValue(Rectangle track, int x, int min, int max) =>
        (int)MathF.Round(MathHelper.Lerp(min, max, Math.Clamp((x - track.X) / (float)Math.Max(1, track.Width), 0, 1)));

    private void ToggleValue(Rectangle box, bool enabled, string identity)
    {
        HoverControl(box);
        Rectangle bar = new(box.Right - 28, box.Center.Y - 5, 25, 11);
        float position = StepControl(box, "toggle-knob", new(enabled ? 1 : 0, 0, 0, 0), .14f, identity).X;
        Color surface = ControlColor(box, "toggle-fill", enabled ? EditorTheme.Selected : Control, .14f, identity);
        EditorTheme.Surface(bar, surface * chromeOpacity, 5);
        EditorTheme.Surface(new(bar.X + 2 + (int)MathF.Round(position * 13), bar.Y + 2, 7, 7),
            Color.Lerp(Muted, Accent, position) * chromeOpacity, 4);
    }
}
