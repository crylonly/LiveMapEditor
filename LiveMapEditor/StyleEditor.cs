using System.Globalization;
using Microsoft.Xna.Framework;
using Monocle;
using Element = Celeste.BinaryPacker.Element;

namespace Celeste.Mod.LiveMapEditor;

internal sealed record StyleAsset(LoennDefinition Definition, LoennPlacement Placement, string Source, string Label, MTexture? Texture);

internal sealed partial class StyleEditor(DecalEditor document) : IEditorPalette
{
    public bool LayerEditable { get; private set; } = true;

    public void SetLayerEditable(bool editable)
    {
        LayerEditable = editable;
        if (!editable) selected = null;
    }
    private readonly Dictionary<string, LoennDefinition> definitions = new(StringComparer.Ordinal);
    private (string Name, string? Archive, string? Folder)[] loadedMods = [];
    private Task<(LoennDefinitions Reader, LoennDefinition[] Definitions)>? parsing;
    private LoennDefinitions? parser;
    private IReadOnlyList<StyleAsset> assets = [];
    private StyleState? preview;
    private (LoennField Field, object Value)? pending;
    private Guid? selected;
    private (Guid Id, MaterialKey Key)? lastMaterial;
    public MaterialKey? ActiveMaterial => lastMaterial is { } material && selected == material.Id ? material.Key : null;
    private StyleState? fieldsState;
    private Guid? fieldsId;
    private string? fieldsRoom;
    private StyleAsset[] library = [];
    private LoennField[] fields = [];
    private long diagnosticsStamp;
    private LoennField? colorField;
    private Func<LoennField, object?>? externalPaletteValue;
    private Action<LoennField, object>? externalPaletteSet;
    private object? externalPaletteDraft;
    private Level? level;
    public StyleLayer Layer { get; private set; }
    private readonly HashSet<Guid> selectedStyles = [];
    public IReadOnlySet<Guid> Selection => selectedStyles;
    public Guid? Selected => selected;
    public StyleState? State => preview ?? document.Document?.Styles;
    public StyleRow? Row => selected is { } id ? State?.Find(id) : null;
    public IReadOnlyList<StyleAsset> Assets => assets;
    public IEnumerable<StyleAsset> AllAssets => library;
    public LoennDefinition? PresetDefinition(string name) => definitions.GetValueOrDefault(name);
    public IReadOnlyList<string> Diagnostics => parser?.Diagnostics ?? [];
    public bool Loading => parsing != null;
    public string Search { get; set; } = "";
    public string Source { get; set; } = "";
    public int CatalogScroll { get; set; }
    public int SourceScroll { get; set; }
    public int ListScroll { get; set; }
    public int FieldScroll { get; set; }
    public ColorDrag Picking { get; private set; }
    public bool PaletteOpen => colorField != null;
    public bool SupportsAlpha => colorField?.Alpha == true;
    public string PaletteTitle => colorField?.Name ?? L("Styleground color");
    public float Hue { get; private set; }
    public float Saturation { get; private set; }
    public float Brightness { get; private set; }
    public Color Swatch => colorField == null ? Color.White : Calc.HexToColorWithAlpha(
        PaletteValue(colorField) is { } value ? LoennDefinitions.Text(value) : "FFFFFF");

    public void Open(Level current)
    {
        level = current;
        if (document.Document is { } map)
            document.Styles.Bind(current, map);
    }

    public void Close()
    {
        FinalizeEdit();
        level = null;
        fieldsState = null;
    }

    public void EnsureCatalog()
    {
        var installed = LoennResources.Installed();
        if (parsing != null || (parser != null && loadedMods.SequenceEqual(installed)))
            return;
        loadedMods = installed;
        parsing = Task.Run(() =>
        {
            var reader = new LoennDefinitions(new LoennResources(installed));
            return (reader, reader.Scan(LoennKind.Styleground));
        });
    }

    public void Poll()
    {
        if (parsing?.IsCompleted != true) return;
        try
        {
            (parser, var parsed) = parsing.GetAwaiter().GetResult();
            definitions.Clear();
            foreach (LoennDefinition definition in parsed)
                definitions[definition.Name] = definition;
            // Native loaders without a readable Loenn definition remain visible in the editor's diagnostics.
            foreach (string issue in parser.Diagnostics)
                Logger.Log(LogLevel.Warn, "LiveMapEditor", issue);
            BuildLibrary();
            fieldsState = null;
        }
        catch (Exception error) { document.Report("Loenn definitions: " + error.Message); }
        finally { parsing = null; }
    }

