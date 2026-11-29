using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Monocle;

namespace Celeste.Mod.LiveMapEditor;

internal sealed partial class EditorOverlay
{
    private static Rectangle PropertySwatch(Rectangle row) => new(row.Right - 19, row.Y + 1, 18, 16);
    private void DecalBrowser(float width, DecalEditor decals)
    {
        if (decals.Asset is not { } chosen)
            return;
        if (decals.Catalog.Thumbnail(chosen) is { } texture)
            DrawThumbnail(texture, new Rectangle(7, CategoryEnd + 8, (int)width - 14, 60));
        Text(Trim(chosen.Name, width - 14, 0.17f), 7, CategoryEnd + 73, Accent, 0.17f);
        string path = "decals/" + chosen.Path;
        for (int y = CategoryEnd + 86; path.Length > 0 && y < CategoryEnd + 110; y += 10)
        {
            int end = Fit(path, width - 14, 0.13f);
            Text(path[..end], 7, y, Muted, 0.13f);
            path = path[end..];
        }
    }

    public void RenderSaveWarning()
    {
        var graphics = Engine.Instance.GraphicsDevice;
        Viewport original = graphics.Viewport;
        graphics.Viewport = Engine.Viewport;
        float scale = Engine.Viewport.Height / 360f;
        Begin(Matrix.CreateScale(scale));
        try
        {
            Draw.Rect(8, 8, 277, 24, Panel);
            Text(L("Unsaved map edits. Reopen the map to export."), 14, 14, Accent, 0.17f);
        }
        finally
        {
            Draw.SpriteBatch.End();
            graphics.Viewport = original;
        }
    }

    private void FieldBox(Rectangle rect, string label, bool active) => NumberBox(rect, label, active, null, null);

    private void NumberBox(Rectangle rect, string label, bool active, double? ratio, string? hint, string? identity = null)
    {
        HoverControl(rect);
        DrawControlSurface(rect, active, input: true, identity: identity, followsBinding: identity != null);
        if (ratio is { } fraction && double.IsFinite(fraction))
        {
            float fill = StepControl(rect, "number-fill", new((float)Math.Clamp(fraction, 0, 1), 0, 0, 0), .08f, identity).X;
            if (fill > 0) EditorTheme.Surface(new(rect.X + 1, rect.Y + 1,
                (int)Math.Round((rect.Width - 2) * fill), rect.Height - 2),
                EditorTheme.Selected * (EditorTheme.ControlOpacity * chromeOpacity));
        }
        if (hint != null && PointOver(rect)) TooltipAt(rect, hint);
        Text(Trim(label, rect.Width - 8, EditorTheme.Body), rect.X + 4, rect.Y + 4, EditorTheme.Text * chromeOpacity, EditorTheme.Body);
    }

    private static int Fit(string text, float width, float scale)
    {
        return UiTypography.Fit(text, width, scale);
    }

    private static string Trim(string text, float width, float scale)
    {
        int length = Fit(text, width, scale);
        if (length == text.Length)
            return text;
        int shortened = Fit(text, width - UiTypography.Measure("…").X * scale, scale);
        return text[..shortened] + "…";
    }

    private void RenderWorldDecals(GraphicsDevice graphics, ViewCoordinates view, Vector2 mouse, DecalEditor decals, bool hidePreview, float scale)
    {
        Rectangle clip = view.Content;
        if (clip.Width <= 0 || clip.Height <= 0)
            return;
        graphics.Viewport = new Viewport(clip);
        Matrix local = Matrix.CreateTranslation(-clip.X, -clip.Y, 0);
        Begin(local);
        try
        {
            foreach (DecalEntry entry in decals.Selected)
            {
                if (!decals.Visual(entry, out DecalVisual visual))
                    continue;
                Vector2 PointAt(int corner) => Vector2.Transform(visual.Corner(corner), view.WorldToScreen);
                for (int i = 0; i < 4; i++)
                    Draw.Line(PointAt(i), PointAt((i + 1) % 4), Accent, 1);
            }
            if (context == DecalContext.Radial && radialWorld != null && decals.RadialTransformBounds(radialWorld) is { } fixedBox)
            {
                for (int i = 0; i < 4; i++)
                    GizmoLine(Vector2.Transform(fixedBox.Point(i), view.WorldToScreen),
                        Vector2.Transform(fixedBox.Point((i + 1) % 4), view.WorldToScreen));
            }
            if ((context == DecalContext.Transform ? decals.RadialTransformBounds(radialWorld) : decals.TransformBounds()) is { } transform)
            {
                float size = Math.Clamp(scale * EditorTheme.Handle, 6, 16);
                for (int i = 0; i < 4; i++)
                    GizmoLine(DecalEditor.TransformHandle(transform, i, view, size),
                        DecalEditor.TransformHandle(transform, (i + 1) % 4, view, size));
                Vector2 knob = DecalEditor.TransformHandle(transform, 8, view, size);
                GizmoLine(DecalEditor.TransformHandle(transform, 4, view, size), knob);
                for (int i = 0; i <= 8; i++)
                {
                    Vector2 point = DecalEditor.TransformHandle(transform, i, view, size);
                    bool enabled = context == DecalContext.Transform
                        ? (adjustField == "Rotation" ? i == 8 : i < 4 || i < 8 && transform.AxisScale)
                        : i < 4 || i == 8 || transform.AxisScale;
                    GizmoHandle(point, size, enabled);
                    if (!enabled && !hidePreview && Vector2.DistanceSquared(mouse, point) <= size * size)
                        tooltip = (new((int)point.X, (int)point.Y + 10, 0, 0), L("Single-axis scaling would shear this selection"));
                }
            }
            if (decals.SelectionBox is { } box)
            {
                Vector2 a = Vector2.Transform(box.Start, view.WorldToScreen);
                Vector2 b = Vector2.Transform(box.End, view.WorldToScreen);
                Vector2 top = Vector2.Min(a, b);
                Vector2 extent = Vector2.Max(a, b) - top;
                Draw.Rect(top, extent.X, extent.Y, Accent * 0.15f);
                Draw.HollowRect(top, extent.X, extent.Y, Accent);
            }
        }
        finally
        {
            Draw.SpriteBatch.End();
        }
    }
}
