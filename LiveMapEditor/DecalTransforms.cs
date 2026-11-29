using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Monocle;

namespace Celeste.Mod.LiveMapEditor;

internal readonly record struct TransformBox(Vector2 Center, Vector2 Half, float Angle, bool AxisScale)
{
    public static Vector2 Rotate(Vector2 value, float angle) => Vector2.TransformNormal(value, Matrix.CreateRotationZ(angle));
    public Vector2 World(Vector2 local) => Center + Rotate(local, Angle);
    public Vector2 Local(Vector2 world) => Rotate(world - Center, -Angle);
    public Vector2 Point(int handle) => World(Half * Directions[handle]);
    public static readonly Vector2[] Directions =
    [
        new(-1, -1), new(1, -1), new(1, 1), new(-1, 1),
        new(0, -1), new(1, 0), new(0, 1), new(-1, 0)
    ];
}

internal sealed partial class DecalEditor
{
    private sealed record TransformDrag(TransformBox Box, int Handle, Vector2 Start, DecalEntry[] Before);
    private TransformDrag? transforming;
    private readonly Dictionary<Guid, DecalEntry> inspectorBaseline = new();
    private DecalEntry[]? numberBefore;
    private Dictionary<Guid, int> depthBefore = new();
    private bool selectionLinkScale;
    public bool LinkScale
    {
        get => Placing ? placementLinkScale : selectionLinkScale;
        set { if (Placing) placementLinkScale = value; else selectionLinkScale = value; }
    }
    public bool Transforming => transforming != null;

    public void CopySelection() => clipboard = Selected.ToArray();
    public void Flip(bool x) => EditSelection(entry => entry with
        { Scale = entry.Scale * (x ? new Vector2(-1, 1) : new Vector2(1, -1)) });
    public void Rotate(float angle) => EditSelection(entry => entry with { Rotation = entry.Rotation + angle });

    public TransformBox? TransformBounds()
    {
        if (Placing || Tool != DecalTool.Select) return null;
        var geometry = Selected.Where(entry => Editable(entry.Layer)).Select(entry =>
            runtime.TryVisual(entry, out var visual) ? (DecalVisual?)visual : null).OfType<DecalVisual>().ToArray();
        if (geometry.Length == 0) return null;
        float angle = geometry[0].Rotation;
        Vector2 minimum = new(float.PositiveInfinity), maximum = new(float.NegativeInfinity);
        foreach (var visual in geometry)
        for (int i = 0; i < 4; ++i)
        {
            Vector2 point = TransformBox.Rotate(visual.Corner(i), -angle);
            minimum = Vector2.Min(minimum, point);
            maximum = Vector2.Max(maximum, point);
        }
        bool axis = geometry.All(visual =>
            MathF.Abs(MathF.Sin((visual.Rotation - angle) * 2)) < .0001f);
        return new(TransformBox.Rotate((minimum + maximum) * .5f, angle),
            Vector2.Max((maximum - minimum) * .5f, new Vector2(.1f)), angle, axis);
    }

    public static Vector2 TransformHandle(TransformBox box, int handle, ViewCoordinates view, float size)
    {
        Vector2 Screen(Vector2 point) => Vector2.Transform(point, view.WorldToScreen);
        if (handle < 8) return Screen(box.Point(handle));
        Vector2 top = Screen(box.Point(4));
        Vector2 delta = top - Screen(box.Center);
        return top + (delta.LengthSquared() > .0001f ? Vector2.Normalize(delta) : -Vector2.UnitY) * (size * 2.5f);
    }

    public bool InputTransform(EditorInput input, ViewCoordinates? view, Vector2 pixel, Vector2? world, float uiScale)
    {
        if (transforming is { } drag)
        {
            if (input.Pressed(Keys.Escape) || input.RightPressed) FinishTransform(true);
            else if (!input.LeftHeld) FinishTransform(false);
            else if (world is { } point) UpdateTransform(drag, point, input.Held(Keys.LeftShift) || input.Held(Keys.RightShift));
            return true;
        }
        if (!input.LeftPressed || input.Held(Keys.LeftControl) || input.Held(Keys.RightControl)
            || input.Held(Keys.LeftShift) || input.Held(Keys.RightShift)
            || view is not { } coordinates || world is not { } start || TransformBounds() is not { } box || Room == null)
            return false;
        float size = Math.Clamp(uiScale * EditorTheme.Handle, 6, 16);
        int handle = Enumerable.Range(0, 9).OrderBy(i =>
            Vector2.DistanceSquared(pixel, TransformHandle(box, i, coordinates, size))).First();
        if (Vector2.DistanceSquared(pixel, TransformHandle(box, handle, coordinates, size)) > size * size)
        {
            Vector2 local = box.Local(start);
            if (Selection.Count < 2 || MathF.Abs(local.X) > box.Half.X || MathF.Abs(local.Y) > box.Half.Y) return false;
            handle = 9;
        }
        if (handle is >= 4 and < 8 && !box.AxisScale)
        {
            Report(L("Single-axis scaling would shear this selection. Use a corner handle."));
            return true;
        }
        FinishPointer();
        transforming = new(box, handle, start, Room.Decals);
        return true;
    }