    private void BuildLibrary()
    {
        var all = new List<StyleAsset>();
        foreach (LoennDefinition definition in definitions.Values)
        {
            if (definition.Name == "parallax")
            {
                foreach (string texture in GFX.Game.Textures.Keys.Where(name =>
                    name.StartsWith("bgs/", StringComparison.OrdinalIgnoreCase) || name.StartsWith("backdrops/", StringComparison.OrdinalIgnoreCase)))
                {
                    var data = new Dictionary<string, object>(definition.Placements[0].Data) { ["texture"] = texture };
                    string source = Everest.Content.TryGet("Graphics/Atlases/Gameplay/" + texture, out ModAsset? asset)
                        ? asset.Source?.Name ?? "Celeste" : "Celeste";
                    all.Add(new(definition, new LoennPlacement(texture, data), source, texture, GFX.Game[texture]));
                }
                foreach (string texture in GFX.Misc.Textures.Keys.Where(name => name.Length > 0))
                {
                    var data = new Dictionary<string, object>(definition.Placements[0].Data) { ["texture"] = texture, ["atlas"] = "misc" };
                    all.Add(new(definition, new LoennPlacement(texture, data), "Celeste", texture, GFX.Misc[texture]));
                }
                continue;
            }
            foreach (LoennPlacement placement in definition.Placements)
            {
                string? texture = placement.Data.GetValueOrDefault("texture") as string;
                MTexture? thumbnail = texture != null && GFX.Game.Has(texture) ? GFX.Game[texture] : null;
                string label = placement.Display ?? (definition.Placements.Length == 1 ? definition.Display : placement.Name);
                all.Add(new(definition, placement, definition.Plugin.Source.Owner, label, thumbnail));
            }
        }
        library = all.OrderBy(asset => asset.Source).ThenBy(asset => asset.Label).ToArray();
        Filter();
    }

    public IEnumerable<string> Sources => library.Select(asset => asset.Source).Distinct(StringComparer.OrdinalIgnoreCase);
    public void Filter()
    {
        assets = library.Where(asset => (Source.Length == 0 || asset.Source == Source) &&
            (Search.Length == 0 || asset.Label.Contains(Search, StringComparison.OrdinalIgnoreCase) ||
             asset.Source.Contains(Search, StringComparison.OrdinalIgnoreCase) ||
             asset.Definition.Name.Contains(Search, StringComparison.OrdinalIgnoreCase))).ToArray();
        CatalogScroll = 0;
    }

    public IEnumerable<StyleRow> Rows => State?.Rows(Layer) ?? [];
    public string Label(StyleRow row) => row.IsGroup ? row.Element.Attr("_name", "").Trim() is { Length: > 0 } name ? name : "Apply" : row.Element.Name == "parallax"
        ? row.Element.Attr("texture", "Parallax") : definitions.GetValueOrDefault(row.Element.Name)?.Display ?? row.Element.Name;
    public string Status(StyleRow row)
    {
        if (document.Styles.IsHidden(row.Id)) return "Hidden";
        if (row.IsGroup) return "Shared attributes";
        if (document.Styles.Instance(row.Id) is not { } backdrop || level == null) return "Unavailable";
        if (!backdrop.IsVisible(level)) return "Conditions off";
        return backdrop.Visible ? "Visible" : "Eligible";
    }

    public void SetLayer(StyleLayer layer)
    {
        FinalizeEdit();
        Layer = layer;
        selected = null;
        selectedStyles.Clear();
        ListScroll = FieldScroll = 0;
    }

    public void Select(Guid id) => SelectTree(id, false);

    public void SelectTree(Guid id, bool extend, bool preserve = false)
    {
        if (!LayerEditable) return;
        FinalizeEdit();
        if (State?.Find(id) is not { } row) return;
        if (!extend && !(preserve && selectedStyles.Contains(id))) selectedStyles.Clear();
        if (extend && !selectedStyles.Add(id))
        {
            selectedStyles.Remove(id);
            selected = selectedStyles.Count > 0 ? selectedStyles.First() : null;
        }
        else
        {
            selectedStyles.Add(id);
            selected = id;
        }
        Layer = row.Layer;
        FieldScroll = 0;
    }

