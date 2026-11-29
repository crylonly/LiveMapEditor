using System.Globalization;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Monocle;

namespace Celeste.Mod.LiveMapEditor;

internal sealed partial class EditorOverlay
{
    public EnvironmentPreview Environment { get; } = new();
    private string[] gradeAssets = [];
    private string gradeQuery = "";
    private int gradeOffset;
    private static Rectangle EnvironmentButton(float width) => RightToolbarButton(width, 6);
    private static Rectangle EnvironmentBox(EditorLayout layout) =>
        layout.ConstrainPopup(new((int)(layout.Frame.Width / layout.UiScale) - 191, 33, 180, 264));
    private static Rectangle EnvironmentValue(Rectangle box, int i) => new(box.Right - 53, box.Y + 51 + 22 * i, 45, 16);
    private static Rectangle EnvironmentAction(Rectangle box, int i) => new(box.X + 8 + i * 57, box.Bottom - 26, 53, 19);
    private static Rectangle EnvironmentToggle(Rectangle box, int i) => new(box.X + 8 + i * 42, box.Y + 26, 40, 17);
    private static Rectangle GradeSearch(Rectangle box) => new(box.X + 8, box.Y + 120, box.Width - 16, 16);
    private static Rectangle GradeRow(Rectangle box, int i) => new(box.X + 8, box.Y + 139 + i * 14, box.Width - 16, 14);

    private void OpenEnvironment(DecalEditor decals)
    {
        if (Environment.Open) { Environment.Close(); return; }
        if (Monocle.Engine.Scene is not Level level || decals.Document == null) return;
        ClosePopups(decals);
        Environment.Show(level, decals.Document.Environment);
        gradeAssets = GFX.ColorGrades.Textures.Keys.Order(StringComparer.OrdinalIgnoreCase).ToArray();
        gradeOffset = 0;
    }

    private string[] VisibleGrades() => gradeAssets.Where(key => key.Contains(gradeQuery, StringComparison.OrdinalIgnoreCase)).ToArray();

    private ScrollView GradeScroll(Rectangle box, int count) => RowScroll("Color grades", GradeRow(box, 0), 14, 4, count, gradeOffset);

    private float EnvironmentNumber(int i) => Environment.Level is { } level ? i switch
    {
        0 => Environment.Draft.Darkness ?? level.Lighting.Alpha,
        1 => Environment.Draft.BloomBase ?? level.Bloom.Base,
        _ => Environment.Draft.BloomStrength ?? level.Bloom.Strength
    } : 0;

    private void SetEnvironmentNumber(int i, float value)
    {
        if (!float.IsFinite(value) || value < 0 || i < 2 && value > 1) return;
        Environment.Draft = i switch
        {
            0 => Environment.Draft with { Darkness = value },
            1 => Environment.Draft with { BloomBase = value },
            _ => Environment.Draft with { BloomStrength = value }
        };
    }

    private void DrawEnvironment(EditorLayout layout, DecalEditor decals)
    {
        var box = EnvironmentBox(layout);
        UiSurface(box);
        Text(L("Environment · chapter preview"), box.X + 8, box.Y + 8, Accent, EditorTheme.Group);
        bool[] states = [Environment.Lighting, Environment.Bloom, Environment.Grade, Environment.Distortion];
        string[] switches = [L("Light"), L("Bloom"), L("Grade"), L("Distort")];
        for (int i = 0; i < 4; i++) Button(EnvironmentToggle(box, i), switches[i], states[i]);
        string[] names = [L("Darkness"), L("Bloom base"), L("Bloom strength")];
        for (int i = 0; i < names.Length; i++)
        {
            string field = "Environment/" + i;
            Rectangle value = EnvironmentValue(box, i);
            Text(names[i], box.X + 9, value.Y + 3, Muted, EditorTheme.Body);
            float raw = EnvironmentNumber(i);
            string caption = i < 2 ? $"{raw * 100:0.#}%" : raw.ToString("0.###", CultureInfo.InvariantCulture);
            bool editing = decals.EditingField(field);
            NumberBox(value, editing ? decals.FieldCaption(field) : caption, editing, i < 2 ? raw : null,
                i < 2 ? RangeHint : null, field);
        }
        var search = GradeSearch(box);
        FieldBox(search, decals.EditingField("Environment/Grades") ? decals.FieldCaption("Environment/Grades") :
            gradeQuery.Length == 0 ? L("Filter color grades") : gradeQuery, decals.EditingField("Environment/Grades"));
        string[] items = VisibleGrades();
        var scroll = GradeScroll(box, items.Length);
        int first = scroll.First;
        ClipUi(scroll.Content, () =>
        {
            for (int i = 0; i < scroll.Visible && first + i < items.Length; i++)
            {
                string key = items[first + i];
                Button(ScrollRow(scroll, GradeRow(box, i)), key, key == (Environment.Draft.Grade ?? Environment.Level?.Session.ColorGrade ?? "none"),
                    alignment: UiTextAlignment.Left);
            }
        });
        DrawScroll("Color grades", scroll);
        Draw.Rect(box.X + 8, box.Bottom - 67, box.Width - 16, 1, EditorTheme.Border);
        Text(L("Chapter defaults"), box.X + 8, box.Bottom - 59, Muted, EditorTheme.Small);
        Text(L("Triggers and room effects can override"), box.X + 8, box.Bottom - 47, Muted, EditorTheme.Small);
        Button(EnvironmentAction(box, 0), L("Apply"), !Environment.Draft.Empty);
        Button(EnvironmentAction(box, 1), L("Reset"), false);
        Button(EnvironmentAction(box, 2), L("Cancel"), false);
    }

