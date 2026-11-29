using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Monocle;
using Element = Celeste.BinaryPacker.Element;

namespace Celeste.Mod.LiveMapEditor;

internal sealed record ObjectAsset(LoennDefinition Definition, LoennPlacement Placement, string Source, string Label, MTexture? Texture);
internal sealed partial class ObjectEditor(DecalEditor document)
{
    private enum Gesture { Move, Box, Resize, Node }
    private const int SnapSize = 8;
    private readonly Dictionary<(ObjectLayer, string), LoennDefinition> definitions = new();
    private readonly HashSet<Guid> selection = [];
    private readonly Dictionary<string, MTexture?> textures = new(StringComparer.Ordinal);
    private readonly Dictionary<(MTexture, Rectangle), MTexture> croppedTextures = new();
    private LoennDefinitions? reader;
    private Task<(LoennDefinitions, LoennDefinition[])>? load;
    private (string Name, string? Archive, string? Folder)[] loadedMods = [];
    private ObjectAsset[] catalog = [];
    private MapObject[] clipboard = [];
    private MapObject[]? preview;
    private MapObject[]? gestureStart;
    private ObjectAsset? asset;
    private MapObject? placementPreview;
    private ObjectAsset? previewAsset;
    private LoennDefinition? placementDefinition;
    private Rectangle? placementCollider;
    private Vector2 previewPosition;
    private Level? level;
    private Gesture? gesture;
    private Vector2 anchor;
    private Vector2 pointer;
    private Vector2 pointerPixel;
    private Point resize;
    private Vector2? gestureOffset;
    private LoennDefinition? resizeDefinition;
    private MapObject? resizePreview;
    private Guid? primary;
    private int nodeIndex = -1;
    private MapObject? inspected;
    private LoennDefinition? currentDefinition;
    private LoennField[] currentFields = [];
    private Guid? previousPick;
    private Vector2 previousPoint;