    private Guid[] Batch(StyleState state, Guid fallback) =>
        selectedStyles.Contains(fallback)
            ? selectedStyles.Where(id => state.Find(id)?.Layer == Layer).ToArray() : [fallback];

    public void CreateGroup()
    {
        FinalizeEdit();
        if (State is not { } state) return;
        StyleRow? row = Row;
        Guid? parent = row is { IsGroup: true } ? row.Id : row?.GroupId;
        var group = new StyleNode(Guid.NewGuid(), new Element { Name = "apply" }, []);
        if (Apply(state.EditParent(Layer, parent, nodes => [..nodes, group]))) Select(group.Id);
    }

    public void GroupSelection()
    {
        FinalizeEdit();
        if (State is not { } state || Row is not { } row) return;
        var ids = Batch(state, row.Id).ToHashSet();
        if (ids.Any(id => state.Find(id)?.GroupId != row.GroupId))
        {
            document.Report("Group selected siblings from one parent.");
            return;
        }
        var group = new StyleNode(Guid.NewGuid(), new Element { Name = "apply" }, []);
        var next = state.EditParent(Layer, row.GroupId, nodes =>
        {
            var groupChildren = nodes.Where(node => ids.Contains(node.Id)).ToArray();
            int first = Array.FindIndex(nodes, node => ids.Contains(node.Id));
            if (first < 0 || nodes.Skip(first).Take(groupChildren.Length).Any(node => !ids.Contains(node.Id)))
                return nodes;
            return [..nodes[..first], group with { Children = groupChildren }, ..nodes[(first + groupChildren.Length)..]];
        });
        if (ReferenceEquals(next, state))
            document.Report("Select adjacent siblings to preserve draw order.");
        else if (Apply(next)) Select(group.Id);
    }

    public void DissolveGroup()
    {
        FinalizeEdit();
        if (State is not { } state || Row is not { IsGroup: true } row) return;
        if (row.Element.Attributes?.Keys.Any(key => key != "_name") == true)
        {
            document.Report("This group has shared attributes. Move children explicitly to change inheritance.");
            return;
        }
        Guid? first = state.Node(Layer, row.Id)?.Children.FirstOrDefault()?.Id;
        if (Apply(state.Transform(row, (nodes, index) => [..nodes[..index], ..nodes[index].Children, ..nodes[(index + 1)..]])))
        {
            selectedStyles.Clear();
            selected = null;
            if (first is { } id) Select(id);
        }
    }

    public void Outdent()
    {
        if (State is not { } state || Row?.GroupId is not { } parentId || state.Find(parentId) is not { } parent) return;
        Reorder(Row.Id, parent.Id, inside: false);
    }

    public void Reorder(Guid source, Guid? target, bool inside)
    {
        FinalizeEdit();
        if (State is not { } state || state.Find(source)?.Layer != Layer) return;
        var row = target is { } id ? state.Find(id) : null;
        Guid? parent = inside && row?.IsGroup == true ? row.Id : row?.GroupId;
        Guid? before = inside ? null : row?.Id;
        var next = state.Reparent(Layer, Batch(state, source), parent, before);
        if (!ReferenceEquals(next, state)) Apply(next);
    }

    public void Solo()
    {
        if (selected is { } id) document.Styles.ToggleSolo(id);
    }

    public void Add(StyleAsset asset)
    {
        if (!LayerEditable) return;
        if (State is not { } state) return;
        FinalizeEdit();
        var definition = asset.Definition;
        if (!definition.Foreground && !definition.Background)
        {
            document.Report("This placement cannot be added to either layer.");
            return;
        }
        StyleLayer layer = Layer == StyleLayer.Foreground && !definition.Foreground ? StyleLayer.Background :
            Layer == StyleLayer.Background && !definition.Background ? StyleLayer.Foreground : Layer;
        AddNode(state, layer, new Element { Name = definition.Name, Attributes = new(asset.Placement.Data) },
            MaterialKey.Style(asset), asset.Label, asset.Placement);
    }

    public void AddPreset(MaterialPreset preset)
    {
        if (!LayerEditable) return;
        if (State is not { } state) return;
        FinalizeEdit();
        AddNode(state, (StyleLayer)preset.Layer, MapBinary.Copy(preset.Map), MaterialKey.Preset(preset), preset.Label);
    }

