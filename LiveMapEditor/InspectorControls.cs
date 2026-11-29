using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Monocle;

namespace Celeste.Mod.LiveMapEditor;

internal sealed partial class EditorOverlay
{
    private sealed record NumberGesture(Vector2 Start, Action Begin, Action<double> Update,
        Action<bool> End, Action Edit, double Step, string? ClickKey, bool Depth);
    private NumberGesture? numberGesture;
    private bool numberDragging;
    private float numberX, uiClock;
    private double numberOffset;
    private (string Key, Vector2 Pixel, float Time)? lastNumberClick;
    private const string DepthHint = "Drag · Shift 1 · normal 10 · Ctrl 100 · Ctrl+Shift 1000 / px · Double-click to type";
    private const string RangeHint = "Drag to change · Shift fine adjust · Double-click to type";
    private static bool Shift(EditorInput input) => input.Held(Keys.LeftShift) || input.Held(Keys.RightShift);
    private static double DepthStep(EditorInput input) =>
        input.Held(Keys.LeftControl) || input.Held(Keys.RightControl) ? (Shift(input) ? 1000 : 100) : (Shift(input) ? 1 : 10);

    private bool DoubleNumberClick(string key, Vector2 pixel, float scale)
    {
        bool matches = lastNumberClick is { } last && last.Key == key && uiClock - last.Time <= .36f &&
            Vector2.DistanceSquared(last.Pixel, pixel) <= MathF.Pow(5 * Math.Max(1, scale), 2);
        lastNumberClick = matches ? null : (key, pixel, uiClock);
        return matches;
    }
    private readonly HashSet<string> collapsedInspector = new(StringComparer.Ordinal);
    private string inspectorSearch = "";
    private int decalInspectorScroll;
    private readonly record struct InspectorField(string Name, Rectangle Value, Rectangle Reset, bool Changed, string Label);
    private static Rectangle SearchInspector(float width) => new(7, 24, (int)width - 14, 16);
    private static Rectangle ClearInspector(Rectangle search) => new(search.Right - 17, search.Y, 17, search.Height);
    private static Rectangle InspectorGroup(float width, int y) => new(7, y, (int)width - 14, 15);

    private void DrawInspectorSearch(float width, DecalEditor editor)
    {
        string value = editor.EditingField("Inspector/Search") ? editor.FieldCaption("Inspector/Search") : inspectorSearch;
        Rectangle box = SearchInspector(width);
        Rectangle clear = ClearInspector(box);
        if (inspectorSearch.Length > 0) box.Width -= clear.Width;
        FieldBox(box, "", editor.EditingField("Inspector/Search"));
        EditorIcons.DrawAt(EditorIcon.Search, new Vector2(box.X + 9, box.Center.Y), Muted);
        Text(Trim(value.Length == 0 ? L("Search properties...") : value, box.Width - 21, EditorTheme.Small),
            box.X + 18, box.Y + 4, editor.EditingField("Inspector/Search") ? Accent : Muted, EditorTheme.Small);
        if (inspectorSearch.Length > 0) IconButton(clear, EditorIcon.Close, L("Clear property filter"));
    }

    private bool StartInspectorSearch(float width, Point point, DecalEditor editor)
    {
        Rectangle box = SearchInspector(width);
        if (!box.Contains(point)) return false;
        if (inspectorSearch.Length > 0 && ClearInspector(box).Contains(point))
        {
            editor.CancelText();
            SetInspectorQuery("");
        }
        else editor.FocusExternal("Inspector/Search", inspectorSearch, SetInspectorQuery, live: true);
        return true;
    }

    private void SetInspectorQuery(string value)
    {
        string query = value.Trim();
        if (inspectorSearch == query) return;
        inspectorSearch = query;
        decalInspectorScroll = objects.FieldScroll = styles.FieldScroll = 0;
    }

    private bool MatchInspector(string name) => inspectorSearch.Length == 0 ||
        (name is "X" or "Y" or "x" or "y" ? F($"Position {name}") : name).Contains(inspectorSearch, StringComparison.OrdinalIgnoreCase);

    private void QueueNumber(Vector2 pixel, Action begin, Action<double> update, Action<bool> end, Action edit, double step, string? clickKey = null, bool depth = false)
    {
        numberGesture = new(pixel, begin, update, end, edit, step, clickKey, depth);
        numberX = pixel.X;
        numberOffset = 0;
        numberDragging = false;
    }

