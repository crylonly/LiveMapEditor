using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Monocle;

namespace Celeste.Mod.LiveMapEditor;

internal sealed partial class EditorOverlay
{
    private static readonly string[] StyleToolLabels = ["Copy", "Delete", "Up", "Down", "FG/BG", "Hide", "Save", "Undo", "Redo"];
    private static Rectangle StyleTool(int index) => new(8 + index * 51, 6, 47, 19);
    private const int StyleFieldTop = 47, StyleRowHeight = 18;
    private readonly HashSet<Guid> closedStyleGroups = [];
    private readonly List<(StyleRow Row, Rectangle Box, Rectangle Arrow)> styleHitRows = [];
    private string styleTreeQuery = "";
    private StyleState? listedStyleState;
    private StyleLayer listedStyleLayer;
    private StyleRow[] listedStyles = [];
    private int StyleListTop => (int)MathF.Round(MathHelper.Lerp(CategoryEnd + 63, 94 + (categoryNavigationRows - 1) * 21, categoryProgress));
    private bool styleLibrary;
    private LoennField? choices;
    private bool objectPropertyPopup;
    private LoennField? multiline;
    private int optionOffset;
    private Guid? rowDrag;
    private Point? draggedAt;
    public bool StyleDragging => rowDrag != null;

    private Rectangle StyleRowBox(int width, int row) => new(7, StyleListTop + row * StyleRowHeight, width - 14, 17);
    private static int BoundedRows(float height, int start, int tail = 4) => Math.Max(0, (int)(height - start - tail) / StyleRowHeight);
    private static bool Multi(LoennField field) => field.Type is "multiline" or "textarea" or "textArea";

    private Rectangle StyleSearch(float width) => new(5, StyleListTop - 63, (int)width - 10, 16);
    private Rectangle StyleHeaderControl(float width, int i)
    {
        int count = i < 2 ? 2 : 4;
        int slot = i < 2 ? i : i - 2;
        int available = (int)width - 10;
        int x = slot * available / count, right = (slot + 1) * available / count;
        return new(5 + x, StyleListTop - (i < 2 ? 43 : 21), right - x - 2, 18);
    }

    private StyleRow[] StyleTreeRows()
    {
        if (ReferenceEquals(listedStyleState, styles.State) && listedStyleLayer == styles.Layer) return listedStyles;
        listedStyleState = styles.State;
        listedStyleLayer = styles.Layer;
        var rows = listedStyleState?.Tree(styles.Layer).ToArray() ?? [];
        var visible = new HashSet<Guid>();
        if (styleTreeQuery.Length > 0)
        {
            var parents = rows.ToDictionary(row => row.Id);
            foreach (var row in rows)
                if (styles.Label(row).Contains(styleTreeQuery, StringComparison.OrdinalIgnoreCase) ||
                    row.Element.Name.Contains(styleTreeQuery, StringComparison.OrdinalIgnoreCase))
                {
                    visible.Add(row.Id);
                    for (Guid? parent = row.GroupId; parent is { } id && visible.Add(id); parent = parents[id].GroupId) { }
                }
            return listedStyles = rows.Where(row => visible.Contains(row.Id)).ToArray();
        }
        int depth = int.MaxValue;
        var output = new List<StyleRow>();
        foreach (var row in rows)
        {
            if (row.Depth > depth) continue;
            output.Add(row);
            depth = row.IsGroup && closedStyleGroups.Contains(row.Id) ? row.Depth : int.MaxValue;
        }
        return listedStyles = output.ToArray();
    }