    private void AddNode(StyleState state, StyleLayer layer, Element data, MaterialKey key, string label, LoennPlacement? defaults = null)
    {
        StyleNode node = StyleNode.Read(data);
        if (Apply(state.With(layer, [..state.Nodes(layer), node])))
        {
            propertyBaseline[node.Id] = data;
            if (defaults != null) placedDefaults[node.Id] = defaults;
            document.Materials.Used(key, label);
            lastMaterial = (node.Id, key);
            Layer = layer;
            selected = node.Id;
            selectedStyles.Clear();
            selectedStyles.Add(node.Id);
            FieldScroll = 0;
            ListScroll = Math.Max(0, State!.Rows(layer).Count() - 3);
        }
    }

    public void Delete()
    {
        FinalizeEdit();
        if (State is not { } state || Row is not { } row) return;
        StyleState next = state;
        foreach (Guid id in Batch(state, row.Id))
            if (next.Find(id) is { } current)
                next = next.Transform(current, (nodes, index) => [..nodes[..index], ..nodes[(index + 1)..]]);
        if (Apply(next)) { selected = null; selectedStyles.Clear(); }
    }

    public void Duplicate()
    {
        FinalizeEdit();
        if (State is not { } state || Row is not { } row) return;
        StyleNode? copy = null;
        var next = state.Transform(row, (nodes, index) =>
        {
            copy = nodes[index].Copy();
            return [..nodes[..(index + 1)], copy, ..nodes[(index + 1)..]];
        });
        if (Apply(next)) Select(copy!.Id);
    }

    public void Move(int direction)
    {
        FinalizeEdit();
        if (State is not { } state || Row is not { } row) return;
        bool moved = false;
        var next = state.Transform(row, (nodes, index) =>
        {
            int to = index + direction;
            if ((uint)to >= (uint)nodes.Length) return nodes;
            var result = (StyleNode[])nodes.Clone();
            (result[index], result[to]) = (result[to], result[index]);
            moved = true;
            return result;
        });
        if (moved) Apply(next);
    }

    public void MoveTo(Guid rowId, Guid destinationId)
    {
        FinalizeEdit();
        if (rowId == destinationId || State is not { } state || state.Find(rowId) is not { } row ||
            state.Find(destinationId) is not { } destination || row.GroupId != destination.GroupId || row.Layer != destination.Layer)
            return;
        var next = state.Transform(row, (nodes, index) =>
        {
            int to = Array.FindIndex(nodes, node => node.Id == destination.Id);
            var result = nodes.ToList();
            StyleNode node = result[index];
            result.RemoveAt(index);
            result.Insert(to, node);
            return result.ToArray();
        });
        Apply(next);
    }

    public void MoveLayer()
    {
        FinalizeEdit();
        if (State is not { } state || Row is not { } row) return;
        StyleLayer destination = Layer == StyleLayer.Foreground ? StyleLayer.Background : StyleLayer.Foreground;
        bool Allowed(StyleNode node) => node.IsGroup ? node.Children.All(Allowed) :
            !definitions.TryGetValue(node.Shell.Name, out var definition) ||
            (destination == StyleLayer.Foreground ? definition.Foreground : definition.Background);
        if (state.Node(Layer, row.Id) is not { } moving || !Allowed(moving))
        {
            document.Report("This styleground cannot use that layer.");
            return;
        }
        StyleNode? item = null;
        var next = state.Transform(row, (nodes, index) =>
        {
            item = nodes[index];
            return nodes.Where((_, i) => i != index).ToArray();
        });
        if (row.Group != null)
        {
            var shell = StyleNode.ShellOf(row.Group);
            // Keep inherited defaults when crossing layers, without duplicating a parent's title.
            shell.Attributes?.Remove("_name");
            item = new(Guid.NewGuid(), shell, [item!]);
        }
        if (Apply(next.With(destination, [..next.Nodes(destination), item!])))
        {
            Layer = destination;
            ListScroll = Math.Max(0, State!.Rows(destination).Count() - 3);
        }
    }

    public void Hide()
    {
        if (selected is { } id) document.Styles.ToggleHidden(id);
    }

