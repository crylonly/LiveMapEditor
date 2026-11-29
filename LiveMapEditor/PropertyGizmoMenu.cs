using System.Globalization;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Monocle;

namespace Celeste.Mod.LiveMapEditor;

internal sealed partial class EditorOverlay
{
    private LoennField? gizmoField;
    private PropertyShape? gizmoShape;
    private int gizmoOffset;
    private bool gizmoAdvanced;
    private const string GizmoUnitsField = "Gizmo/Units";

    private static Rectangle GizmoEntry(Rectangle box) =>
        new(MetadataValue(box).Right - 15, box.Y, 15, EditorTheme.InputHeight);

    private bool CanBindGizmo(LoennField field) => objects.Selection.Count == 1 && field.Editable &&
        InspectorNumber.Supports(field) && InspectorNumber.Read(objects.Value(field), out _);

    private void OpenGizmo(LoennField field, DecalEditor editor)
    {
        editor.AcceptText();
        gizmoField = field;
        gizmoShape = null;
        gizmoOffset = 0;
        gizmoAdvanced = false;
    }

    private Rectangle GizmoBox(EditorLayout layout)
    {
        int width = (int)(layout.Frame.Width / layout.UiScale);
        bool bound = gizmoField != null && PropertyBinding(gizmoField.Name) != null;
        int height = gizmoShape.HasValue ? 40 + 21 * Math.Min(7, SecondFields().Length) :
            115 + (bound ? 42 : 0) + (bound && gizmoAdvanced ? 49 : 0);
        return layout.ConstrainPopup(new(width - 174, 62, 165, height));
    }
    private static Rectangle GizmoChoice(Rectangle box, int index) =>
        new(box.X + 7, box.Y + 28 + index * 21, box.Width - 14, 20);
    private static Rectangle GizmoAdvanced(Rectangle box) => new(box.X + 7, box.Y + 136, box.Width - 14, 19);
    private static Rectangle GizmoVisibility(Rectangle box) => new(box.X + 7, box.Y + 113, 65, 20);
    private static Rectangle GizmoRemove(Rectangle box) => new(box.Right - 83, box.Y + 113, 76, 20);
    private static Rectangle GizmoUnits(Rectangle box) => new(box.Right - 63, box.Y + 159, 56, 17);
    private static Rectangle GizmoDirection(Rectangle box) => new(box.X + 7, box.Y + 181, box.Width - 14, 18);
    private static readonly EditorIcon[] ShapeIcons = [EditorIcon.Circle, EditorIcon.Angle, EditorIcon.Rectangle, EditorIcon.Vector];

    private LoennField[] SecondFields() => objects.Fields().Where(field => field.Name != gizmoField?.Name && CanBindGizmo(field)).ToArray();

    private void DrawGizmoIcon(Rectangle box, LoennField field)
    {
        var binding = PropertyBinding(field.Name);
        bool bound = binding != null && Enum.TryParse<PropertyShape>(binding.Shape, out _);
        var shape = bound ? Enum.Parse<PropertyShape>(binding!.Shape) : PropertyShape.Vector;
        string hint = bound
            ? F($"{L(shape.ToString())}{(binding!.Hidden ? L(" · Hidden") : "")} · Manage gizmo")
            : L("Bind a scene gizmo");
        Color color = bound ? BindingColor(binding!) * (binding!.Hidden ? .45f : 1) : Muted;
        IconButton(box, ShapeIcons[(int)shape], hint, hoveredGizmo == field.Name || gizmoField?.Name == field.Name,
            idleColor: color, activeColor: color);
    }

    private void DrawGizmoMenu(EditorLayout layout, DecalEditor editor)
    {
        if (gizmoField is not { } field) return;
        Rectangle box = GizmoBox(layout);
        UiSurface(box);
        string title = gizmoShape == null ? field.Name : L("Second property");
        Text(Trim(title, box.Width - 14, EditorTheme.Group), box.X + 7, box.Y + 8, Accent, EditorTheme.Group);
        if (gizmoShape != null)
        {
            var fields = SecondFields();
            var scroll = RowScroll("Gizmo fields", GizmoChoice(box, 0), 21, 7, fields.Length, gizmoOffset);
            ClipUi(scroll.Content, () =>
            {
                for (int i = 0; i < scroll.Visible && scroll.First + i < fields.Length; i++)
                    Button(ScrollRow(scroll, GizmoChoice(box, i)), fields[scroll.First + i].Name, false, alignment: UiTextAlignment.Left);
            });
            DrawScroll("Gizmo fields", scroll);
            return;
        }
        var binding = PropertyBinding(field.Name);
        for (int i = 0; i < ShapeIcons.Length; i++)
        {
            Rectangle row = GizmoChoice(box, i);
            var shape = (PropertyShape)i;
            bool current = binding?.Shape == shape.ToString();
            Button(row, L(shape.ToString()), current, alignment: UiTextAlignment.Left, leadingIcon: ShapeIcons[i],
                leadingInk: current ? BindingColor(binding!) : EditorTheme.Text);
        }
        if (binding == null) return;
        Button(GizmoVisibility(box), binding.Hidden ? L("Show") : L("Hide"), false);
        Button(GizmoRemove(box), L("Remove binding"), false);
        DrawGroup(GizmoAdvanced(box), L("Advanced"), gizmoAdvanced, "Gizmo/Advanced/" + field.Name);
        if (!gizmoAdvanced) return;
        Rectangle units = GizmoUnits(box);
        Text(binding.Shape == nameof(PropertyShape.Angle) ? L("Degrees per unit") : L("Pixels per unit"),
            box.X + 7, units.Y + 4, Muted, EditorTheme.Small);
        FieldBox(units, editor.EditingField(GizmoUnitsField) ? editor.FieldCaption(GizmoUnitsField) :
            InspectorNumber.Caption(binding.Units), editor.EditingField(GizmoUnitsField));
        Button(GizmoDirection(box), binding.Reverse ? L("Direction: reversed") : L("Direction: normal"), binding.Reverse);
    }