    public ObjectLayer Layer { get; private set; }
    public bool Snap { get; set; } = true;
    public bool Loading => load != null;
    public string Search { get; set; } = "";
    public string Source { get; set; } = "";
    public int Scroll { get; set; }
    public int SourceScroll { get; set; }
    public int FieldScroll { get; set; }
    public IReadOnlyList<ObjectAsset> Assets { get; private set; } = [];
    public IEnumerable<string> Sources => catalog.Where(MatchesLayer)
        .SelectMany(item => new[] { item.Definition.Plugin.Source.Owner, item.Source })
        .Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase);
    public ObjectAsset? Asset => asset;
    public MaterialKey? ActiveMaterial => asset == null ? null : placementPreset is { } preset
        ? MaterialKey.Preset(preset) : MaterialKey.Object(asset);
    public IReadOnlyCollection<Guid> Selection => selection;
    public IReadOnlyList<MapObject> Items => preview ?? document.Room?.Objects ?? [];
    private Func<ObjectLayer, bool>? layerFilter;
    public bool LayerEditable => layerFilter?.Invoke(Layer) != false;
    public IEnumerable<MapObject> Visible => Items.Where(item => item.Layer == Layer && LayerEditable);
    public void SetLayerFilter(Func<ObjectLayer, bool>? filter)
    {
        Finish();
        layerFilter = filter;
        if (!LayerEditable) ClearSelection();
    }

    public IEnumerable<MapObject> OverlapObjects(Vector2 world)
    {
        Vector2 local = Local(world);
        Point point = new((int)MathF.Floor(local.X), (int)MathF.Floor(local.Y));
        return Items.Where(item => layerFilter?.Invoke(item.Layer) != false && (Bounds(item).Contains(point) || PolygonHit(item, local)))
            .Reverse().OrderBy(item => document.Objects.Instance(item)?.Depth ?? 0);
    }

    public string OverlapLabel(MapObject item) => $"{item.Layer} · {document.Objects.Instance(item)?.Depth.ToString() ?? "—"} · {item.Name}";
    public MapObject? Selected => primary is { } key ? Items.FirstOrDefault(item => item.Key == key) : null;
    public int SelectedNode => nodeIndex;
    public bool CapturesPointer => gesture != null;
    public Rectangle? SelectionBox => gesture == Gesture.Box ? Area(anchor, pointer) : null;
    public Vector2 Origin => level?.Session.LevelData is { } room ? new Vector2(room.Bounds.X, room.Bounds.Y) : Vector2.Zero;

    public Action<Level>? ReloadRoom { get; set; }
    private MaterialPreset? placementPreset;
    public void SelectTool()
    {
        asset = null;
        placementPreset = null;
    }
    public IEnumerable<ObjectAsset> AllAssets => catalog.Where(MatchesLayer);
    public ObjectAsset? LocateAsset(string name)
    {
        string? placement = Selected is { } item
            ? placedDefaults.GetValueOrDefault(item.Key)?.Name : null;
        var candidates = AllAssets.Where(asset => asset.Definition.Name == name);
        return candidates.FirstOrDefault(asset => asset.Placement.Name == placement) ?? candidates.FirstOrDefault();
    }
    public LoennDefinition? PresetDefinition(string name) => definitions.GetValueOrDefault((Layer, name));
    public void ResetRoom()
    {
        Finish();
        if (level is { } current) ReloadRoom?.Invoke(current);
    }

    public void Open(Level target) => level = target;
    public void Close()
    {
        Finish();
        asset = null;
        ClearSelection();
        level = null;
    }

    public void SetLayer(ObjectLayer layer)
    {
        Finish();
        asset = null;
        if (Layer == layer) return;
        Layer = layer;
        Source = "";
        Scroll = SourceScroll = 0;
        ClearSelection();
        Filter();
    }

    public void EnsureCatalog()
    {
        var mods = LoennResources.Installed();
        if (load != null || reader != null && loadedMods.SequenceEqual(mods)) return;
        loadedMods = mods;
        load = Task.Run(() =>
        {
            var parser = new LoennDefinitions(new LoennResources(mods));
            return (parser, parser.Scan(LoennKind.Entity).Concat(parser.Scan(LoennKind.Trigger)).ToArray());
        });
    }

    public void Poll()
    {
        if (load?.IsCompleted != true) return;
        try
        {
            (reader, var parsed) = load.GetAwaiter().GetResult();
            definitions.Clear();
            textures.Clear();
            croppedTextures.Clear();
            foreach (var schema in parsed) definitions[(LayerOf(schema), schema.Name)] = schema;
            catalog = parsed.SelectMany(schema => schema.Placements.Select(placement =>
            {
                string source = schema.Plugin.Source.Owner;
                if (schema.Geometry?.Category is { Length: > 0 } category) source += " / " + category;
                string label = placement.Display ?? placement.Name;
                return new ObjectAsset(schema, placement, source, label, CatalogTexture(schema));
            })).OrderBy(item => item.Source).ThenBy(item => item.Label).ToArray();
            if (reader.Diagnostics.Count > 0)
                Logger.Log(LogLevel.Info, "LiveMapEditor", $"Object catalog: {parsed.Length} definitions, {reader.Diagnostics.Count} diagnostics.");
            foreach (string issue in reader.Diagnostics) Logger.Log(LogLevel.Warn, "LiveMapEditor", issue);
            inspected = null;
            Filter();
        }
        catch (Exception error) { document.Report("Loenn objects: " + error.Message); }
        finally { load = null; }
    }

    private static ObjectLayer LayerOf(LoennDefinition schema) => schema.Plugin.Kind == LoennKind.Trigger ? ObjectLayer.Triggers : ObjectLayer.Entities;
    private MTexture? CatalogTexture(LoennDefinition schema)
    {
        try { return ObjectTexture(schema.Geometry); }
        catch (Exception error)
        {
            Logger.Log(LogLevel.Warn, "LiveMapEditor", $"{schema.Plugin.Source.Owner}/{schema.Plugin.Source.Path}/{schema.Name}: preview fallback: {error.Message}");
            return null;
        }
    }
    private bool MatchesLayer(ObjectAsset item) => LayerOf(item.Definition) == Layer;
    public void Filter()
    {
        Assets = catalog.Where(item => MatchesLayer(item) && (Source.Length == 0 || item.Source == Source ||
            item.Definition.Plugin.Source.Owner.Equals(Source, StringComparison.OrdinalIgnoreCase)) &&
            (Search.Length == 0 || item.Label.Contains(Search, StringComparison.OrdinalIgnoreCase) ||
             item.Definition.Name.Contains(Search, StringComparison.OrdinalIgnoreCase) || item.Source.Contains(Search, StringComparison.OrdinalIgnoreCase))).ToArray();
        Scroll = 0;
    }

    private MTexture? Thumbnail(string? path)
    {
        if (path == null) return null;
        if (path.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) path = path[..^4];
        if (textures.TryGetValue(path, out var texture)) return texture;
        return textures[path] = GFX.Game.Has(path) ? GFX.Game[path] : GFX.Game.Textures.FirstOrDefault(entry =>
            entry.Key.StartsWith(path, StringComparison.Ordinal) && entry.Key.Length > path.Length &&
            char.IsAsciiDigit(entry.Key[path.Length])).Value;
    }

    public void Choose(ObjectAsset selected)
    {
        placementPreset = null;
        SetLayer(LayerOf(selected.Definition));
        asset = selected;
        placementDefinition = null;
        placementDefinition = ContextDefinition(Create(selected, Vector2.Zero, -1), selected.Definition);
        placementCollider = null;
        ClearSelection();
    }

    public void ChoosePreset(ObjectAsset selected, MaterialPreset preset)
    {
        Choose(selected);
        placementPreset = preset;
        placementDefinition = ContextDefinition(Create(selected, Vector2.Zero, -1), selected.Definition);
    }

    private void ClearSelection()
    {
        selection.Clear();
        primary = null;
        nodeIndex = -1;
        inspected = null;
        FieldScroll = 0;
    }

    public void Select(Guid key, bool toggle = false)
    {
        if (!toggle) selection.Clear();
        if (!toggle || !selection.Remove(key)) selection.Add(key);
        Guid? next = selection.Contains(key) ? key : selection.Count == 0 ? null : selection.First();
        if (primary != next)
        {
            primary = next;
            FieldScroll = 0;
            nodeIndex = -1;
            inspected = null;
        }
    }

    public Vector2 Local(Vector2 world) => world - Origin;
    public Vector2 Align(Vector2 local) => new(SnapValue(local.X), SnapValue(local.Y));
    private float SnapValue(float value) => MathF.Round(value / (Snap ? SnapSize : 1)) * (Snap ? SnapSize : 1);

    private MapObject Create(ObjectAsset item, Vector2 position, int id)
    {
        if (placementPreset is { } preset)
        {
            Element copy = MapBinary.Copy(preset.Map);
            (copy.Attributes ??= new())["id"] = id;
            return new MapObject(Guid.NewGuid(), LayerOf(item.Definition), copy).Move(position);
        }
        position += item.Placement.Offset;
        var attrs = new Dictionary<string, object>(item.Placement.Data, StringComparer.Ordinal)
        { ["id"] = id, ["x"] = position.X, ["y"] = position.Y };
        if (item.Definition.Plugin.Kind == LoennKind.Trigger)
        {
            attrs.TryAdd("width", 16);
            attrs.TryAdd("height", 16);
        }
        foreach (string dimension in new[] { "width", "height" })
            if (attrs.GetValueOrDefault(dimension) is float number) attrs[dimension] = (int)number;
        var element = new Element { Name = item.Definition.Name, Attributes = attrs, Children = [] };
        var nodes = item.Placement.Nodes ?? [];
        var geometry = placementDefinition?.Geometry ?? item.Definition.Geometry;
        if (geometry is { Polygon: not LoennPolygon.None })
        {
            int count = Math.Min(geometry.MaxNodes, Math.Max(nodes.Length, Math.Max(geometry.MinNodes,
                geometry.Polygon == LoennPolygon.AnchorAndNodes ? 2 : 3)));
            if (count > 0 && (nodes.Length != count || nodes.Distinct().Count() < count))
                nodes = SeedPolygon(geometry.Polygon, nodes, count);
        }
        foreach (Vector2 node in nodes) element.Children.Add(MapObject.Node(position + node));
        for (int i = nodes.Length; i < Math.Min(geometry?.MinNodes ?? 0, 512); i++)
            element.Children.Add(MapObject.Node(position + new Vector2(Math.Max(16, element.AttrInt("width")) * (i + 1), 0)));
        return new MapObject(Guid.NewGuid(), LayerOf(item.Definition), element);
    }

    public MapObject? Placement(Vector2 world)
    {
        if (asset == null) return null;
        Vector2 position = Align(Local(world));
        if (previewAsset != asset || position != previewPosition)
        {
            previewAsset = asset;
            previewPosition = position;
            placementPreview = Create(asset, position, -1);
        }
        return placementPreview;
    }
    public void Place(Vector2 world)
    {
        if (!LayerEditable) return;
        if (asset == null || document.Room == null || document.Document == null) return;
        var item = Create(asset, Align(Local(world)), document.Document.AllocateObjectId());
        if (document.CommitObjects([..document.Room.Objects, item]))
        {
            if (placementPreset == null) placedDefaults[item.Key] = asset.Placement;
            propertyBaseline[item.Key] = item;
            document.Materials.Used(placementPreset is { } preset ? MaterialKey.Preset(preset) : MaterialKey.Object(asset),
                placementPreset?.Label ?? asset.Label);
            if (document.Objects.Instance(item) is Solid or Trigger)
                placementCollider = document.Objects.ColliderBounds(item, false, false);
            Select(item.Key);
        }
    }

    public void Input(EditorInput input, Vector2 pixel, Vector2? world, Level current)
    {
        if (!LayerEditable) return;
        if (document.Typing) { document.UpdateText(input); return; }
        SelectionCleanup();
        bool shift = input.Held(Keys.LeftShift) || input.Held(Keys.RightShift);
        bool ctrl = input.Held(Keys.LeftControl) || input.Held(Keys.RightControl);
        if (input.Pressed(Keys.Escape) || world != null && input.RightPressed)
        {
            if (gesture != null) CancelGesture();
            else if (asset != null) asset = null;
            else if (nodeIndex >= 0) nodeIndex = -1;
            else ClearSelection();
            return;
        }
        if (ctrl && input.Pressed(Keys.C)) Copy();
        if (ctrl && input.Pressed(Keys.V) && world is { } paste) Paste(paste);
        if (input.Pressed(Keys.Delete)) Delete();
        if (ctrl && input.Pressed(Keys.R)) { ResetRoom(); return; }

        if (gesture != null)
        {
            // A stationary mouse stays a click even when the camera is still easing.
            if (world is { } moved && pixel != pointerPixel)
            {
                UpdateGesture(Local(moved));
                pointerPixel = pixel;
            }
            if (!input.LeftHeld) Finish();
            return;
        }
        if (world is not { } cursor) return;
        Vector2 local = Local(cursor);
        if (!input.LeftPressed) return;
        if (asset != null) { Place(cursor); return; }
        bool alt = input.Held(Keys.LeftAlt) || input.Held(Keys.RightAlt);
        if (alt && !shift && !ctrl && Selected is { } polygon && Geometry(polygon) is { Polygon: not LoennPolygon.None })
        {
            InsertPolygonVertex(polygon, local);
            return;
        }
        anchor = local;
        pointer = local;
        pointerPixel = pixel;
        if (!ctrl && !shift && Selected is { } selected)
        {
            int hit = NodeAt(selected, local);
            if (hit >= 0) { nodeIndex = hit; StartGesture(Gesture.Node); return; }
            resize = Handle(selected, local);
            if (resize != Point.Zero) { StartGesture(Gesture.Resize); return; }
        }
        MapObject? picked = ctrl ? null : Pick(local);
        if (picked == null)
        {
            if (!shift) ClearSelection();
            StartGesture(Gesture.Box);
            return;
        }
        if (shift || !selection.Contains(picked.Key)) Select(picked.Key, shift);
        else { primary = picked.Key; nodeIndex = -1; }
        if (selection.Contains(picked.Key)) StartGesture(Gesture.Move);
    }

    private void SelectionCleanup()
    {
        selection.RemoveWhere(key => !Items.Any(item => item.Key == key));
        if (primary is { } id && !selection.Contains(id)) primary = selection.Count == 0 ? null : selection.First();
    }

    private MapObject? Pick(Vector2 local)
    {
        var point = new Point((int)MathF.Floor(local.X), (int)MathF.Floor(local.Y));
        var candidates = Visible.Where(item => Bounds(item).Contains(point) || PolygonHit(item, local)).Reverse().ToArray();
        if (candidates.Length == 0) return null;
        int start = Vector2.DistanceSquared(local, previousPoint) <= 16 ? Array.FindIndex(candidates, item => item.Key == previousPick) : -1;
        MapObject result = candidates[(start + 1) % candidates.Length];
        previousPoint = local;
        previousPick = result.Key;
        return result;
    }

    private void StartGesture(Gesture mode)
    {
        gesture = mode;
        gestureStart = document.Room?.Objects;
    }

    private void UpdateGesture(Vector2 local)
    {
        pointer = local;
        if (gestureStart == null || gesture == Gesture.Box) return;
        Vector2 offset = Align(local - anchor);
        if (gestureOffset == offset) return;
        gestureOffset = offset;
        var start = gestureStart;
        preview = start.Select(item =>
        {
            if (gesture == Gesture.Move && selection.Contains(item.Key))
                return item.Move(item.Position + offset, withNodes: Geometry(item)?.Polygon is LoennPolygon.AnchorAndNodes or LoennPolygon.NodesOnly);
            if (item.Key != primary) return item;
            if (gesture == Gesture.Node)
            {
                Element[] nodes = item.Nodes.Select(MapBinary.Copy).ToArray();
                if (nodeIndex < 0 || nodeIndex >= nodes.Length || offset == Vector2.Zero) return item;
                var node = nodes[nodeIndex];
                MapObject.SetNodePosition(node, MapObject.NodePosition(node) + offset);
                return item.WithNodes(nodes);
            }
            if (gesture != Gesture.Resize || offset == Vector2.Zero) return item;
            MapObject resized = item;
            Rectangle before = Bounds(item);
            if (resize.X != 0) resized = resized.Attribute("width", Size(item, true, item.Width + resize.X * (int)offset.X));
            if (resize.Y != 0) resized = resized.Attribute("height", Size(item, false, item.Height + resize.Y * (int)offset.Y));
            resizeDefinition = ContextDefinition(resized, definitions.GetValueOrDefault((item.Layer, item.Name)));
            Rectangle after = ResolveBounds(resized, resizeDefinition?.Geometry, preferLayout: true);
            Vector2 shift = new(resize.X < 0 ? before.Right - after.Right : resize.X > 0 ? before.Left - after.Left : 0,
                resize.Y < 0 ? before.Bottom - after.Bottom : resize.Y > 0 ? before.Top - after.Top : 0);
            return resizePreview = resized.Move(item.Position + shift, withNodes: false);
        }).ToArray();
    }

    public void Finish()
    {
        if (SelectionBox is { Width: > 0, Height: > 0 } area)
            foreach (var item in Visible.Where(item => !selection.Contains(item.Key) && area.Intersects(Bounds(item)))) Select(item.Key, true);
        var state = preview;
        CancelGesture();
        if (state != null) document.CommitObjects(state);
    }

    private void CancelGesture()
    {
        gesture = null;
        gestureOffset = null;
        resizeDefinition = null;
        resizePreview = null;
        gestureStart = preview = null;
    }

    public void CancelPointer() => CancelGesture();

    public void Copy() => clipboard = Visible.Where(item => selection.Contains(item.Key)).ToArray();
    public void Paste(Vector2 world)
    {
        if (document.Room is not { } room || document.Document is not { } map || clipboard.Length == 0 || clipboard[0].Layer != Layer) return;
        var offset = Align(Local(world)) - clipboard[0].Position;
        MapObject[] pasted = clipboard.Select(item => item.Move(item.Position + offset).Attribute("id", map.AllocateObjectId())
            with { Key = Guid.NewGuid() }).ToArray();
        if (document.CommitObjects([..room.Objects, ..pasted]))
        {
            ClearSelection();
            foreach (var item in pasted) Select(item.Key, true);
        }
    }

    public void Delete()
    {
        if (nodeIndex >= 0) { DeleteNode(); return; }
        if (document.Room is not { } room || selection.Count == 0) return;
        MapObject[] remaining = room.Objects.Where(item => !selection.Contains(item.Key)).ToArray();
        if (room.Objects.Any(item => item.Layer == ObjectLayer.Entities && item.Name == "player") &&
            !remaining.Any(item => item.Layer == ObjectLayer.Entities && item.Name == "player"))
        {
            document.Report("A room needs at least one player spawn.");
            return;
        }
        if (document.CommitObjects(remaining)) ClearSelection();
    }

    private void Change(MapObject item)
    {
        if (document.Room is { } room) document.CommitObjects(room.Objects.Select(other => other.Key == item.Key ? item : other).ToArray());
    }

    private LoennDefinition? Definition(MapObject item)
    {
        if (item.Id == -1 && asset?.Definition.Name == item.Name) return placementDefinition ?? asset.Definition;
        if (ReferenceEquals(item, resizePreview) && resizeDefinition != null) return resizeDefinition;
        return inspected?.Key == item.Key && currentDefinition != null ? currentDefinition : definitions.GetValueOrDefault((item.Layer, item.Name));
    }
    public LoennGeometry? Geometry(MapObject item) => Definition(item)?.Geometry;
    public bool CanSize(MapObject item, bool x) => item.Layer == ObjectLayer.Triggers ||
        ((x ? Geometry(item)?.ResizeX : Geometry(item)?.ResizeY) ?? item.Data.HasAttr(x ? "width" : "height"));
    public int Size(MapObject item, bool x, int value)
    {
        var geometry = Geometry(item);
        int min = Math.Max(1, (x ? geometry?.MinWidth : geometry?.MinHeight) ?? 1);
        int max = Math.Max(min, (x ? geometry?.MaxWidth : geometry?.MaxHeight) ?? 65535);
        return Math.Clamp(value, min, max);
    }

    public Rectangle Bounds(MapObject item) => ResolveBounds(item, Geometry(item), ReferenceEquals(item, resizePreview));

    private Rectangle ResolveBounds(MapObject item, LoennGeometry? geometry, bool preferLayout)
    {
        Point pos = new((int)item.Position.X, (int)item.Position.Y);
        if (item.Id == -1 && placementCollider is { } observedPlacement) return Translate(observedPlacement);
        var native = document.Objects.ColliderBounds(item, CanSize(item, true), CanSize(item, false));
        if (!preferLayout && native is { } collider && document.Objects.Instance(item) is Solid or Trigger) return Translate(collider);
        if (geometry?.Selection is { } selectionRect) return Translate(selectionRect);
        if (native is { } observed) return Translate(observed);
        if (geometry != null && Thumbnail(geometry.Texture) is { } texture)
            return Translate(new Rectangle((int)MathF.Floor(geometry.SpriteOffset.X - geometry.Justification.X * texture.Width),
                (int)MathF.Floor(geometry.SpriteOffset.Y - geometry.Justification.Y * texture.Height), texture.Width, texture.Height));
        if (item.Width > 0 || item.Height > 0) return new(pos.X, pos.Y, Math.Max(8,item.Width), Math.Max(8,item.Height));
        return new Rectangle(pos.X - 4, pos.Y - 4, 8, 8);

        Rectangle Translate(Rectangle bounds)
        {
            bounds.Offset(pos);
            return bounds;
        }
    }

    public MTexture? ObjectTexture(MapObject item) => ObjectTexture(Geometry(item));

    private MTexture? ObjectTexture(LoennGeometry? geometry)
    {
        var texture = Thumbnail(geometry?.Texture);
        if (texture == null || geometry?.SpriteQuad is not { } region ||
            !new Rectangle(0, 0, texture.Width, texture.Height).Contains(region)) return texture;
        var key = (texture, region);
        if (!croppedTextures.TryGetValue(key, out var cropped)) croppedTextures[key] = cropped = texture.GetSubtexture(region);
        return cropped;
    }

    public Vector2 NodeMarker(MapObject item, Element node, int index)
    {
        Vector2 point = MapObject.NodePosition(node);
        return Geometry(item)?.NodeBounds.TryGetValue(index, out var bounds) == true
            ? point + new Vector2(bounds.X + bounds.Width * .5f, bounds.Y + bounds.Height * .5f) : point;
    }

    private int NodeAt(MapObject item, Vector2 cursor)
    {
        var nodes = item.Nodes;
        for (int index = nodes.Length - 1; index >= 0; index--)
            if (Vector2.DistanceSquared(NodeMarker(item, nodes[index], index), cursor) <= 16) return index;
        return -1;
    }

    public bool PointerAction(Vector2 world)
    {
        if (asset != null) return false;
        Vector2 local = Local(world);
        return (Selected is { } item && (NodeAt(item, local) >= 0 || Handle(item, local) != Point.Zero)) ||
            Visible.Any(item => EditorLayout.Contains(Bounds(item), local) || PolygonHit(item, local));
    }

    public Point Handle(MapObject item, Vector2 cursor)
    {
        Rectangle r = Bounds(item);
        return new Point(
            CanSize(item, true) && cursor.Y >= r.Top - 4 && cursor.Y <= r.Bottom + 4 ? Side(cursor.X, r.Left, r.Right) : 0,
            CanSize(item, false) && cursor.X >= r.Left - 4 && cursor.X <= r.Right + 4 ? Side(cursor.Y, r.Top, r.Bottom) : 0);

        static int Side(float p, int start, int end)
        {
            float inset = Math.Min(4, (end - start) * .25f);
            return p >= start - 4 && p <= start + inset ? -1 : p >= end - inset && p <= end + 4 ? 1 : 0;
        }
    }

    public bool WaitingForRuntime(MapObject item) => document.Objects.Deferred(item);
    public string Status(MapObject item) => document.Objects.WaitingForPlayer(item) ? L("Move player clear") :
        WaitingForRuntime(item) ? L("Reset room to apply") :
        document.Objects.Instance(item) != null ? L("Native instance") : document.Objects.CanConstruct(item.Name) ? L("Runtime absent") : L("Room load only");

    public void AddNode()
    {
        if (Selected is not { } item) return;
        Element[] nodes = item.Nodes;
        if (nodes.Length >= (Geometry(item)?.MaxNodes ?? 0)) return;
        var ring = PolygonPoints(item);
        if (ring.Length >= 3)
        {
            int vertex = nodeIndex < 0 ? 0 : nodeIndex + (Geometry(item)?.Polygon == LoennPolygon.AnchorAndNodes ? 1 : 0);
            if (!InsertPolygonVertex(item, (ring[vertex] + ring[(vertex + 1) % ring.Length]) * .5f))
                document.Report("Alt-click a polygon edge with room for a new vertex.");
            return;
        }
        Vector2 last = nodes.Length == 0 ? item.Position : MapObject.NodePosition(nodes[^1]);
        Change(item.WithNodes([..nodes, MapObject.Node(last + new Vector2(16, 0))]));
        nodeIndex = nodes.Length;
    }

    public void DeleteNode()
    {
        if (Selected is not { } item) return;
        var nodes = item.Nodes;
        if ((uint)nodeIndex >= (uint)nodes.Length || nodes.Length <= (Geometry(item)?.MinNodes ?? 0)) return;
        Change(item.WithNodes(nodes.Where((_, index) => index != nodeIndex).ToArray()));
        nodeIndex = Math.Min(nodeIndex, nodes.Length - 2);
    }

    public void MoveNode(int direction)
    {
        if (Selected is not { } item || nodeIndex < 0) return;
        var nodes = item.Nodes;
        int other = nodeIndex + direction;
        if ((uint)other >= (uint)nodes.Length) return;
        (nodes[nodeIndex], nodes[other]) = (nodes[other], nodes[nodeIndex]);
        Change(item.WithNodes(nodes));
        nodeIndex = other;
    }

    private static Rectangle Area(Vector2 a, Vector2 b)
    {
        Vector2 min = Vector2.Min(a, b), max = Vector2.Max(a, b);
        return new((int)MathF.Floor(min.X), (int)MathF.Floor(min.Y), (int)MathF.Ceiling(max.X - min.X), (int)MathF.Ceiling(max.Y - min.Y));
    }

    public IReadOnlyList<LoennField> Fields()
    {
        MapObject? item = document.Room?.Objects.FirstOrDefault(row => row.Key == primary);
        if (item == null) return [];
        if (inspected == item) return currentFields;
        inspected = item;
        currentDefinition = ContextDefinition(item, definitions.GetValueOrDefault((item.Layer, item.Name)));
        var attrs = new Dictionary<string, object>(item.Data.Attributes ?? []);
        var fields = new List<LoennField> { new("x", "number", 0f, [], true), new("y", "number", 0f, [], true) };
        if (CanSize(item, true)) fields.Add(new("width", "integer", item.Width, [], true, Size(item, true, 0), Size(item, true, int.MaxValue)));
        if (CanSize(item, false)) fields.Add(new("height", "integer", item.Height, [], true, Size(item, false, 0), Size(item, false, int.MaxValue)));
        foreach (var field in currentDefinition?.Fields ?? [])
            if (field.Name is not ("id" or "x" or "y" or "width" or "height" or "nodes")) fields.Add(field);
        foreach (var (key, value) in attrs)
            if (key is not ("id" or "x" or "y" or "width" or "height" or "nodes") && !key.StartsWith('_') &&
                currentDefinition?.HiddenFields?.Contains(key) != true && !fields.Any(field => field.Name == key))
                fields.Add(new(key, LoennDefinitions.Infer(value), value, [], true));
        return currentFields = fields.ToArray();
    }

    private LoennDefinition? ContextDefinition(MapObject item, LoennDefinition? definition)
    {
        if (definition == null || reader == null) return definition;
        try
        {
            return reader.ReadObject(definition.Plugin, definition.Name, ObjectContext(item), RoomContext(),
                path => Thumbnail(path) is { } image ? new Point(image.Width, image.Height) : null).FirstOrDefault() ?? definition;
        }
        catch (Exception error) { Logger.Log(LogLevel.Warn, "LiveMapEditor", $"{item.Name}: {error.Message}"); return definition; }
    }

    private static Dictionary<string, object> ObjectContext(MapObject item) => new(item.Data.Attributes ?? [])
        { ["nodes"] = item.Nodes.Select(MapObject.NodePosition).ToArray() };

    private Dictionary<string, object> RoomContext()
    {
        var bounds = level?.Session.LevelData.Bounds ?? default;
        return new() { ["name"] = level?.Session.Level ?? "", ["width"] = bounds.Width, ["height"] = bounds.Height };
    }

    public object? Value(LoennField field) => Selected?.Data.Attributes?.GetValueOrDefault(field.Name) ?? field.Default;
    public void Set(LoennField field, object value)
    {
        if (Selected is not { } selected) return;
        if (field.HasValidator && reader != null && Definition(selected) is { } schema)
        {
            var targets = Visible.Where(item => selection.Contains(item.Key) && item.Name == selected.Name);
            var context = RoomContext();
            foreach (var target in targets)
                if (reader.Validate(schema, field, value, ObjectContext(target), context) is { } reason)
                { document.Report(reason); return; }
        }
        if (field.Name is "x" or "y" && value is float coordinate)
        {
            Vector2 next = selected.Position;
            if (field.Name == "x") next.X = coordinate; else next.Y = coordinate;
            Change(selected.Move(next, withNodes: Geometry(selected)?.Polygon is LoennPolygon.AnchorAndNodes or LoennPolygon.NodesOnly));
        }
        else if (selection.Count > 1 && document.Room is { } room)
        {
            document.CommitObjects(room.Objects.Select(item => selection.Contains(item.Key) && item.Name == selected.Name && item.Layer == selected.Layer
                ? item.Attribute(field.Name, value) : item).ToArray());
        }
        else Change(selected.Attribute(field.Name, value));
    }
    public void Edit(LoennField field)
    {
        document.FocusExternal("Object/" + field.Name, Value(field) is { } value ? LoennDefinitions.Text(value) : "", text =>
        {
            if (StyleEditor.TryParse(field, text, out var result)) Set(field, result);
            else document.Report("Invalid " + field.Name);
        }, field.Type is "multiline" or "textarea" or "textArea");
    }

    public void EditNode(bool x)
    {
        if (Selected is not { } item || nodeIndex < 0 || nodeIndex >= item.Nodes.Length) return;
        string axis = x ? "x" : "y";
        var field = new LoennField(axis, "number", 0f, [], true);
        var nodes = item.Nodes.Select(MapBinary.Copy).ToArray();
        int index = nodeIndex;
        document.FocusExternal("Node/" + axis, LoennDefinitions.Text(nodes[index].AttrFloat(axis)), text =>
        {
            if (Selected?.Key != item.Key || !StyleEditor.TryParse(field, text, out var result) || result is not float number) return;
            Vector2 next = MapObject.NodePosition(nodes[index]);
            if (x) next.X = number; else next.Y = number;
            MapObject.SetNodePosition(nodes[index], next);
            Change(item.WithNodes(nodes));
        });
    }
}