    public IReadOnlyList<LoennField> Fields()
    {
        StyleState? state = document.Document?.Styles;
        string? room = level?.Session.Level;
        if (fieldsId == selected && fieldsRoom == room && ReferenceEquals(fieldsState, state))
            return fields;
        fieldsId = selected;
        fieldsState = state;
        fieldsRoom = room;
        if (Row is not { } row) return fields = [];
        var raw = new Dictionary<string, object>(row.Group?.Attributes ?? []);
        if (row.IsGroup) raw.Remove("_name");
        foreach (var (key, value) in row.Element.Attributes ?? []) raw[key] = value;
        var schema = definitions.GetValueOrDefault(row.IsGroup ? "parallax" : row.Element.Name);
        if (row.IsGroup)
        {
            var shared = new List<LoennField> { new("_name", "string", "", [], true) };
            shared.AddRange((schema?.Fields ?? []).Where(field => field.Name != "texture").Select(field =>
                field with { HasValidator = false }));
            foreach (string condition in new[] { "only", "exclude", "flag", "notflag", "tag" })
                if (shared.All(field => field.Name != condition))
                    shared.Add(new(condition, "string", condition == "only" ? "*" : "", [], true));
            foreach (var (name, value) in raw)
                if (shared.All(field => field.Name != name))
                    shared.Add(new(name, LoennDefinitions.Infer(value), value, [], true));
            return fields = shared.ToArray();
        }
        if (schema != null && parser != null)
        {
            var context = new Dictionary<string, object> { ["name"] = room ?? "", ["foreground"] = row.Layer == StyleLayer.Foreground };
            if (level?.Session.LevelData is { } roomData)
            {
                context["x"] = roomData.Bounds.X;
                context["y"] = roomData.Bounds.Y;
                context["width"] = roomData.Bounds.Width;
                context["height"] = roomData.Bounds.Height;
            }
            raw["_foreground"] = row.Layer == StyleLayer.Foreground;
            try
            {
                schema = parser.Read(schema.Plugin, schema.Name, raw, context).FirstOrDefault() ?? schema;
                if (schema.Diagnostics.Length > 0 && Environment.TickCount64 - diagnosticsStamp > 1000)
                {
                    diagnosticsStamp = Environment.TickCount64;
                    Logger.Log(LogLevel.Warn, "LiveMapEditor", $"{schema.Name}: {string.Join(" | ", schema.Diagnostics)}");
                }
            }
            catch (Exception error) { Logger.Log(LogLevel.Warn, "LiveMapEditor", $"{schema.Name}: {error.Message}"); }
        }
        var output = new List<LoennField>(schema?.Fields ?? []);
        foreach (var (key, value) in raw.OrderBy(pair => pair.Key, StringComparer.Ordinal))
            if (!key.StartsWith('_') && schema?.HiddenFields?.Contains(key) != true && !output.Any(field => field.Name == key))
                output.Add(new(key, LoennDefinitions.Infer(value), value, [], true));
        foreach (string name in new[] { "only", "exclude", "flag", "notflag", "tag" })
            if (schema?.HiddenFields?.Contains(name) != true && !output.Any(field => field.Name == name))
                output.Add(new(name, "string", name == "only" ? "*" : "", [], true));
        // Celeste consumes native parallax alpha as a 0–1 opacity fraction.
        if (row.Element.Name == "parallax" && output.FindIndex(field =>
                field.Name == "alpha" && InspectorNumber.Supports(field)) is int opacity && opacity >= 0)
            output[opacity] = output[opacity] with { Type = "alpha", Minimum = 0, Maximum = 1 };
        return fields = output.ToArray();
    }

    public object? GetValue(LoennField field)
    {
        if (pending is { } edit && edit.Field.Name == field.Name) return edit.Value;
        if (Row is not { } row) return field.Default;
        return row.Element.Attributes?.GetValueOrDefault(field.Name) ?? row.Group?.Attributes?.GetValueOrDefault(field.Name) ?? field.Default;
    }

    public void EditText(LoennField field, Action? close = null)
    {
        string name = "Style/" + field.Name;
        string value = GetValue(field) is { } original ? LoennDefinitions.Text(original) : "";
        document.FocusExternal(name, value, input =>
        {
            if (TryParse(field, input, out object result)) SetValue(field, result);
            else document.Report(F($"Invalid {field.Name}"));
            close?.Invoke();
        }, field.Type is "multiline" or "textarea" or "textArea");
    }

