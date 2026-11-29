using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Monocle;

namespace Celeste.Mod.LiveMapEditor;

internal sealed partial class EditorOverlay
{
    private enum DecalContext { None, Radial, Adjust, Transform, Overlap, PickColor, PickDecal }
    private DecalContext context;
    private Point contextAnchor;
    private Vector2? radialWorld;
    public bool RadialActive => context is DecalContext.Radial or DecalContext.Adjust or DecalContext.Transform;
    public Vector2? FixedDecalPreview(DecalEditor editor) =>
        editor.Placing && samplePixel == null ? (RadialActive || editor.PaletteOpen ? radialWorld : closingWheelWorld) : null;
    private Vector2 adjustOrigin;
    private double radialDepthOffset;
    private bool radialDepthTyping;
    private static Rectangle RadialDepthBox => new(104, EditorTheme.Toolbar + 5, 72, 17);
    private string adjustField = "";
    private Point? samplePixel;
    private sealed record OverlapItem(string Label, Action Select, Func<Vector2[]> Outline);
    private OverlapItem[] overlapping = [];
    private int overlapOffset;
    private bool ContextOpen => context != DecalContext.None;

    private void BeginRadial(EditorLayout layout, Vector2 pixel, Vector2 world, DecalEditor editor)
    {
        if (!editor.HasInspectorDecal) return;
        contextAnchor = BoundedAnchor(layout, pixel, 103, 89);
        radialWorld = editor.Placing ? editor.ToWorld(editor.PlacementAt(world)) : null;
        context = DecalContext.Radial;
    }

    private static Point BoundedAnchor(EditorLayout layout, Vector2 pixel, int x, int y)
    {
        Point logical = Local(layout, layout.Frame, pixel);
        int w = (int)(layout.Frame.Width / layout.UiScale), h = (int)(layout.Frame.Height / layout.UiScale);
        return new(Math.Clamp(logical.X, x, Math.Max(x, w - x)), Math.Clamp(logical.Y, y, Math.Max(y, h - y)));
    }

    public void BeginContext(bool radial, bool overlap, MapInspection map, DecalEditor editor, EditorLayout layout,
        ViewCoordinates? view, Vector2 pixel)
    {
        if (layout.UiScale <= 0) return;
        if (radial && RadialActive && layout.ContainsWorld(pixel) && !RuntimeContains(layout, pixel))
        {
            if (context == DecalContext.Adjust) editor.EndNumeric(false);
            if (context == DecalContext.Transform) editor.EndRadialTransform(false);
            context = DecalContext.None;
            radialWorld = null;
            return;
        }
        if (PopupOpen(editor)) return;
        if (radial && map.IsDecal && layout.ContainsWorld(pixel) && !RuntimeContains(layout, pixel) &&
            view is { } radialView && radialView.TryPick(pixel, out _))
            BeginRadial(layout, pixel, radialView.WorldAtScreenPixel(pixel), editor);
        if (!overlap || context != DecalContext.None || !layout.ContainsWorld(pixel) || RuntimeContains(layout, pixel) ||
            view is not { } coordinates || !coordinates.TryPick(pixel, out _)) return;
        Vector2 world = coordinates.WorldAtScreenPixel(pixel);
        var decals = editor.Overlaps(world).Select(item => new OverlapItem(item.Label, () =>
        {
            editor.PickExisting(item.Id);
            map.Category = editor.Layer == DecalLayer.Foreground ? MapInspection.ForegroundDecals : MapInspection.BackgroundDecals;
        }, () => Enumerable.Range(0, 4).Select(item.Visual.Corner).ToArray()));
        var native = objects.OverlapObjects(world).Select(item => new OverlapItem(objects.OverlapLabel(item), () =>
        {
            objects.SetLayer(item.Layer);
            objects.SelectTool();
            objects.Select(item.Key);
            map.Category = item.Layer == ObjectLayer.Entities ? MapInspection.Entities : MapInspection.Triggers;
        }, () => RectangleCorners(objects.Bounds(item), objects.Origin)));
        overlapping = map.IsObject ? native.Concat(decals).ToArray() : decals.Concat(native).ToArray();
        if (overlapping.Length < 2) return;
        overlapOffset = 0;
        contextAnchor = BoundedAnchor(layout, pixel, 113, 73);
        context = DecalContext.Overlap;
    }

    private static Vector2[] RectangleCorners(Rectangle box, Vector2 offset) => [
        offset + new Vector2(box.Left, box.Top), offset + new Vector2(box.Right, box.Top),
        offset + new Vector2(box.Right, box.Bottom), offset + new Vector2(box.Left, box.Bottom)];

    private Rectangle RadialButton(int i)
    {
        float angle = i * MathHelper.PiOver4 - MathHelper.PiOver2;
        float radius = 74 * wheelReveal;
        Point anchor = context == DecalContext.Radial ? contextAnchor : closingWheelAnchor;
        return new(anchor.X + (int)MathF.Round(MathF.Cos(angle) * radius) - 24,
            anchor.Y + (int)MathF.Round(MathF.Sin(angle) * radius) - 10, 49, 20);
    }