    public bool UpdateInspectorNumber(EditorInput input, Vector2 pixel, float scale)
    {
        if (numberGesture is not { } gesture) return false;
        if (input.Pressed(Keys.Escape) || input.RightPressed)
        {
            EndInspectorNumber(true);
            return true;
        }
        if (!input.LeftHeld)
        {
            if (!numberDragging && (gesture.ClickKey == null || DoubleNumberClick(gesture.ClickKey, pixel, scale))) gesture.Edit();
            EndInspectorNumber(false);
            return true;
        }
        float delta = (pixel.X - gesture.Start.X) / Math.Max(.5f, scale);
        if (!numberDragging && MathF.Abs(delta) >= 2.5f)
        {
            numberDragging = true;
            lastNumberClick = null;
            gesture.Begin();
        }
        if (numberDragging)
        {
            if (gesture.Depth)
            {
                numberOffset += (pixel.X - numberX) / Math.Max(.5f, scale) * DepthStep(input);
                gesture.Update(numberOffset);
            }
            else gesture.Update(delta * gesture.Step * (Shift(input) ? .2 : 1));
        }
        numberX = pixel.X;
        return true;
    }

    public void EndInspectorNumber(bool cancel)
    {
        if (numberDragging) numberGesture?.End(cancel);
        numberDragging = false;
        numberGesture = null;
    }

    private void PropertySwitch(Rectangle box, bool active, string identity)
    {
        if (PointOver(box)) TooltipAt(box, active ? L("On · click to turn off") : L("Off · click to turn on"));
        ToggleValue(box, active, identity);
    }

    private void DrawGroup(Rectangle box, string title, bool open, string key)
    {
        HoverControl(box);
        float scale = DrawControlSurface(box, open, identity: key, followsBinding: true);
        Vector2 center = new(box.X + 6, box.Center.Y);
        DrawDisclosure(ControlPosition(box, center, scale), open, key, scale);
        Vector2 label = ControlPosition(box, new(box.X + 15, box.Y + 2), scale);
        Text(L(title), label.X, label.Y, Accent * chromeOpacity, EditorTheme.Group * scale);
        Draw.Rect(box.X, box.Bottom - 1, box.Width, 1, EditorTheme.Border);
    }

    private float DisclosureContent(string key, bool open) =>
        StepControl(Rectangle.Empty, "section-size", new(open ? 1 : 0, 0, 0, 0), .18f, key).X;

    private void DrawDisclosure(Vector2 center, bool open, string key, float scale = 1)
    {
        float angle = StepControl(Rectangle.Empty, "disclosure", new(open ? MathHelper.PiOver2 : 0, 0, 0, 0), .18f, key).X;
        EditorIcons.DrawAt(EditorIcon.Chevron, center, Accent * chromeOpacity, angle, 9 * scale);
    }

    private IEnumerable<(string Title, Rectangle Header, InspectorField[] Fields)> DecalFields(float width, DecalEditor editor, int offset = 0)
    {
        (string Title, string[][] Rows)[] groups =
        [
            ("Transform", [["X", "Y"], ["Scale X", "Scale Y"], ["Rotation"]]),
            ("Appearance", [["Color"], ["Alpha"], ["Texture"]]),
            ("Placement", [["Depth"], ["Layer"]])
        ];
        int y = 47 - offset;
        foreach (var group in groups)
        {
            var rows = group.Rows.Select(row => row.Where(name => MatchInspector(name)
                && (!editor.Placing || name is not ("X" or "Y"))).ToArray()).Where(row => row.Length > 0).ToArray();
            if (rows.Length == 0) continue;
            Rectangle header = InspectorGroup(width, y);
            y += 18;
            List<InspectorField> fields = [];
            bool open = !collapsedInspector.Contains("Decal/" + group.Title) || inspectorSearch.Length != 0;
            int RowHeight(string[] row) => row.Length == 1 && row[0] == "Alpha" ? 20 : 33;
            int available = (int)MathF.Round(rows.Sum(RowHeight) * DisclosureContent("Decal/" + group.Title, open));
            int start = y;
            foreach (string[] row in rows)
            {
                int rowHeight = RowHeight(row);
                if (y - start + rowHeight > available) break;
                int column = ((int)width - 18) / row.Length;
                for (int i = 0; i < row.Length; i++)
                {
                    string name = row[i];
                    int x = 7 + i * (column + 4);
                    var box = name == "Alpha" ? new Rectangle(x + 42, y, column - 59, EditorTheme.InputHeight) :
                        new Rectangle(x, y + 12, column - 17, EditorTheme.InputHeight);
                    if (name == "Scale Y") box.Width -= 14;
                    fields.Add(new(name, box, new(box.Right + 1, box.Y, 15, box.Height), editor.Modified(name),
                        name == "X" ? L("Position X") : name == "Layer" ? "Layer" : name));
                }
                y += rowHeight;
            }
            y = start + available;
            yield return (group.Title, header, fields.ToArray());
        }
    }