    public bool SetValue(LoennField field, object value, bool duringGesture = false)
    {
        if (!LayerEditable) return false;
        if (State is not { } state || Row is not { } row || Equals(GetValue(field), value) && pending == null)
            return false;
        if (duringGesture && (field.HasValidator || !document.Styles.CanPreview(row.Id, field.Name)))
        {
            pending = (field, value);
            return true;
        }
        if (field.HasValidator && parser != null && definitions.GetValueOrDefault(row.Element.Name) is { } schema)
        {
            var values = new Dictionary<string, object>(row.Group?.Attributes ?? []);
            foreach (var (key, current) in row.Element.Attributes ?? []) values[key] = current;
            values["_foreground"] = row.Layer == StyleLayer.Foreground;
            var room = level?.Session.LevelData;
            var context = new Dictionary<string, object> { ["name"] = room?.Name ?? "", ["foreground"] = row.Layer == StyleLayer.Foreground,
                ["width"] = room?.Bounds.Width ?? 0, ["height"] = room?.Bounds.Height ?? 0 };
            if (parser.Validate(schema, field, value, values, context) is { } reason)
            { document.Report(reason); return false; }
        }
        var next = state.Transform(row, (nodes, index) =>
        {
            var result = (StyleNode[])nodes.Clone();
            StyleNode node = nodes[index];
            Element changed = StyleNode.ShellOf(node.Shell);
            (changed.Attributes ??= new())[field.Name] = value;
            result[index] = node with { Shell = changed };
            return result;
        });
        if (!duringGesture) return Apply(next);
        try
        {
            document.Styles.Sync(next);
            preview = next;
            return true;
        }
        catch (Exception error)
        {
            document.Report("Backdrop: " + error.Message);
            return false;
        }
    }

    public void CommitGesture()
    {
        if (pending is { } deferred)
        {
            pending = null;
            SetValue(deferred.Field, deferred.Value);
        }
        if (preview is { } state)
        {
            preview = null;
            document.CommitStyle(state);
        }
    }

    public void CancelGesture()
    {
        pending = null;
        externalPaletteDraft = null;
        Picking = ColorDrag.None;
        if (preview == null || document.Document?.Styles is not { } original) return;
        try
        {
            document.Styles.Sync(original);
            preview = null;
        }
        catch (Exception error)
        {
            document.Report("Backdrop gesture cancellation failed: " + error.Message);
            CommitGesture();
        }
    }

    private bool Apply(StyleState next)
    {
        if (!LayerEditable) return false;
        try
        {
            document.Styles.Sync(next);
            return document.CommitStyle(next);
        }
        catch (Exception error)
        {
            document.Report("Backdrop: " + error.Message);
            return false;
        }
    }

    public void FinalizeEdit()
    {
        document.AcceptText();
        ClosePalette();
        CommitGesture();
    }