    private void StyleList(float width, float height, DecalEditor document)
    {
        styleHitRows.Clear();
        if (categoryProgress < .45f) return;
        float savedOpacity = chromeOpacity;
        chromeOpacity = Math.Clamp((categoryProgress - .45f) / .55f, 0, 1);
        Rectangle search = StyleSearch(width);
        bool typing = document.EditingField("StyleTree/Search");
        FieldBox(search, typing ? document.FieldCaption("StyleTree/Search") :
            styleTreeQuery.Length == 0 ? L("Search stylegrounds…") : styleTreeQuery, typing);
        for (int i = 0; i < 2; i++)
        {
            Rectangle box = StyleHeaderControl(width, i);
            bool active = (int)styles.Layer == i;
            Button(box, i == 0 ? L("BG") : L("FG"), active, font: EditorTheme.Small);
            if (PointOver(box)) TooltipAt(box, i == 0 ? L("Background stylegrounds") : L("Foreground stylegrounds"));
        }
        IconButton(StyleHeaderControl(width, 2), EditorIcon.Library, L("New Apply group"), false);
        IconButton(StyleHeaderControl(width, 3), EditorIcon.Link, L("Group selected siblings"), false, styles.Selected != null);
        IconButton(StyleHeaderControl(width, 4), EditorIcon.Unlink, styles.Row?.IsGroup == true ? L("Dissolve empty-attribute group") : L("Move out of group"),
            false, styles.Row is { } item && (item.IsGroup || item.GroupId.HasValue));
        IconButton(StyleHeaderControl(width, 5), EditorIcon.Star, L("Solo selected group or effect"), false, styles.Selected != null);
        chromeOpacity = savedOpacity;

        StyleRow[] rows = StyleTreeRows();
        var scroll = StyleTreeView(width, height, rows.Length);
        ClipUi(scroll.Content, () =>
        {
            for (int i = 0; i < scroll.Visible && i + scroll.First < rows.Length; i++)
            {
                var row = rows[i + scroll.First];
                Rectangle target = StyleRowBox((int)width, i + scroll.First);
                string key = row.Id.ToString("N");
                int y = (int)MathF.Round(StepControl(Rectangle.Empty, "style-tree-row", new(0, target.Y, 0, 0), .15f, key).Y) - scroll.Offset;
                Rectangle rect = new(target.X, y, scroll.Content.Width, target.Height);
                if (!scroll.Content.Intersects(rect)) continue;
                int indentation = Math.Min(7 * row.Depth, Math.Max(0, rect.Width - 31));
                Rectangle arrow = row.IsGroup ? new(rect.X + indentation, y, 11, rect.Height) : Rectangle.Empty;
                var name = StyleCaption(row);
                var tint = styles.Selection.Contains(row.Id) || styles.Selected == row.Id ? EditorTheme.Selected :
                    PointOver(rect) ? EditorTheme.Hover : Color.Transparent;
                Color fill = ControlColor(Rectangle.Empty, "style-selection", tint, .12f, key);
                if (fill.A > 0) EditorTheme.Surface(rect, fill);
                int icon = rect.X + indentation + (row.IsGroup ? 12 : 2);
                if (row.IsGroup) DrawDisclosure(arrow.Center.ToVector2(), !closedStyleGroups.Contains(row.Id) || styleTreeQuery.Length > 0, key);
                EditorIcons.DrawAt(row.IsGroup ? EditorIcon.Library : EditorIcon.Style, new(icon + 5, rect.Center.Y),
                    styles.Status(row) == "Hidden" ? EditorTheme.Disabled : EditorTheme.Muted, size: 9);
                Text(Trim(name, rect.Right - icon - 13, EditorTheme.Body), icon + 12, y + 3, EditorTheme.Text, EditorTheme.Body);
                if (PointOver(rect))
                {
                    TooltipAt(rect, name + (rowDrag.HasValue && row.IsGroup ? L(" · Drop in center to nest") : ""));
                    if (rowDrag is { } moving && moving != row.Id && draggedAt is { } click &&
                        Math.Abs(LocalPointY() - click.Y) > 4)
                        Draw.Rect(rect.X, row.IsGroup && LocalPointY() > rect.Y + 4 ? rect.Bottom - 1 : rect.Y, rect.Width, 1, Accent);
                }
                styleHitRows.Add((row, Rectangle.Intersect(rect, scroll.Content), Rectangle.Intersect(arrow, scroll.Content)));
            }
        });
        DrawScroll("Stylegrounds list", scroll);
        if (rows.Length == 0) Text(L("No stylegrounds"), 8, StyleListTop + 5, Muted, EditorTheme.Small);

        float LocalPointY() => (hoverMouse.Y - hoverPanel.Y) / hoverScale;
    }