    private void UpdateTransform(TransformDrag drag, Vector2 point, bool shift)
    {
        if (Room == null) return;
        TransformBox box = drag.Box;
        var (center, angle, factors) = TransformDelta(box, drag.Handle, drag.Start, point, shift);
        var next = drag.Before.Select(entry =>
        {
            if (!selected.Contains(entry.Id) || !Editable(entry.Layer)) return entry;
            Vector2 local = TransformBox.Rotate(ToWorld(entry.Position) - center, -box.Angle);
            Vector2 translated = center + TransformBox.Rotate(local * factors, box.Angle + angle);
            if (drag.Handle == 9)
            {
                Vector2 delta = (point - drag.Start) * (shift ? .2f : 1f);
                if (Snap && !shift) delta = new Vector2(MathF.Round(delta.X / 8), MathF.Round(delta.Y / 8)) * 8;
                translated += delta;
            }
            Vector2 axes = MathF.Abs(MathF.Cos(MathHelper.ToRadians(entry.Rotation) - box.Angle)) < .5f
                ? new Vector2(factors.Y, factors.X) : factors;
            return entry with { Position = entry.Position + translated - ToWorld(entry.Position),
                Rotation = entry.Rotation + MathHelper.ToDegrees(angle), Scale = entry.Scale * axes };
        }).ToArray();
        if (!next.SequenceEqual(Room.Decals)) Apply(next);
    }

    private static (Vector2 Center, float Angle, Vector2 Factors) TransformDelta(
        TransformBox box, int handle, Vector2 start, Vector2 point, bool shift)
    {
        Vector2 center = box.Center;
        float angle = 0;
        Vector2 factors = Vector2.One;
        if (handle == 8)
        {
            Vector2 before = start - center, after = point - center;
            if (after.LengthSquared() < .001f) return (center, 0, factors);
            angle = MathHelper.WrapAngle(MathF.Atan2(after.Y, after.X) - MathF.Atan2(before.Y, before.X));
            if (shift) angle = MathF.Round(angle / MathHelper.ToRadians(15)) * MathHelper.ToRadians(15);
        }
        else if (handle < 8)
        {
            Vector2 direction = TransformBox.Directions[handle];
            Vector2 edge = box.Half * direction;
            center = box.World(-edge);
            Vector2 delta = box.Local(point) - box.Local(start);
            if (shift) delta *= .2f;
            Vector2 diagonal = 2 * edge;
            if (handle < 4)
                factors = new Vector2(Math.Max(.001f, 1 + Vector2.Dot(delta, diagonal) / diagonal.LengthSquared()));
            else if (direction.X != 0) factors.X = Math.Max(.001f, 1 + delta.X / diagonal.X);
            else factors.Y = Math.Max(.001f, 1 + delta.Y / diagonal.Y);
        }
        return (center, angle, factors);
    }

    public void FinishTransform(bool cancel)
    {
        if (transforming is not { } drag || Room is not { } room) return;
        transforming = null;
        if (!cancel || !Apply(drag.Before)) Document?.Commit(room, drag.Before, room.Decals);
    }

    public void BeginNumeric()
    {
        FinishPreview();
        if (Placing) { placementNumberBefore = PresetDecal; return; }
        numberBefore = Room?.Decals;
        depthBefore = Selected.ToDictionary(entry => entry.Id, runtime.EffectiveDepth);
    }