    private static Rectangle LinkScaleButton(InspectorField field) => new(field.Reset.Right + 1, field.Value.Y, 13, field.Value.Height);

    private void DrawDecalInspector(float width, float height, DecalEditor editor)
    {
        Text(editor.Placing ? L("Placement preview") : editor.Selection.Count == 0 ? L("Select a decal") : F($"{editor.Selection.Count} selected"),
            7, 6, EditorTheme.Text, EditorTheme.Group);
        if (!editor.HasInspectorDecal) return;
        DrawInspectorSearch(width, editor);
        if (editor.Selection.Count > 1)
            Button(new((int)width - 53, 4, 46, 15), editor.RelativeBatchValues ? L("Offset") : L("Set value"), editor.RelativeBatchValues);
        var scroll = DecalInspectorView(width, height, editor);
        ClipUi(scroll.Content, () =>
        {
            foreach (var group in DecalFields(width - ScrollGutter, editor, scroll.Offset))
            {
                if (InspectorVisible(group.Header, height)) DrawGroup(group.Header, group.Title, !collapsedInspector.Contains("Decal/" + group.Title) || inspectorSearch.Length > 0, "Decal/" + group.Title);
                foreach (var field in group.Fields)
                {
                    Rectangle box = field.Value;
                    if (!InspectorVisible(new(box.X, box.Y - 12, box.Width, box.Height + 12), height)) continue;
                    Text(L(field.Label), field.Name == "Alpha" ? box.X - 42 : box.X, box.Y + (field.Name == "Alpha" ? 4 : -11),
                        field.Changed ? Accent : Muted, EditorTheme.Small);
                    if (field.Name == "Layer")
                    {
                        for (int i = 0; i < 2; i++)
                            Button(Segmented(box, i), i == 0 ? L("FG") : L("BG"), editor.Field(field.Name) == (i == 0 ? "FG" : "BG"));
                    }
                    else if (field.Name == "Color")
                    {
                        Rectangle swatch = PropertySwatch(box);
                        if (PointOver(swatch)) HoverControl(swatch);
                        DrawSwatch(swatch, editor.Swatch);
                        box.Width -= 21;
                        DrawInspectorValue(box, field.Name, editor);
                    }
                    else DrawInspectorValue(box, field.Name, editor);
                    if (field.Changed) IconButton(field.Reset, EditorIcon.Reset, L("Restore session value"));
                    if (field.Name == "Scale Y") IconButton(LinkScaleButton(field), editor.LinkScale ? EditorIcon.Link : EditorIcon.Unlink,
                        editor.LinkScale ? L("Unlock scale ratio") : L("Link scale ratio"), editor.LinkScale);
                }
            }
        });
        DrawScroll("Decal inspector", scroll);
    }

    private void DrawInspectorValue(Rectangle box, string field, DecalEditor editor)
    {
        bool typing = editor.EditingField(field);
        string text = typing ? editor.FieldCaption(field) : editor.Field(field);
        if (field == "Alpha")
            NumberBox(box, !typing && text == "Mixed" ? L("Mixed") : text + (!typing ? "%" : ""), typing,
                double.TryParse(text, out double alpha) ? alpha / 100 : null, RangeHint,
                $"Decal/{editor.Selected.FirstOrDefault()?.Id}/{field}");
        else
        {
            if (!typing && field != "Depth" && InspectorNumber.Read(text, out double value)) text = InspectorNumber.Caption(value);
            NumberBox(box, !typing && field != "Texture" && text == "Mixed" ? L("Mixed") : text, typing,
                null, field == "Depth" ? DepthHint : null);
        }
    }

