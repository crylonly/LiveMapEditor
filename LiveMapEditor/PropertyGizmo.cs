using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Monocle;

namespace Celeste.Mod.LiveMapEditor;

internal sealed partial class EditorOverlay
{
    private enum PropertyShape { Radius, Angle, Rectangle, Vector }
    private sealed record PropertyGeometry(PropertyGizmoSetting Binding, PropertyShape Shape, LoennField First,
        LoennField? Second, Vector2 Origin, Vector2 Handle, double X, double Y);
    private sealed record PropertyDrag(PropertyGeometry Geometry, Vector2 Start);
    private PropertyDrag? propertyDrag;
    private LiveMapEditorSettings? preferences;
    private Action? persistPreferences;
    public bool PropertyDragging => propertyDrag != null;

    public void Configure(LiveMapEditorSettings settings, Action save)
    {
        preferences = settings;
        EditorTheme.Configure(settings);
        persistPreferences ??= save;
    }

    private static readonly Color[] GizmoColors =
    [
        new(117, 245, 229), new(255, 194, 107), new(210, 166, 255), new(132, 202, 255),
        new(255, 152, 182), new(199, 240, 127), new(255, 224, 124), new(144, 218, 199)
    ];

    private PropertyGizmoSetting[] PropertyBindings() => preferences?.PropertyGizmos is { } bindings && objects.Selected is { } item
        ? bindings.Where(binding => binding.ObjectType == item.Layer + "/" + item.Name && binding.First.Length > 0).ToArray() : [];

    private PropertyGizmoSetting? PropertyBinding(string name) => PropertyBindings().FirstOrDefault(binding => binding.First == name);
    private static Color BindingColor(PropertyGizmoSetting binding) =>
        GizmoColors[(int)((uint)(binding.ColorSlot ?? 0) % GizmoColors.Length)];

    private PropertyGizmoSetting? CreatePropertyBinding(string first)
    {
        if (preferences == null || objects.Selected is not { } item) return null;
        var existing = PropertyBindings();
        var used = existing.Select(binding => binding.ColorSlot ?? 0).ToHashSet();
        int slot = 0;
        while (used.Contains(slot)) slot++;
        var result = new PropertyGizmoSetting { ObjectType = item.Layer + "/" + item.Name, First = first, ColorSlot = slot };
        (preferences.PropertyGizmos ??= []).Add(result);
        return result;
    }

    private IEnumerable<PropertyGeometry> PropertyGeometries()
    {
        if (objects.Asset != null || objects.Selection.Count != 1 || objects.Selected is not { } item) yield break;
        var bindings = PropertyBindings();
        if (bindings.Length == 0) yield break;
        var fields = objects.Fields().Where(InspectorNumber.Supports).ToDictionary(field => field.Name, StringComparer.Ordinal);
        Vector2 origin = objects.Bounds(item).Center.ToVector2() + objects.Origin;
        foreach (var binding in bindings)
        {
            if (binding.Hidden || !Enum.TryParse(binding.Shape, out PropertyShape shape) ||
                !float.IsFinite(binding.Units) || binding.Units <= 0 ||
                !fields.TryGetValue(binding.First, out var first) || !InspectorNumber.Read(objects.Value(first), out double x))
                continue;
            LoennField? second = null;
            double y = 0;
            if (shape is PropertyShape.Rectangle or PropertyShape.Vector &&
                (binding.Second == binding.First || !fields.TryGetValue(binding.Second, out second) ||
                 !InspectorNumber.Read(objects.Value(second), out y))) continue;
            float sign = binding.Reverse ? -1 : 1;
            Vector2 offset = shape switch
            {
                PropertyShape.Radius => TransformBox.Rotate(new(MathF.Abs((float)x) * binding.Units * sign, 0),
                    (binding.ColorSlot ?? 0) * 2.3999632f),
                PropertyShape.Angle => TransformBox.Rotate(new Vector2(25, 0), MathHelper.ToRadians((float)x * binding.Units * sign)),
                PropertyShape.Rectangle => new(MathF.Abs((float)x) * binding.Units * .5f, MathF.Abs((float)y) * binding.Units * .5f * sign),
                _ => new((float)x * binding.Units, (float)y * binding.Units * sign)
            };
            if (float.IsFinite(offset.X) && float.IsFinite(offset.Y)) yield return new(binding, shape, first, second, origin, origin + offset, x, y);
        }
    }