    internal static bool TryParse(LoennField field, string raw, out object value)
    {
        value = raw;
        bool Floats(float n) => float.IsFinite(n) && (field.Minimum == null || n >= field.Minimum) &&
            (field.Maximum == null || n <= field.Maximum);
        switch (field.Type)
        {
            case "integer":
                if (!int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int integer) ||
                    !Floats(integer)) return false;
                value = integer; return true;
            case "number": case "float": case "alpha":
                if (!float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out float number) || !Floats(number))
                    return false;
                value = number; return true;
            case "boolean":
                if (!bool.TryParse(raw, out bool boolean)) return false;
                value = boolean; return true;
            case "color":
                string hex = raw.Trim().TrimStart('#');
                if (hex.Length == 0) return field.AllowEmpty;
                if ((hex.Length != 6 && (hex.Length != 8 || !field.Alpha)) || !hex.All(Uri.IsHexDigit)) return false;
                value = hex.ToUpperInvariant(); return true;
            default:
                  if (field.Type == "string" && field.TransformsText) return true;
                if (field.Default is int) return TryParse(field with { Type = "integer" }, raw, out value);
                if (field.Default is bool) return TryParse(field with { Type = "boolean" }, raw, out value);
                if (field.Default is float) return TryParse(field with { Type = "number" }, raw, out value);
                return true;
        }
    }

    public void OpenPalette(LoennField field)
    {
        FinalizeEdit();
        colorField = field;
        ReadHue();
    }

    public void OpenExternalPalette(LoennField field, Func<LoennField, object?> get, Action<LoennField, object> set)
    {
        FinalizeEdit();
        externalPaletteValue = get;
        externalPaletteSet = set;
        colorField = field;
        ReadHue();
    }

    private object? PaletteValue(LoennField field) => externalPaletteValue == null ? GetValue(field) :
        externalPaletteDraft ?? externalPaletteValue(field);

    private void PaletteSet(LoennField field, object value, bool duringGesture = false)
    {
        if (externalPaletteSet == null) SetValue(field, value, duringGesture);
        else if (duringGesture) externalPaletteDraft = value;
        else externalPaletteSet(field, value);
    }

    public void ClosePalette()
    {
        if (colorField == null) return;
        document.AcceptText();
        EndColorDrag();
        colorField = null;
        externalPaletteValue = null;
        externalPaletteSet = null;
    }

    public void StartColorDrag(ColorDrag control)
    {
        document.AcceptText();
        Picking = control;
    }

    public void PickColor(Vector2 fraction)
    {
        if (colorField == null) return;
        Vector2 point = Vector2.Clamp(fraction, Vector2.Zero, Vector2.One);
        Color color = Swatch;
        if (Picking == ColorDrag.Alpha)
            color.A = (byte)MathF.Round(point.X * 255);
        else
        {
            if (Picking == ColorDrag.Hue) Hue = point.X;
            else { Saturation = point.X; Brightness = 1 - point.Y; }
            Color rgb = DecalEditor.FromHsv(Hue, Saturation, Brightness);
            color = new(rgb.R, rgb.G, rgb.B, color.A);
        }
        PaletteSet(colorField, Hex(color), true);
    }

    public void CancelColorDrag()
    {
        Picking = ColorDrag.None;
        externalPaletteDraft = null;
        CancelGesture();
        ReadHue();
    }

    public void EndColorDrag()
    {
        Picking = ColorDrag.None;
        if (externalPaletteDraft is { } value && colorField != null)
        {
            externalPaletteSet?.Invoke(colorField, value);
            externalPaletteDraft = null;
        }
        CommitGesture();
    }

    public void RefreshPalette(Color previous)
    {
        if (previous != Swatch) ReadHue();
    }

    private void ReadHue()
    {
        Color color = Swatch;
        float r = color.R, g = color.G, b = color.B;
        float max = Math.Max(r, Math.Max(g, b)), delta = max - Math.Min(r, Math.Min(g, b));
        Brightness = max / 255f;
        Saturation = max == 0 ? 0 : delta / max;
        if (delta == 0) return;
        float sector = max == r ? (g - b) / delta : max == g ? 2 + (b - r) / delta : 4 + (r - g) / delta;
        Hue = (sector < 0 ? sector + 6 : sector) / 6;
    }

    public void Focus(string name)
    {
        document.FocusExternal("StylePalette/" + name, Field(name), value =>
        {
            if (colorField == null) return;
            Color color = Swatch;
            if (name == "Color" && TryParse(colorField, value, out object parsed)) PaletteSet(colorField, parsed);
            else if (name == "RGB" && DecalEditor.TryRgb(value, out Color rgb))
                PaletteSet(colorField, Hex(new Color(rgb.R, rgb.G, rgb.B, color.A)));
            else if (name == "Alpha" && int.TryParse(value, out int a) && a is >= 0 and <= 100)
            {
                color.A = (byte)MathF.Round(a * 2.55f);
                PaletteSet(colorField, Hex(color));
            }
            else document.Report("Invalid " + name);
            ReadHue();
        });
    }

    public string Field(string name) => EditingField(name) ? document.Field("StylePalette/" + name) : name switch
    {
        "Color" => Hex(Swatch),
        "RGB" => $"{Swatch.R}, {Swatch.G}, {Swatch.B}",
        "Alpha" => ((int)MathF.Round(Swatch.A * 100f / 255f)).ToString(CultureInfo.InvariantCulture),
        _ => ""
    };
    public bool EditingField(string name) => document.EditingField("StylePalette/" + name);
    public string FieldCaption(string name, string placeholder = "") => EditingField(name)
        ? document.FieldCaption("StylePalette/" + name) : name + "  " + Field(name);
    private string Hex(Color c) => $"{c.R:X2}{c.G:X2}{c.B:X2}" + (SupportsAlpha ? $"{c.A:X2}" : "");
}