    private sealed record RadialCommand(int Slot, EditorIcon Icon, string Label, string? Field = null, Action? Run = null);

    private IEnumerable<RadialCommand> RadialCommands(DecalEditor decals)
    {
        yield return new(2, EditorIcon.FlipX, L("Flip X"), Run: () => decals.Flip(true));
        yield return new(3, EditorIcon.FlipY, L("Flip Y"), Run: () => decals.Flip(false));
        yield return new(0, EditorIcon.Link, L("Scale"), "Scale X");
        yield return new(1, EditorIcon.Rotate, "Rotation", "Rotation");
        yield return new(4, EditorIcon.Lighting, "Color", Run: decals.OpenPalette);
        yield return new(5, EditorIcon.Visible, "Alpha", "Alpha");
        yield return new(6, EditorIcon.Style, "Depth", "Depth");
        yield return new(7, EditorIcon.Reset, L("Reset"), Run: decals.Placing ? decals.ResetPlacement : decals.ResetSelectedTransforms);
    }

    private Rectangle OverlapRow(int row) => new(contextAnchor.X - 109, contextAnchor.Y - 38 + 17 * row, 218, 16);

    private ScrollView OverlapScroll() => RowScroll("Overlap", OverlapRow(0), 17, 6, overlapping.Length, overlapOffset);

    private bool InputContext(EditorLayout layout, Vector2 pixel, EditorInput input, DecalEditor decals)
    {
        if (!ContextOpen) return false;
        if (radialDepthTyping)
        {
            decals.UpdateText(input);
            if (!decals.Typing) CloseContext(decals);
            return true;
        }
        if (input.Pressed(Keys.Escape) || input.RightPressed)
        {
            CloseContext(decals);
            return true;
        }
        Point local = Local(layout, layout.Frame, pixel);
        switch (context)
        {
            case DecalContext.Radial:
                if (!input.LeftPressed) break;
                foreach (var command in RadialCommands(decals))
                {
                    if (!RadialButton(command.Slot).Contains(local)) continue;
                    context = DecalContext.None;
                    if (command.Field is { } field)
                    {
                        adjustField = field;
                        adjustOrigin = pixel;
                        radialDepthOffset = 0;
                        if (field is "Scale X" or "Rotation") context = DecalContext.Transform;
                        else { decals.BeginNumeric(); context = DecalContext.Adjust; }
                    }
                    else
                    {
                        command.Run?.Invoke();
                        if (!decals.PaletteOpen) radialWorld = null;
                    }
                    return true;
                }
                CloseContext(decals);
                break;
            case DecalContext.Adjust:
                float delta = (pixel.X - adjustOrigin.X) / Math.Max(.5f, layout.UiScale);
                if (adjustField == "Depth")
                {
                    adjustOrigin = pixel;
                    if (RadialDepthBox.Contains(local))
                    {
                        if (input.LeftPressed && DoubleNumberClick("Radial/Depth", pixel, layout.UiScale))
                        {
                            decals.EndNumeric(true);
                            decals.Focus("Depth");
                            radialDepthTyping = true;
                        }
                        if (!input.Pressed(Keys.Enter)) break;
                    }
                    else
                    {
                        radialDepthOffset += delta * DepthStep(input);
                        decals.DragNumeric(adjustField, radialDepthOffset);
                    }
                }
                else decals.DragNumeric(adjustField, delta * (Shift(input) ? .2 : 1));
                if (input.LeftPressed || input.Pressed(Keys.Enter))
                {
                    decals.EndNumeric(false);
                    context = DecalContext.None;
                    radialWorld = null;
                }
                break;
            case DecalContext.Transform:
                if (displayedToolView is { } gizmoView && decals.InputRadialTransform(input, gizmoView, pixel,
                    layout.UiScale, radialWorld, adjustField == "Rotation"))
                {
                    context = DecalContext.None;
                    radialWorld = null;
                }
                break;
            case DecalContext.Overlap:
                var scroll = OverlapScroll();
                if (InputScroll("Overlap", scroll, local, input, overlapOffset, out overlapOffset, wheel: 1)) break;
                if (!input.LeftPressed) break;
                for (int i = 0; scroll.Content.Contains(local) && i < scroll.Visible && scroll.First + i < overlapping.Length; i++)
                    if (ScrollRow(scroll, OverlapRow(i)).Contains(local)) { overlapping[scroll.First + i].Select(); break; }
                CloseContext(decals);
                break;
            case DecalContext.PickColor:
                if (input.LeftPressed && layout.ContainsWorld(pixel) && !RuntimeContains(layout, pixel))
                    samplePixel = new Point((int)pixel.X, (int)pixel.Y);
                break;
            case DecalContext.PickDecal:
                if (input.LeftPressed && displayedToolView is { } view && layout.ContainsWorld(pixel) &&
                    !RuntimeContains(layout, pixel) && view.TryPick(pixel, out _))
                {
                    if (!decals.PickPlacement(view.WorldAtScreenPixel(pixel))) decals.Report("No visible decal at the pointer.");
                    else
                    {
                        toolMap!.Category = decals.Layer == DecalLayer.Foreground ? MapInspection.ForegroundDecals : MapInspection.BackgroundDecals;
                        CloseContext(decals);
                    }
                }
                break;
        }
        return true;
    }