    private ScrollView StyleTreeView(float width, float height, int count) =>
        RowScroll("Stylegrounds list", StyleRowBox((int)width, 0), StyleRowHeight, BoundedRows(height, StyleListTop), count, styles.ListScroll);

    private void StyleProperties(float width, float height, DecalEditor document)
    {
        if (styles.Row is not { } style) return;
        Text(Trim(StyleCaption(style), width - 14, 0.18f), 7, 9, Accent, 0.18f);
        DrawInspectorSearch(width, document);
        RenderFieldRows(width, height, styles.Fields(), styles.FieldScroll, document, "Style/", styles.GetValue);
    }

    private void RenderFieldRows(float width, float height, IReadOnlyList<LoennField> fields, int scroll,
        DecalEditor document, string prefix, Func<LoennField, object?> valueFor, int top = StyleFieldTop)
    {
        var scrollView = MetadataView(width, height, top, scroll, prefix, FieldGroups(fields, prefix));
        ClipUi(scrollView.Content, () =>
        {
            foreach (var row in MetadataRows(width, height, top, scroll, prefix, fields))
            {
                if (row.Group is { } group)
                {
                    DrawGroup(row.Bounds, group, !collapsedInspector.Contains(prefix + group) || inspectorSearch.Length > 0, prefix + group);
                    continue;
                }
                if (row.Field is not { } field) continue;
                Rectangle box = MetadataValue(row.Bounds);
                object? raw = valueFor(field);
                string? value = raw == null ? null : LoennDefinitions.Text(raw);
                bool typing = document.EditingField(prefix + field.Name);
                bool hasSwatch = field.Type == "color";
                bool ranged = InspectorNumber.Range(field, out double min, out double max);
                double? fraction = null;
                Rectangle control = SwatchAccessory(row.Bounds);
                if (InspectorNumber.Supports(field) && InspectorNumber.Read(raw, out double number))
                {
                    value = field.Type == "alpha" ? InspectorNumber.Caption(number * 100) + "%" : InspectorNumber.Caption(number);
                    if (ranged) fraction = (number - min) / (max - min);
                }
                bool canBind = prefix == "Object/" && CanBindGizmo(field);
                if (canBind) box.Width -= 17;
                if (hasSwatch) box.Width -= control.Width + 1;
                string text = typing ? document.FieldCaption(prefix + field.Name).Replace('\n', ' ')
                    : value?.Replace('\n', ' ') ?? "—";
                bool modified = prefix == "Style/" ? styles.Modified(field) : objects.Modified(field);
                bool placement = prefix == "Style/" ? styles.HasPlacementDefault(field) : objects.HasPlacementDefault(field);
                Rectangle label = new(row.Bounds.X, box.Y, Math.Max(0, box.X - row.Bounds.X - 4), box.Height);
                if (field.Description is { Length: > 0 } description && PointOver(label)) TooltipAt(label, description);
                Text(Trim(field.Name, label.Width, EditorTheme.Small), row.Bounds.X, box.Y + 4,
                    prefix == "Object/" && hoveredGizmo == field.Name && PropertyBinding(field.Name) is { } highlight
                        ? BindingColor(highlight) : modified ? Accent : Muted, EditorTheme.Small);
                Guid? subject = prefix == "Object/" ? objects.Selected?.Key : styles.Selected;
                string identity = $"{prefix}{subject}/{field.Name}";
                if (field.Type == "boolean" && field.Options.Length == 0 && raw is bool flag)
                    PropertySwitch(box, flag, identity);
                else if (field.Options.Length > 0 && !typing)
                    Button(box, text, choices?.Name == field.Name && objectPropertyPopup == (prefix == "Object/"),
                        identity: identity, alignment: UiTextAlignment.Left, trailingIcon: EditorIcon.Chevron);
                else NumberBox(box, text, typing, fraction, ranged ? RangeHint : null, identity);
                if (canBind) DrawGizmoIcon(GizmoEntry(row.Bounds), field);
                if (modified || placement)
                    IconButton(MetadataReset(row.Bounds), EditorIcon.Reset,
                        placement ? L("Restore session value · Alt: placement default") : L("Restore session value"));
                if (hasSwatch) HoverControl(control);
                if (hasSwatch)
                    DrawSwatch(control, Calc.HexToColorWithAlpha(value ?? "FFFFFF"));
            }
        });
        DrawScroll(prefix + " inspector", scrollView);
    }

