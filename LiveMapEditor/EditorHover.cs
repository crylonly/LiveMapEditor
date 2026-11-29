using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Monocle;

namespace Celeste.Mod.LiveMapEditor;

internal sealed partial class EditorOverlay
{
    private readonly record struct HoverRegion(Rectangle Bounds, Rectangle Clip);
    private const int HaloCenter = 32;
    private Rectangle hoverPanel, hoverClip;
    private Vector2 hoverMouse;
    private float hoverScale, hoverDelta, cursorLight;
    private bool collectHover;
    private HoverRegion? hoveredControl;
    private Texture2D? hoverTexture;

    private void HoverControl(Rectangle control)
    {
        if (!collectHover || !EditorLayout.Contains(hoverClip, hoverMouse)) return;
        Vector2 local = (hoverMouse - hoverPanel.Location.ToVector2()) / hoverScale;
        if (!EditorLayout.Contains(control, local)) return;
        int left = hoverPanel.X + (int)MathF.Round(control.Left * hoverScale);
        int top = hoverPanel.Y + (int)MathF.Round(control.Top * hoverScale);
        int right = hoverPanel.X + (int)MathF.Round(control.Right * hoverScale);
        int bottom = hoverPanel.Y + (int)MathF.Round(control.Bottom * hoverScale);
        if (right > left && bottom > top) hoveredControl = new(new Rectangle(left, top, right - left, bottom - top), hoverClip);
    }

    private void DrawHoverLights(GraphicsDevice graphics, EditorLayout layout, bool cursorVisible, bool worldAction)
    {
        bool active = cursorVisible && (worldAction || hoveredControl.HasValue);
        cursorLight = preferences?.UiAnimations == false ? (active ? 1 : 0) :
            Calc.Approach(cursorLight, active ? 1 : 0, hoverDelta / MotionDuration(active ? .12f : .19f));
        if (!cursorVisible || cursorLight <= 0) return;

        if (hoverTexture == null || hoverTexture.IsDisposed)
        {
            int size = HaloCenter * 2 + 1;
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float radius = Vector2.Distance(new Vector2(x, y), new Vector2(HaloCenter)) / HaloCenter;
                    float fade = Math.Max(0, 1 - radius);
                    pixels[y * size + x] = Color.White * (fade * fade * (3 - 2 * fade));
                }
            hoverTexture = new Texture2D(graphics, size, size, false, SurfaceFormat.Color);
            hoverTexture.SetData(pixels);
        }

        if (cursorLight <= 0) return;

        graphics.Viewport = new Viewport(layout.Frame);
        int reach = Math.Max(4, (int)MathF.Round(15 * layout.UiScale));
        Point cursor = new((int)hoverMouse.X - layout.Frame.X, (int)hoverMouse.Y - layout.Frame.Y);
        Begin(Matrix.Identity);
        Draw.SpriteBatch.Draw(hoverTexture, new Rectangle(cursor.X - reach, cursor.Y - reach, reach * 2 + 1, reach * 2 + 1),
            Accent * ((worldAction ? .34f : .10f) * cursorLight));
        Draw.SpriteBatch.End();
    }

}