    private ViewCoordinates? displayedToolView;
    private MapInspection? toolMap;
    public void SetContextView(ViewCoordinates? view, MapInspection map) { displayedToolView = view; toolMap = map; }

    private void CloseContext(DecalEditor editor)
    {
        if (context == DecalContext.Adjust) editor.EndNumeric(true);
        if (context == DecalContext.Transform) editor.EndRadialTransform(true);
        if (context != DecalContext.PickColor) radialWorld = null;
        samplePixel = null;
        radialDepthTyping = false;
        context = DecalContext.None;
        overlapping = [];
    }

    public void SampleScene(GraphicsDevice graphics, ViewCoordinates? view, DecalEditor decals)
    {
        if (samplePixel is not { } point) return;
        samplePixel = null;
        if (view is not { } projection || !projection.Content.Contains(point)) return;
        var pixel = new Color[1];
        try
        {
            graphics.GetBackBufferData(new Rectangle(point.X, point.Y, 1, 1), pixel, 0, 1);
            decals.ApplySample(Palette(decals), pixel[0]);
        }
        catch (InvalidOperationException error) { decals.Report("Scene sample unavailable: " + error.Message); }
        CloseContext(decals);
    }

    private void DrawRadial(DecalEditor decals)
    {
        foreach (var command in RadialCommands(decals))
        {
            Rectangle box = RadialButton(command.Slot);
            bool over = context == DecalContext.Radial && PointOver(box);
            EditorTheme.Surface(box, (over ? EditorTheme.Hover : Panel) * wheelReveal);
            EditorIcons.DrawAt(command.Icon, new Vector2(box.X + 9, box.Center.Y), EditorTheme.Text * wheelReveal);
            Text(L(command.Label), box.X + 17, box.Y + 6, EditorTheme.Text * wheelReveal, .125f);
        }
    }

    private void DrawContext(EditorLayout layout, DecalEditor decals)
    {
        if (context == DecalContext.Overlap)
        {
            UiSurface(new(contextAnchor.X - 114, contextAnchor.Y - 57, 228, 124));
            Text(L("Objects under pointer"), contextAnchor.X - 109, contextAnchor.Y - 54, Accent, EditorTheme.Group);
            var scroll = OverlapScroll();
            ClipUi(scroll.Content, () =>
            {
                for (int i = 0; i < scroll.Visible && scroll.First + i < overlapping.Length; i++)
                    Button(ScrollRow(scroll, OverlapRow(i)), overlapping[scroll.First + i].Label, false, alignment: UiTextAlignment.Left);
            });
            DrawScroll("Overlap", scroll);
        }
        else if (context == DecalContext.Adjust && adjustField == "Depth")
        {
            Text(L("Depth · Enter to confirm"), 12, RadialDepthBox.Y + 4, EditorTheme.Text, EditorTheme.Small);
            NumberBox(RadialDepthBox, radialDepthTyping ? decals.FieldCaption("Depth") : decals.Field("Depth"),
                radialDepthTyping, null, DepthHint);
        }
        else
        {
            string hint = context switch
            {
                DecalContext.Adjust => L(adjustField) + "  " + decals.Field(adjustField) + L(" · drag to adjust · click/Enter to accept"),
                DecalContext.Transform => adjustField == "Rotation" ? L("Drag the rotation handle · Esc cancels")
                    : L("Drag a scale handle · Esc cancels"),
                DecalContext.PickColor => L("Click to sample the rendered game scene · Esc to cancel"),
                _ => L("Click a decal to pick texture and attributes · Esc to cancel")
            };
            EditorTheme.Surface(new(10, EditorTheme.Toolbar + 5, 255, 17), Panel);
            Text(hint, 16, EditorTheme.Toolbar + 10, EditorTheme.Text, EditorTheme.Small);
        }
    }

    private void DrawOverlapOutline(ViewCoordinates view, EditorLayout layout)
    {
        if (context != DecalContext.Overlap) return;
        Point local = Local(layout, layout.Frame, WindowInput(layout, WindowMotion.Overlap, hoverMouse));
        var scroll = OverlapScroll();
        for (int i = 0; scroll.Content.Contains(local) && i < scroll.Visible && scroll.First + i < overlapping.Length; i++)
        {
            if (!ScrollRow(scroll, OverlapRow(i)).Contains(local)) continue;
            var points = overlapping[scroll.First + i].Outline();
            for (int j = 0; j < points.Length; ++j)
                GizmoLine(Vector2.Transform(points[j], view.WorldToScreen), Vector2.Transform(points[(j + 1) % points.Length], view.WorldToScreen));
        }
    }
}