    private static Rectangle SwatchAccessory(Rectangle row)
    {
        Rectangle box = MetadataValue(row);
        return new(box.Right - 15, box.Y + 1, 15, box.Height - 2);
    }

    private string StyleCaption(StyleRow row) => row.IsGroup && string.IsNullOrWhiteSpace(row.Element.Attr("_name", ""))
        ? L("Apply group") : styles.Label(row);

    private static string FormatPercentage(double alpha) =>
        (alpha * 100).ToString("G17", System.Globalization.CultureInfo.InvariantCulture);

    private static void EditPercentage(DecalEditor document, string prefix, LoennField field, double alpha, Action<object> apply)
    {
        document.FocusExternal(prefix + field.Name, FormatPercentage(alpha), text =>
        {
            if (double.TryParse(text.Trim().TrimEnd('%'), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out double percent) &&
                InspectorNumber.TryValue(field, percent / 100, out var value)) apply(value);
        });
    }

    private bool ClickStyles(EditorLayout layout, Vector2 pixel, DecalEditor document)
    {
        if (EditorLayout.Contains(layout.Left, pixel))
        {
            Point p = Local(layout, layout.Left, pixel);
            if (categoryProgress >= .86f)
            {
                float width = layout.Left.Width / layout.UiScale;
                if (StyleSearch(width).Contains(p))
                {
                    document.FocusExternal("StyleTree/Search", styleTreeQuery, value =>
                    {
                        styleTreeQuery = value;
                        listedStyleState = null;
                        styles.ListScroll = 0;
                    }, live: true);
                    return true;
                }
                for (int i = 0; i < 6; i++)
                    if (StyleHeaderControl(width, i).Contains(p))
                    {
                        switch (i)
                        {
                            case 0: styles.SetLayer(StyleLayer.Background); break;
                            case 1: styles.SetLayer(StyleLayer.Foreground); break;
                            case 2: styles.CreateGroup(); break;
                            case 3: styles.GroupSelection(); break;
                            case 4: if (styles.Row?.IsGroup == true) styles.DissolveGroup(); else styles.Outdent(); break;
                            case 5: styles.Solo(); break;
                        }
                        return true;
                    }
            }
            if (p.Y < StyleListTop) return false;
            if (styles.LayerEditable && styleHitRows.LastOrDefault(entry => entry.Box.Contains(p)) is { Row: { } treeRow } hit)
            {
                if (treeRow.IsGroup && hit.Arrow.Contains(p) && styleTreeQuery.Length == 0)
                {
                    if (!closedStyleGroups.Add(treeRow.Id)) closedStyleGroups.Remove(treeRow.Id);
                    listedStyleState = null;
                    return true;
                }
                bool extend = chromeInput?.Held(Keys.LeftShift) == true || chromeInput?.Held(Keys.RightShift) == true;
                styles.SelectTree(treeRow.Id, extend, preserve: true);
                if (!extend)
                {
                    rowDrag = treeRow.Id;
                    draggedAt = p;
                }
            }
            return true;
        }
        if (!EditorLayout.Contains(layout.Right, pixel)) return false;
        Point right = Local(layout, layout.Right, pixel);
        if (StartInspectorSearch(layout.Right.Width / layout.UiScale, right, document)) return true;
        var row = MetadataAt(layout, right, StyleFieldTop, styles.FieldScroll, "Style/", styles.Fields());
        if (ClickMetadataHeader("Style/", row, right) || row.Field is not { } field) return true;
        if (MetadataReset(row.Bounds).Contains(right))
        {
            bool placement = chromeInput?.Held(Keys.LeftAlt) == true || chromeInput?.Held(Keys.RightAlt) == true;
            if (styles.Modified(field) || placement) styles.ResetField(field, placement);
            return true;
        }
        if (!MetadataValue(row.Bounds).Contains(right)) return true;
        if (field.Type == "boolean" && field.Options.Length == 0 && styles.GetValue(field) is bool flag)
            styles.SetValue(field, !flag);
        else if (field.Options.Length > 0)
        {
            choices = field;
            objectPropertyPopup = false;
            optionOffset = 0;
        }
        else if (field.Type == "color")
            styles.OpenPalette(field);
        else if (InspectorNumber.Supports(field) && InspectorNumber.Read(styles.GetValue(field), out double original))
            QueueNumber(pixel, () => { }, delta =>
            {
                if (InspectorNumber.TryValue(field, original + delta, out var value)) styles.SetValue(field, value, duringGesture: true);
            }, cancel => { if (cancel) styles.CancelGesture(); else styles.CommitGesture(); },
                () => { if (field.Type == "alpha") EditPercentage(document, "Style/", field, original, value => styles.SetValue(field, value));
                    else styles.EditText(field); }, InspectorNumber.Step(field),
                InspectorNumber.Range(field, out _, out _) ? $"Style/{styles.Selected}/{field.Name}" : null);
        else if (Multi(field))
        {
            multiline = field;
            objectPropertyPopup = false;
            styles.EditText(field);
        }
        else styles.EditText(field);
        return true;
    }