    private void InputGizmoMenu(EditorLayout layout, Vector2 pixel, EditorInput input, DecalEditor editor)
    {
        if (gizmoField is not { } field) return;
        if (editor.EditingField(GizmoUnitsField))
        {
            editor.UpdateText(input);
            if (!input.LeftPressed) return;
            editor.AcceptText();
        }
        if (input.Pressed(Keys.Escape) || input.RightPressed)
        {
            if (gizmoShape != null) gizmoShape = null;
            else gizmoField = null;
            return;
        }
        Rectangle box = GizmoBox(layout);
        Point local = Local(layout, layout.Frame, pixel);
        if (gizmoShape is { } compound)
        {
            var fields = SecondFields();
            var scroll = RowScroll("Gizmo fields", GizmoChoice(box, 0), 21, 7, fields.Length, gizmoOffset);
            if (InputScroll("Gizmo fields", scroll, local, input, gizmoOffset, out gizmoOffset, wheel: 1)) return;
            if (input.LeftPressed)
            {
                if (!box.Contains(local)) gizmoField = null;
                else for (int i = 0; scroll.Content.Contains(local) && i < scroll.Visible && i + scroll.First < fields.Length; i++)
                    if (ScrollRow(scroll, GizmoChoice(box, i)).Contains(local))
                    { CommitBinding(compound, field.Name, fields[i + scroll.First].Name); break; }
            }
            return;
        }
        if (!input.LeftPressed) return;
        if (!box.Contains(local)) { gizmoField = null; return; }
        for (int i = 0; i < ShapeIcons.Length; i++)
        {
            if (!GizmoChoice(box, i).Contains(local)) continue;
            var shape = (PropertyShape)i;
            if (shape is PropertyShape.Rectangle or PropertyShape.Vector)
            {
                if (SecondFields().Length == 0) editor.QuietStatus("This object has no second numeric property.");
                else { gizmoShape = shape; gizmoOffset = 0; }
            }
            else CommitBinding(shape, field.Name, "");
            return;
        }
        if (PropertyBinding(field.Name) is not { } binding) return;
        if (GizmoAdvanced(box).Contains(local)) gizmoAdvanced = !gizmoAdvanced;
        else if (GizmoVisibility(box).Contains(local))
        {
            binding.Hidden = !binding.Hidden;
            persistPreferences?.Invoke();
        }
        else if (GizmoRemove(box).Contains(local))
        {
            preferences?.PropertyGizmos.Remove(binding);
            persistPreferences?.Invoke();
            gizmoField = null;
        }
        else if (gizmoAdvanced && GizmoUnits(box).Contains(local))
            editor.FocusExternal(GizmoUnitsField, binding.Units.ToString("G9", CultureInfo.InvariantCulture), text =>
            {
                if (!float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float factor) ||
                    !float.IsFinite(factor) || factor <= 0)
                { editor.Report("Gizmo units must be finite and greater than zero."); return; }
                binding.Units = factor;
                persistPreferences?.Invoke();
            });
        else if (gizmoAdvanced && GizmoDirection(box).Contains(local))
        {
            binding.Reverse = !binding.Reverse;
            persistPreferences?.Invoke();
        }
    }

    private void CommitBinding(PropertyShape shape, string first, string second)
    {
        if ((PropertyBinding(first) ?? CreatePropertyBinding(first)) is not { } binding) return;
        if (binding.Shape != shape.ToString() || binding.Second != second)
        {
            binding.Shape = shape.ToString();
            binding.Second = second;
            binding.Units = 1;
            binding.Reverse = false;
            persistPreferences?.Invoke();
        }
        gizmoField = null;
    }
}