    private PropertyGeometry? PropertyGeometryForSelection() => PropertyGeometries().FirstOrDefault();
    private PropertyGeometry[] renderGizmos = [];
    private string? hoveredGizmo;

    private static Vector2 ScreenHandle(PropertyGeometry geometry, ViewCoordinates view, float size)
    {
        Vector2 origin = Vector2.Transform(geometry.Origin, view.WorldToScreen);
        Vector2 handle = Vector2.Transform(geometry.Handle, view.WorldToScreen);
        Vector2 offset = handle - origin;
        if (geometry.Shape != PropertyShape.Radius || offset.LengthSquared() >= 9 * size * size) return handle;
        if (offset.LengthSquared() < .00001f)
        {
            Vector2 direction = TransformBox.Rotate(Vector2.UnitX, (geometry.Binding.ColorSlot ?? 0) * 2.3999632f);
            offset = Vector2.TransformNormal(direction, view.WorldToScreen);
        }
        return origin + Vector2.Normalize(offset) * 3 * size;
    }

    private static float GizmoSize(float scale) => Math.Clamp(scale * EditorTheme.Handle, 6, 16);

    private static PropertyGeometry? GizmoAt(IEnumerable<PropertyGeometry> geometries, ViewCoordinates view, Vector2 pixel, float size) =>
        geometries.Select(geometry => (Geometry: geometry, Distance: Vector2.DistanceSquared(pixel, ScreenHandle(geometry, view, size))))
            .Where(pair => pair.Distance <= size * size).OrderBy(pair => pair.Distance).Select(pair => pair.Geometry).FirstOrDefault();

    private void PreparePropertyGizmos(EditorLayout layout, ViewCoordinates? view, Vector2 pixel, bool enabled)
    {
        renderGizmos = PropertyGeometries().ToArray();
        hoveredGizmo = propertyDrag?.Geometry.First.Name;
        if (!enabled || hoveredGizmo != null || renderGizmos.Length == 0) return;
        if (EditorLayout.Contains(layout.Right, pixel) && objects.Selected is { } item)
        {
            var row = MetadataAt(layout, Local(layout, layout.Right, pixel), ObjectFieldTop(item), objects.FieldScroll, "Object/", objects.Fields());
            if (row.Field is { } field && GizmoEntry(row.Bounds).Contains(Local(layout, layout.Right, pixel))) hoveredGizmo = field.Name;
        }
        else if (view is { } coordinates && layout.ContainsWorld(pixel))
            hoveredGizmo = GizmoAt(renderGizmos, coordinates, pixel, GizmoSize(layout.UiScale))?.First.Name;
    }

    public bool InputPropertyGizmo(EditorInput input, ViewCoordinates? view, Vector2 pixel, Vector2? world, float uiScale)
    {
        if (propertyDrag is { } active)
        {
            if (input.Pressed(Keys.Escape) || input.RightPressed) FinishPropertyGizmo(true);
            else if (!input.LeftHeld) FinishPropertyGizmo(false);
            else if (view is { } current) UpdatePropertyGizmo(active, current.WorldAtScreenPixel(pixel),
                input.Held(Keys.LeftShift) || input.Held(Keys.RightShift));
            return true;
        }
        if (!input.LeftPressed || world is not { } point || view is not { } coordinates ||
            GizmoAt(PropertyGeometries(), coordinates, pixel, GizmoSize(uiScale)) is not { } geometry) return false;
        objects.BeginFieldPreview();
        propertyDrag = new(geometry, point);
        return true;
    }