    private static Rectangle Segmented(Rectangle box, int index)
    {
        int middle = box.X + box.Width / 2;
        return index == 0 ? new(box.X, box.Y, Math.Max(0, middle - box.X - 1), box.Height) :
            new(middle, box.Y, box.Right - middle, box.Height);
    }
    private static bool InspectorVisible(Rectangle rect, float height) => rect.Bottom > 43 && rect.Y < height - 4;

    private readonly record struct MetadataRow(string? Group, LoennField? Field, Rectangle Bounds, bool Interactive = true);

    private IReadOnlyList<(string? Group, LoennField? Field)> FieldGroups(IReadOnlyList<LoennField> fields, string prefix)
    {
        var result = new List<(string?, LoennField?)>();
        IEnumerable<LoennField> filtered = fields.Where(field => MatchInspector(field.Name));
        var groups = filtered.GroupBy(field => prefix == "Object/" && field.Name is "x" or "y" or "width" or "height"
            ? "Geometry" : "Properties");
        foreach (var group in groups)
        {
            result.Add((group.Key, null));
            if (!collapsedInspector.Contains(prefix + group.Key) || inspectorSearch.Length > 0)
                result.AddRange(group.Select(field => ((string?)null, (LoennField?)field)));
        }
        return result;
    }

    private IEnumerable<MetadataRow> MetadataRows(float width, float height, int top, int scroll, string prefix,
        IReadOnlyList<LoennField> fields)
    {
        var rows = FieldGroups(fields, prefix);
        int y = top - MetadataView(width, height, top, scroll, prefix, rows).Offset;
        var groups = fields.Where(field => MatchInspector(field.Name)).GroupBy(field =>
            prefix == "Object/" && field.Name is "x" or "y" or "width" or "height" ? "Geometry" : "Properties");
        foreach (var group in groups)
        {
            if (y >= height - 4) yield break;
            if (y + MetadataHeight > top) yield return new(group.Key, null, new(7, y, (int)width - 14 - ScrollGutter, MetadataHeight - 2));
            y += MetadataHeight;
            bool open = !collapsedInspector.Contains(prefix + group.Key) || inspectorSearch.Length > 0;
            int allocated = (int)MathF.Round(group.Count() * MetadataHeight * DisclosureContent(prefix + group.Key, open));
            int start = y;
            foreach (var field in group)
            {
                if (y - start + MetadataHeight > allocated) break;
                if (y >= height - 4) yield break;
                if (y + MetadataHeight > top) yield return new(null, field, new(7, y, (int)width - 14 - ScrollGutter, MetadataHeight - 2), open);
                y += MetadataHeight;
            }
            y = start + allocated;
        }
    }

    private const int MetadataHeight = StyleRowHeight;

    private static int MetadataScrollLimit(float height, int top, IReadOnlyList<(string? Group, LoennField? Field)> rows)
    {
        int index = rows.Count;
        float space = height - top - 4;
        while (index > 0 && space >= MetadataHeight)
        { space -= MetadataHeight; index--; }
        return Math.Min(index, Math.Max(0, rows.Count - 1));
    }

    private static Rectangle MetadataValue(Rectangle row)
    {
        int labelWidth = Math.Min(65, row.Width * 38 / 100);
        return new(row.X + labelWidth, row.Y, Math.Max(1, row.Width - labelWidth - 18), Math.Min(row.Height, EditorTheme.InputHeight));
    }
    private static Rectangle MetadataReset(Rectangle row) => new(row.Right - 16, row.Y, 16, Math.Min(row.Height, EditorTheme.InputHeight));

    private bool ClickMetadataHeader(string prefix, MetadataRow row, Point point)
    {
        if (row.Group is not { } group || !row.Bounds.Contains(point)) return false;
        if (!collapsedInspector.Add(prefix + group)) collapsedInspector.Remove(prefix + group);
        return true;
    }

    private static Rectangle InspectorArea(float width, float height, int top) =>
        new(7, top, Math.Max(0, (int)width - 14), Math.Max(0, (int)height - top - 4));

    private ScrollView MetadataView(float width, float height, int top, int target, string prefix,
        IReadOnlyList<(string? Group, LoennField? Field)> rows) =>
        ReadScroll(prefix + " inspector", InspectorArea(width, height, top),
            MetadataScrollLimit(height, top, rows), MetadataHeight, target);