    public void DragNumeric(string name, double offset)
    {
        if (Placing && placementNumberBefore is { } draft)
        {
            SetPlacement(AdjustNumber(draft, name, offset, runtime.EffectiveDepth(draft)));
            return;
        }
        if (numberBefore == null || Room == null) return;
        var next = numberBefore.Select(entry => selected.Contains(entry.Id) && Editable(entry.Layer)
            ? AdjustNumber(entry, name, offset, depthBefore[entry.Id]) : entry).ToArray();
        if (!next.SequenceEqual(Room.Decals)) Apply(next);
    }

    private DecalEntry AdjustNumber(DecalEntry entry, string name, double offset, int depth) => name switch
    {
        "Depth" => entry with { Depth = Math.Abs(offset) < .5 ? entry.Depth
            : (int)Math.Clamp(Math.Round(depth + offset), int.MinValue, int.MaxValue) },
        "Alpha" => Math.Abs(offset) < .00001 ? entry : entry with { Color = WithAlpha(entry,
            ToByte((float)Math.Clamp(ReadColor(entry).A / 255d + offset / 100d, 0, 1))) },
        _ => Numeric(entry, name, (float)offset, true)
    };

    public void EndNumeric(bool cancel)
    {
        if (placementNumberBefore is { } draft)
        {
            placementNumberBefore = null;
            if (cancel && Placing) SetPlacement(draft);
            return;
        }
        if (numberBefore is not { } before || Room is not { } room) return;
        numberBefore = null;
        if (!cancel || !Apply(before)) Document?.Commit(room, before, room.Decals);
    }

    private DecalEntry Numeric(DecalEntry entry, string field, float amount, bool relative)
    {
        float ApplyValue(float previous) => relative ? previous + amount : amount;
        float Other(float previous, float next, float other) => !LinkScale || previous == 0 ? other :
            MathF.Abs(next / previous) * other;
        return field switch
        {
            "X" => entry with { Position = new(ApplyValue(entry.Position.X), entry.Position.Y) },
            "Y" => entry with { Position = new(entry.Position.X, ApplyValue(entry.Position.Y)) },
            "Scale X" => entry with { Scale = new(ApplyValue(entry.Scale.X),
                Other(entry.Scale.X, ApplyValue(entry.Scale.X), entry.Scale.Y)) },
            "Scale Y" => entry with { Scale = new(Other(entry.Scale.Y, ApplyValue(entry.Scale.Y), entry.Scale.X),
                ApplyValue(entry.Scale.Y)) },
            "Rotation" => entry with { Rotation = ApplyValue(entry.Rotation) },
            _ => entry
        };
    }

    public bool Modified(string field)
    {
        if (Placing && PresetDecal is { } draft && placementBaseline is { } baseline)
            return RestoreField(draft, baseline, field) != draft;
        foreach (DecalEntry entry in Selected)
        {
            if (!inspectorBaseline.ContainsKey(entry.Id))
                inspectorBaseline.Add(entry.Id, Room?.Original.FirstOrDefault(original => original.Id == entry.Id) ?? entry);
            if (RestoreField(entry, inspectorBaseline[entry.Id], field) != entry) return true;
        }
        return false;
    }

    public void ResetField(string field) => EditSelection(entry => (Placing ? placementBaseline : inspectorBaseline.GetValueOrDefault(entry.Id)) is { } original
        ? RestoreField(entry, original, field) : entry);

    private static DecalEntry RestoreField(DecalEntry entry, DecalEntry original, string field) => field switch
    {
        "X" => entry with { Position = new(original.Position.X, entry.Position.Y) },
        "Y" => entry with { Position = new(entry.Position.X, original.Position.Y) },
        "Scale X" => entry with { Scale = new(original.Scale.X, entry.Scale.Y) },
        "Scale Y" => entry with { Scale = new(entry.Scale.X, original.Scale.Y) },
        "Rotation" => entry with { Rotation = original.Rotation },
        "Depth" => entry with { Depth = original.Depth },
        "Color" => SameRgb(ReadColor(entry), ReadColor(original)) ? entry : entry with { Color = WithRgb(entry, ReadColor(original)) },
        "Alpha" => ReadColor(entry).A == ReadColor(original).A ? entry : entry with { Color = WithAlpha(entry, ReadColor(original).A) },
        "Texture" => entry with { Texture = original.Texture },
        "Layer" => entry with { Layer = original.Layer },
        _ => entry
    };

    private static bool SameRgb(Color a, Color b) => a.R == b.R && a.G == b.G && a.B == b.B;
}