    private LoennField? FieldAt(EditorLayout layout, Point p)
    {
        return MetadataAt(layout, p, StyleFieldTop, styles.FieldScroll, "Style/", styles.Fields()).Field;
    }

    private StyleRow? StyleAt(EditorLayout layout, Point p)
    {
        return styleHitRows.LastOrDefault(entry => entry.Box.Contains(p)).Row;
    }

    public bool UpdateStylePointer(EditorLayout layout, Vector2 pixel, EditorInput input)
    {
        if (rowDrag is { } row && !input.LeftHeld)
        {
            Point p = Local(layout, layout.Left, pixel);
            if (draggedAt is { } start && Math.Abs(start.Y - p.Y) > 4 &&
                EditorLayout.Contains(layout.Left, pixel) && p.Y >= StyleListTop)
            {
                var hit = styleHitRows.LastOrDefault(entry => entry.Box.Contains(p));
                bool inside = hit.Row?.IsGroup == true && p.Y >= hit.Box.Y + 4;
                styles.Reorder(row, hit.Row?.Id, inside);
                if (inside && hit.Row is { } group) { closedStyleGroups.Remove(group.Id); listedStyleState = null; }
            }
            rowDrag = null;
            draggedAt = null;
        }
        if (StyleDragging || input.WheelSteps == 0 && !input.LeftPressed && !input.LeftHeld) return false;
        if (preferences?.LeftPanelOpen == true && !layout.Left.IsEmpty)
        {
            var list = StyleTreeView(layout.Left.Width / layout.UiScale, layout.Left.Height / layout.UiScale, StyleTreeRows().Length);
            if (InputScroll("Stylegrounds list", list, Local(layout, layout.Left, pixel), input, styles.ListScroll, out int next))
            { styles.ListScroll = next; return true; }
        }
        if (preferences?.RightPanelOpen != true || layout.Right.IsEmpty || styles.Row == null) return false;
        var inspector = MetadataView(layout.Right.Width / layout.UiScale, layout.Right.Height / layout.UiScale,
            StyleFieldTop, styles.FieldScroll, "Style/", FieldGroups(styles.Fields(), "Style/"));
        if (!InputScroll("Style/ inspector", inspector, Local(layout, layout.Right, pixel), input, styles.FieldScroll, out int offset))
            return false;
        styles.FieldScroll = offset;
        return true;
    }

    private void CloseStyleControls()
    {
        choices = null;
        multiline = null;
        rowDrag = null;
        draggedAt = null;
    }

    private Rectangle StylePopup(EditorLayout layout) =>
        layout.ConstrainPopup(new((int)(layout.Frame.Width / layout.UiScale) - 295, 62, 278, 231));
    private static Rectangle ChoiceRow(Rectangle body, int index) => new(body.X + 9, body.Y + 32 + index * 18, body.Width - 18, 17);

