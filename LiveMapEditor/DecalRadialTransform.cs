using Microsoft.Xna.Framework;

namespace Celeste.Mod.LiveMapEditor;

internal sealed partial class DecalEditor
{
    private sealed record DraftDrag(DecalEntry Entry, TransformBox Box, int Handle, Vector2 Start);
    private DraftDrag? draftDrag;

    public TransformBox? RadialTransformBounds(Vector2? anchor)
    {
        if (!Placing) return TransformBounds();
        if (anchor is not { } center || Asset is not { } asset || PresetDecal is not { } draft ||
            Catalog.Thumbnail(asset) is not { } texture) return null;
        return new(center, Vector2.Max(new Vector2(texture.Width, texture.Height) * new Vector2(MathF.Abs(draft.Scale.X), MathF.Abs(draft.Scale.Y)) / 2,
            new Vector2(.5f)), MathHelper.ToRadians(draft.Rotation), true);
    }

    public bool InputRadialTransform(EditorInput input, ViewCoordinates view, Vector2 pixel, float uiScale,
        Vector2? fixedWorld, bool rotate)
    {
        Vector2 point = view.WorldAtScreenPixel(pixel);
        if (draftDrag is { } drag)
        {
            if (!input.LeftHeld) { EndRadialTransform(false); return true; }
            var (_, degrees, change) = TransformDelta(drag.Box, drag.Handle, drag.Start, point,
                input.Held(Microsoft.Xna.Framework.Input.Keys.LeftShift) || input.Held(Microsoft.Xna.Framework.Input.Keys.RightShift));
            SetPlacement(drag.Entry with { Scale = drag.Entry.Scale * change, Rotation = drag.Entry.Rotation + MathHelper.ToDegrees(degrees) });
            return false;
        }
        if (Transforming)
        {
            InputTransform(input, view, pixel, point, uiScale);
            return !Transforming;
        }
        if (!input.LeftPressed || RadialTransformBounds(fixedWorld) is not { } box) return false;
        float size = Math.Clamp(uiScale * EditorTheme.Handle, 6, 16);
        int handle = rotate ? 8 : Enumerable.Range(0, box.AxisScale ? 8 : 4).MinBy(i =>
            Vector2.DistanceSquared(pixel, TransformHandle(box, i, view, size)));
        if (Vector2.DistanceSquared(pixel, TransformHandle(box, handle, view, size)) > size * size) return false;
        if (Placing && PresetDecal is { } draft) draftDrag = new(draft, box, handle, point);
        else InputTransform(input, view, pixel, point, uiScale);
        return false;
    }

    public void EndRadialTransform(bool cancel)
    {
        if (cancel && draftDrag is { } drag && Placing) SetPlacement(drag.Entry);
        draftDrag = null;
        FinishTransform(cancel);
    }
}