    private MetadataRow MetadataAt(EditorLayout layout, Point point, int top, int scroll, string prefix, IReadOnlyList<LoennField> fields)
    {
        float width = layout.Right.Width / layout.UiScale, height = layout.Right.Height / layout.UiScale;
        return InspectorArea(width - ScrollGutter, height, top).Contains(point)
            ? MetadataRows(width, height, top, scroll, prefix, fields).FirstOrDefault(row => row.Interactive && row.Bounds.Contains(point))
            : default;
    }

    private ScrollView DecalInspectorView(float width, float height, DecalEditor editor)
    {
        int end = DecalFields(width - ScrollGutter, editor).SelectMany(group => group.Fields.Select(field => field.Value.Bottom)
            .Append(group.Header.Bottom)).DefaultIfEmpty(0).Max();
        return ReadScroll("Decal inspector", InspectorArea(width, height, 43), end - (int)height + 7, 1, decalInspectorScroll);
    }

    public bool ScrollDecalInspector(EditorLayout layout, Vector2 pixel, EditorInput input, DecalEditor editor)
    {
        if (!editor.HasInspectorDecal || layout.Right.IsEmpty) return false;
        var view = DecalInspectorView(layout.Right.Width / layout.UiScale, layout.Right.Height / layout.UiScale, editor);
        return InputScroll("Decal inspector", view, Local(layout, layout.Right, pixel), input, decalInspectorScroll,
            out decalInspectorScroll, wheel: 31);
    }

    private bool ClickDecalInspector(EditorLayout layout, Vector2 pixel, DecalEditor editor)
    {
        if (!editor.HasInspectorDecal) return true;
        Point point = Local(layout, layout.Right, pixel);
        float width = layout.Right.Width / layout.UiScale;
        float height = layout.Right.Height / layout.UiScale;
        if (StartInspectorSearch(width, point, editor)) return true;
        if (editor.Selection.Count > 1 && new Rectangle((int)width - 53, 4, 46, 15).Contains(point))
        {
            editor.ToggleBatchValues();
            return true;
        }
        var scroll = DecalInspectorView(width, height, editor);
        if (!scroll.Content.Contains(point)) return true;
        foreach (var group in DecalFields(width - ScrollGutter, editor, scroll.Offset))
        {
            if (InspectorVisible(group.Header, height) && group.Header.Contains(point))
            {
                string key = "Decal/" + group.Title;
                if (!collapsedInspector.Add(key)) collapsedInspector.Remove(key);
                return true;
            }
            if (collapsedInspector.Contains("Decal/" + group.Title) && inspectorSearch.Length == 0) continue;
            foreach (var field in group.Fields)
            {
                if (!InspectorVisible(new(field.Value.X, field.Value.Y - 12, field.Value.Width, field.Value.Height + 12), height)) continue;
                if (field.Changed && field.Reset.Contains(point)) { editor.ResetField(field.Name); return true; }
                if (field.Name == "Scale Y" && LinkScaleButton(field).Contains(point))
                { editor.LinkScale = !editor.LinkScale; return true; }
                if (!field.Value.Contains(point)) continue;
                if (field.Name == "Layer")
                {
                    if (Segmented(field.Value, 0).Contains(point)) editor.MoveSelectionToLayer(DecalLayer.Foreground);
                    else if (Segmented(field.Value, 1).Contains(point)) editor.MoveSelectionToLayer(DecalLayer.Background);
                }
                else if (field.Name == "Color" && PropertySwatch(field.Value).Contains(point)) editor.OpenPalette();
                else if (field.Name is "X" or "Y" or "Scale X" or "Scale Y" or "Rotation" or "Depth" or "Alpha")
                    QueueNumber(pixel, editor.BeginNumeric, value => editor.DragNumeric(field.Name, value),
                        editor.EndNumeric, () => editor.Focus(field.Name), field.Name.StartsWith("Scale", StringComparison.Ordinal) ? .025 : 1,
                        field.Name is "Depth" or "Alpha" ? "Decal/" + field.Name + "/" + string.Join(",", editor.Selection) : null,
                        depth: field.Name == "Depth");
                else editor.Focus(field.Name);
                return true;
            }
        }
        return true;
    }
}