    private void InputStylePopup(EditorLayout layout, Vector2 pixel, EditorInput input, DecalEditor document)
    {
        if (input.Pressed(Keys.Escape) || input.RightPressed)
        {
            bool editingText = document.Typing;
            document.CancelText();
            if (input.Pressed(Keys.Escape) && editingText && choices != null) return;
            CloseStyleControls();
            return;
        }
        Point p = Local(layout, layout.Frame, pixel);
        Rectangle body = StylePopup(layout);
        if (multiline != null)
        {
            document.UpdateText(input);
            if (!document.Typing) multiline = null;
            else if (input.LeftPressed && new Rectangle(body.Right - 69, body.Bottom - 23, 60, 17).Contains(p))
            { document.AcceptText(); multiline = null; }
            return;
        }
        if (choices is not { } field) return;
        int count = field.Options.Length + (field.Editable ? 1 : 0);
        var scroll = RowScroll("Inspector choices", ChoiceRow(body, 0), 18, 10, count, optionOffset);
        if (InputScroll("Inspector choices", scroll, p, input, optionOffset, out optionOffset)) return;
        if (!input.LeftPressed) return;
        if (!body.Contains(p)) { choices = null; return; }
        for (int i = 0; scroll.Content.Contains(p) && i < scroll.Visible && i + scroll.First < count; i++)
            if (ScrollRow(scroll, ChoiceRow(body, i)).Contains(p))
            {
                int index = scroll.First + i;
                if (index == field.Options.Length)
                {
                    if (objectPropertyPopup) objects.Edit(field); else styles.EditText(field);
                }
                else if (objectPropertyPopup) objects.Set(field, field.Options[index].Value);
                else styles.SetValue(field, field.Options[index].Value);
                choices = null;
                break;
            }
    }

    private void RenderStylePopup(EditorLayout layout, DecalEditor document)
    {
        Rectangle body = StylePopup(layout);
        UiSurface(body);
        if (multiline is { } field)
        {
            Text(field.Name + L("  Ctrl+Enter confirms"), body.X + 9, body.Y + 8, Accent, 0.18f);
            string[] lines = document.FieldCaption((objectPropertyPopup ? "Object/" : "Style/") + field.Name).Split('\n');
            int first = Math.Max(0, Array.FindIndex(lines, line => line.Contains('|')) - 8);
            for (int i = first; i < Math.Min(first + 10, lines.Length); i++)
                Text(Trim(lines[i], body.Width - 18, 0.17f), body.X + 9, body.Y + 34 + (i - first) * 16, Color.White, 0.17f);
            Button(new Rectangle(body.Right - 69, body.Bottom - 23, 60, 17), L("Apply"), true);
        }
        else if (choices is { } choice)
        {
            Text(Trim(choice.Description ?? choice.Name, body.Width - 18, 0.18f), body.X + 9, body.Y + 8, Accent, 0.18f);
            int count = choice.Options.Length + (choice.Editable ? 1 : 0);
            var scroll = RowScroll("Inspector choices", ChoiceRow(body, 0), 18, 10, count, optionOffset);
            ClipUi(scroll.Content, () =>
            {
                for (int i = 0; i < scroll.Visible && scroll.First + i < count; i++)
                {
                    int index = scroll.First + i;
                    string title = index == choice.Options.Length ? L("Custom value") : choice.Options[index].Label;
                    Button(ScrollRow(scroll, ChoiceRow(body, i)), title,
                        index < choice.Options.Length && Equals(styles.GetValue(choice), choice.Options[index].Value),
                        alignment: UiTextAlignment.Left);
                }
            });
            DrawScroll("Inspector choices", scroll);
        }
    }