    private void InputEnvironment(EditorLayout layout, Vector2 pixel, EditorInput input, DecalEditor decals)
    {
        Point point = Local(layout, layout.Frame, pixel);
        Rectangle box = EnvironmentBox(layout);
        if (UpdateInspectorNumber(input, pixel, layout.UiScale)) return;
        if (input.Pressed(Microsoft.Xna.Framework.Input.Keys.Escape) || input.RightPressed)
        {
            if (decals.Typing) decals.CancelText(); else Environment.Close();
            return;
        }
        if (decals.Typing) decals.UpdateText(input);
        else if (input.Held(Keys.LeftControl) || input.Held(Keys.RightControl))
        {
            if (input.Pressed(Keys.Z) || input.Pressed(Keys.Y))
            {
                if (input.Pressed(Keys.Z)) decals.Undo(); else decals.Redo();
                if (Environment.Level is { } level && decals.Document is { } document)
                {
                    Environment.Synchronize(level, document);
                    Environment.Show(level, document.Environment);
                }
                return;
            }
        }
        string[] grades = VisibleGrades();
        var scroll = GradeScroll(box, grades.Length);
        if (InputScroll("Color grades", scroll, point, input, gradeOffset, out gradeOffset, wheel: 2)) return;
        if (!input.LeftPressed) return;
        if (!box.Contains(point))
        {
            decals.CancelText();
            Environment.Close();
            return;
        }
        decals.AcceptText();
        for (int i = 0; i < 3; i++)
            if (EnvironmentValue(box, i).Contains(point))
            {
                int index = i;
                float original = EnvironmentNumber(index);
                var before = Environment.Draft;
                void Edit() => decals.FocusExternal("Environment/" + index, (EnvironmentNumber(index) * (index < 2 ? 100 : 1)).ToString("G9", CultureInfo.InvariantCulture),
                    text =>
                    {
                        if (float.TryParse(text.TrimEnd('%'), NumberStyles.Float, CultureInfo.InvariantCulture, out float value))
                            SetEnvironmentNumber(index, value / (index < 2 ? 100 : 1));
                    });
                QueueNumber(pixel, () => { }, delta => SetEnvironmentNumber(index,
                    (float)(index < 2 ? Math.Clamp(original + delta, 0, 1) : Math.Max(0, original + delta))),
                    cancel => { if (cancel) Environment.Draft = before; }, Edit, index < 2 ? .01 : .05,
                    index < 2 ? "Environment/" + index : null);
                return;
            }
        if (EnvironmentAction(box, 0).Contains(point))
        {
            if (decals.Document is { } document && Environment.Level is { } level &&
                document.CommitEnvironment(Environment.Draft))
            {
                bool overridden = Environment.Synchronize(level, document, submitting: true);
                decals.Report(overridden ? "Chapter defaults saved in memory. Room logic controls part of the live effect."
                    : L("Chapter defaults applied."));
            }
            Environment.Close();
        }
        else if (EnvironmentAction(box, 1).Contains(point)) Environment.Reset();
        else if (EnvironmentAction(box, 2).Contains(point)) Environment.Close();
        else if (EnvironmentToggle(box, 0).Contains(point)) Environment.Lighting = !Environment.Lighting;
        else if (EnvironmentToggle(box, 1).Contains(point)) Environment.Bloom = !Environment.Bloom;
        else if (EnvironmentToggle(box, 2).Contains(point)) Environment.Grade = !Environment.Grade;
        else if (EnvironmentToggle(box, 3).Contains(point)) Environment.Distortion = !Environment.Distortion;
        else if (GradeSearch(box).Contains(point))
            decals.FocusExternal("Environment/Grades", gradeQuery, value => { gradeQuery = value; gradeOffset = 0; }, live: true);
        else
        {
            for (int i = 0; scroll.Content.Contains(point) && i < scroll.Visible && scroll.First + i < grades.Length; i++)
                if (ScrollRow(scroll, GradeRow(box, i)).Contains(point)) Environment.Draft = Environment.Draft with { Grade = grades[scroll.First + i] };
        }
    }

}