    private void UpdatePropertyGizmo(PropertyDrag drag, Vector2 world, bool shift)
    {
        var geometry = drag.Geometry;
        Vector2 start = geometry.Handle - geometry.Origin;
        Vector2 delta = world - drag.Start;
        if (shift && geometry.Shape != PropertyShape.Angle) delta *= .2f;
        Vector2 vector = start + delta;
        float units = geometry.Binding.Units;
        float sign = geometry.Binding.Reverse ? -1 : 1;
        double x, y = 0;
        switch (geometry.Shape)
        {
            case PropertyShape.Radius:
                x = vector.Length() / units;
                break;
            case PropertyShape.Angle:
                double angle = geometry.X * units * sign + MathHelper.ToDegrees(MathHelper.WrapAngle(
                    MathF.Atan2(vector.Y, vector.X) - MathF.Atan2(start.Y, start.X)));
                x = (shift ? Math.Round(angle / 15) * 15 : angle) / (units * sign);
                break;
            case PropertyShape.Rectangle:
                x = Math.Abs(vector.X) * 2 / units;
                y = Math.Abs(vector.Y) * 2 / units;
                break;
            default:
                x = vector.X / units;
                y = vector.Y / (units * sign);
                break;
        }
        if (!InspectorNumber.TryValue(geometry.First, x, out object first, objects.Value(geometry.First))) return;
        if (geometry.Second is not { } field) objects.PreviewFields((geometry.First, first));
        else if (InspectorNumber.TryValue(field, y, out object second, objects.Value(field))) objects.PreviewFields((geometry.First, first), (field, second));
    }

    public void FinishPropertyGizmo(bool cancel)
    {
        if (propertyDrag == null) return;
        propertyDrag = null;
        objects.EndFieldPreview(cancel);
    }

    private void DrawPropertyGizmo(ViewCoordinates coordinates, float uiScale)
    {
        float size = GizmoSize(uiScale);
        Vector2 Screen(Vector2 p) => Vector2.Transform(p, coordinates.WorldToScreen);
        for (int i = 0; i < renderGizmos.Length; i++)
        {
            var geometry = renderGizmos[i];
            bool lit = hoveredGizmo == geometry.First.Name;
            Color ink = BindingColor(geometry.Binding);
            float stroke = lit ? 2.5f : 1.5f;
            void Line(Vector2 a, Vector2 b)
            {
                Draw.Line(a, b, EditorTheme.GizmoUnderlay, stroke + 2);
                Draw.Line(a, b, ink, stroke);
            }
            Vector2 origin = geometry.Origin, handle = geometry.Handle;
            if (geometry.Shape == PropertyShape.Radius)
            {
                float radius = Vector2.Distance(origin, handle);
                float screenRadius = Vector2.Distance(Screen(origin), Screen(handle));
                var coincident = renderGizmos.Where(other => other.Shape == PropertyShape.Radius &&
                    (ReferenceEquals(other, geometry) || Math.Abs(Vector2.Distance(Screen(other.Origin), Screen(other.Handle)) - screenRadius) < 3)).ToArray();
                int index = Array.IndexOf(coincident, geometry);
                for (int segment = index; segment < 64; segment += coincident.Length)
                    Line(Screen(origin + TransformBox.Rotate(new(radius, 0), segment * MathHelper.TwoPi / 64)),
                        Screen(origin + TransformBox.Rotate(new(radius, 0), (segment + .82f) * MathHelper.TwoPi / 64)));
            }
            else if (geometry.Shape == PropertyShape.Rectangle)
            {
                Vector2 half = handle - origin;
                Vector2[] corners = TransformBox.Directions.Take(4).Select(value => Screen(origin + value * half)).ToArray();
                for (int c = 0; c < 4; c++) Line(corners[c], corners[(c + 1) % 4]);
            }
            else
            {
                Vector2 a = Screen(origin), b = Screen(handle);
                Line(a, b);
                if (Vector2.DistanceSquared(a, b) > 8 && geometry.Shape == PropertyShape.Vector)
                {
                    Vector2 back = Vector2.Normalize(a - b) * 10;
                    Line(b + TransformBox.Rotate(back, .45f), b);
                    Line(b + TransformBox.Rotate(back, -.45f), b);
                }
            }
            Vector2 marker = ScreenHandle(geometry, coordinates, size);
            if (Vector2.DistanceSquared(marker, Screen(handle)) > 1) Line(Screen(handle), marker);
            int edge = lit ? 3 : 2;
            Vector2 top = marker - new Vector2(size * .5f);
            Draw.Rect(top - new Vector2(edge), size + edge * 2, size + edge * 2, EditorTheme.GizmoUnderlay);
            Draw.Rect(top, size, size, ink);
            if (lit) Draw.HollowRect(new Rectangle((int)top.X + 1, (int)top.Y + 1, (int)size - 2, (int)size - 2), Color.White);
        }
    }
}