    private void InputStyleLibrary(LibraryLayout lib, Point p, EditorInput input, DecalEditor document)
    {
        document.UpdateText(input);
        string[] sources = ["", ..styles.Sources];
        var gallery = GalleryView(lib, styles.Assets.Count, styles.CatalogScroll);
        var tree = DirectoryView(lib, sources.Length, styles.SourceScroll);
        if (InputScroll(GalleryKey, gallery, p, input, styles.CatalogScroll, out int next)) { styles.CatalogScroll = next; return; }
        if (InputScroll(TreeKey, tree, p, input, styles.SourceScroll, out next)) { styles.SourceScroll = next; return; }
        lib = lib with { GalleryOffset = gallery.Remainder, TreeOffset = tree.Remainder };
        if (!input.LeftPressed) return;
        if (lib.Search.Contains(p))
        {
            document.FocusExternal("Style search", styles.Search, value => { styles.Search = value; styles.Filter(); }, live: true);
            return;
        }
        document.AcceptText();
        if (tree.Content.Contains(p))
        {
            int index = (tree.Offset + p.Y - lib.Tree.Y) / 18;
            if (index < sources.Length)
            {
                styles.Source = sources[index];
                styles.Filter();
            }
        }
        else if (gallery.Content.Contains(p))
        {
            int first = gallery.First * lib.Columns;
            for (int i = 0; i < lib.Columns * gallery.Visible && i + first < styles.Assets.Count; i++)
                if (lib.Tile(i).Contains(p))
                {
                    StyleAsset asset = styles.Assets[i + first];
                    if (FavoriteClick(document, lib.Tile(i), p, MaterialKey.Style(asset), asset.Label)) return;
                    styles.Add(asset);
                    if (!libraryPinned) CloseLibrary(document);
                    break;
                }
        }
    }

    private void RenderStyleGallery(EditorLayout layout, LibraryLayout lib, DecalEditor document)
    {
        Text(L("Stylegrounds"), lib.Tree.X, lib.Frame.Y + 11, Accent);
        bool search = document.EditingField("Style search");
        FieldBox(lib.Search, search ? document.FieldCaption("Style search") : styles.Search.Length > 0 ? styles.Search : L("Search backgrounds"), search);
        string[] sources = ["", ..styles.Sources];
        var tree = DirectoryView(lib, sources.Length, styles.SourceScroll);
        var gallery = GalleryView(lib, styles.Assets.Count, styles.CatalogScroll);
        lib = lib with { GalleryOffset = gallery.Remainder, TreeOffset = tree.Remainder };
        ClipUi(tree.Content, () =>
        {
            for (int i = 0; i < tree.Visible && tree.First + i < sources.Length; i++)
            {
                string source = sources[tree.First + i];
                Rectangle rect = lib.FolderRow(i);
                Button(rect, source == "" ? L("All sources") : source, styles.Source == source, alignment: UiTextAlignment.Left);
            }
        });
        DrawScroll(TreeKey, tree);
        int first = gallery.First * lib.Columns;
        string? footer = null;
        ClipUi(gallery.Content, () =>
        {
            for (int i = 0; i < lib.Columns * gallery.Visible && i + first < styles.Assets.Count; i++)
            {
                var asset = styles.Assets[i + first];
                Rectangle rect = lib.Tile(i);
                MaterialCard(lib, rect, asset.Label, asset.Definition.Name, asset.Source,
                    asset.Placement.Description ?? asset.Definition.Description, asset.Texture, EditorIcon.Style, false);
                FavoriteButton(document, rect, MaterialKey.Style(asset));
                MarkLocated(rect, MaterialKey.Style(asset));
                if (PointOver(rect)) footer = $"{asset.Label}  •  {asset.Source}";
            }
        });
        DrawScroll(GalleryKey, gallery);
        ShowLibraryHoverFooter(lib, footer);
        if (styles.Loading) Text(L("Reading Loenn definitions..."), lib.Gallery.X, lib.Gallery.Y + 2, Muted, 0.16f);
        else if (styles.Assets.Count == 0) Text(L("No matching backgrounds"), lib.Gallery.X, lib.Gallery.Y + 2, Muted, 0.16f);
        if (styles.Diagnostics.Count > 0)
            Text(F($"{styles.Diagnostics.Count} plugin diagnostics in log"), lib.Tree.X, lib.Tree.Bottom - 11, Muted, 0.13f);
    }

}
