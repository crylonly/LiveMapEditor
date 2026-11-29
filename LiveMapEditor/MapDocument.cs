using Microsoft.Xna.Framework;
using System.Collections.Concurrent;
using Element = Celeste.BinaryPacker.Element;

namespace Celeste.Mod.LiveMapEditor;

internal enum DecalLayer { Foreground, Background }

internal sealed record DecalEntry(Guid Id, string Texture, Vector2 Position, Vector2 Scale, float Rotation,
    string Color, DecalLayer Layer, int? Depth = null, float? Parallax = null, Element? Original = null)
{
    public static DecalEntry Read(Element node, DecalLayer layer) => new(Guid.NewGuid(),
        node.Attr("texture"), new(node.AttrFloat("x"), node.AttrFloat("y")),
        new(node.AttrFloat("scaleX", 1), node.AttrFloat("scaleY", 1)), node.AttrFloat("rotation"),
        node.Attr("color"), layer, node.HasAttr("depth") ? node.AttrInt("depth") : null,
        node.HasAttr("parallax") ? node.AttrFloat("parallax") : null, node);

    public DecalData RuntimeData() => new()
    {
        Texture = Texture, Position = Position, Scale = Scale, Rotation = Rotation,
        ColorHex = Color, Depth = Depth, Parallax = Parallax
    };

    public Element Pack()
    {
        Element node = Original == null ? new Element { Name = "decal" } : MapBinary.Copy(Original);
        var attrs = node.Attributes ??= new(StringComparer.Ordinal);
        void Set(string key, object value, bool changed)
        {
            if (Original == null || changed)
                attrs[key] = value;
        }
        Set("texture", Texture, Texture != Original?.Attr("texture"));
        Set("x", Position.X, Original?.HasAttr("x") != true || Position.X != Original.AttrFloat("x"));
        Set("y", Position.Y, Original?.HasAttr("y") != true || Position.Y != Original.AttrFloat("y"));
        Set("scaleX", Scale.X, Original?.HasAttr("scaleX") != true || Scale.X != Original.AttrFloat("scaleX", 1));
        Set("scaleY", Scale.Y, Original?.HasAttr("scaleY") != true || Scale.Y != Original.AttrFloat("scaleY", 1));
        if (Rotation != 0 || Original?.HasAttr("rotation") == true)
            Set("rotation", Rotation, Rotation != Original?.AttrFloat("rotation"));
        if (Color.Length > 0 || Original?.HasAttr("color") == true)
            Set("color", Color, Color != Original?.Attr("color"));
        if (Depth is { } depth)
            Set("depth", depth, Original?.HasAttr("depth") != true || depth != Original.AttrInt("depth"));
        if (Parallax is { } parallax)
            Set("parallax", parallax, parallax != Original?.AttrFloat("parallax"));
        return node;
    }
}

internal sealed partial class RoomDocument(string name, DecalEntry[] decals, RoomTileLayer foreground, RoomTileLayer background)
{
    public const string RoomNamePrefix = "lvl_";
    public string Name { get; } = name;
    public DecalEntry[] Decals { get; set; } = decals;
    public DecalEntry[] Original { get; } = decals;
    public DecalEntry[] Saved { get; set; } = decals;
    public RoomTileLayer Tiles(TileLayer layer) => layer == TileLayer.Foreground ? foreground : background;
    public bool Dirty => !Decals.SequenceEqual(Saved) || foreground.Dirty || background.Dirty || !Objects.SequenceEqual(SavedObjects);
    public bool Changed => !Decals.SequenceEqual(Original) || foreground.Changed || background.Changed || !Objects.SequenceEqual(OriginalObjects);

    public void MarkSaved()
    {
        Saved = Decals;
        SavedObjects = Objects;
        foreground.MarkSaved();
        background.MarkSaved();
    }
}

internal sealed class MapDocument
{
    private readonly Element root;
    private readonly ConcurrentDictionary<string, RoomDocument> rooms = new(StringComparer.Ordinal);
    private readonly Stack<EditOperation> undo = new();
    private readonly Stack<EditOperation> redo = new();
    private sealed record EditOperation(Action Undo, Action Redo, TileEdit? Tiles = null, bool Style = false, RoomDocument? Objects = null);
    public StyleState OriginalStyles => originalStyles ??= StyleState.Read(root);
    private StyleState? originalStyles, styles, savedStyles;
    private HashSet<int>? objectIds;
    private int nextObjectId;
    public StyleState Styles => styles ?? OriginalStyles;
    public StyleState? ModifiedStyles => ReferenceEquals(styles, originalStyles) ? null : styles;

    private readonly string loadingPath;
    private readonly MapSource source;
    private readonly string? sourceProblem;
    private string? sourceHash;

    public MapDocument(string path, MapSource source, string? sourceHash)
    {
        loadingPath = path;
        this.source = source;
        FileStream? guard = null;
        try
        {
            if (source.File is { } file && sourceHash != null)
            {
                MapSave.CheckPath(file);
                guard = new(file, FileMode.Open, FileAccess.Read, FileShare.Read);
                if (MapSave.Hash(guard) == sourceHash && MapSource.Resolve(path) == source)
                    this.sourceHash = sourceHash;
                else
                    sourceProblem = MapSource.Conflict;
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            sourceProblem = error.Message;
        }
        using (guard)
        {
            root = BinaryPacker.FromBinary(path) ?? throw new InvalidDataException("The original map could not be read.");
            if (this.sourceHash != null && MapSource.Resolve(path) != source)
            {
                this.sourceHash = null;
                sourceProblem = MapSource.Conflict;
            }
        }
    }
    public EnvironmentDefaults Environment { get; private set; }
    public long Revision { get; private set; }
    public string SourceFingerprint => fingerprint ??= MapBinary.Fingerprint(root);
    private string? fingerprint;
    private EnvironmentDefaults savedEnvironment;
    public bool Dirty => Environment != savedEnvironment ||
        !ReferenceEquals(styles ?? originalStyles, savedStyles ?? originalStyles) || rooms.Values.Any(room => room.Dirty);
    public bool CanUndo => undo.Count > 0;
    public bool CanRedo => redo.Count > 0;

    public IEnumerable<RoomDocument> OpenRooms => rooms.Values;
    public RoomDocument? ExistingRoom(string name) => rooms.GetValueOrDefault(name);

    public RoomDocument Room(string name) => rooms.GetOrAdd(name, ReadRoom);

    private RoomDocument ReadRoom(string name) => ReadRoom(FindRoom(root, name), name);

    private static RoomDocument ReadRoom(Element node, string name)
    {
        int width = (int)MathF.Ceiling(node.AttrInt("width") / 8f);
        int height = (int)MathF.Ceiling(node.AttrInt("height") / 8f);
        RoomTileLayer ReadTiles(string layer) => new(MapBinary.Children(node)
            .FirstOrDefault(element => element.Name == layer)?.Attr("innerText") ?? "", width, height);
        var room = new RoomDocument(name, MapBinary.Children(node)
            .Where(list => list.Name is "fgdecals" or "bgdecals")
            .SelectMany(list => MapBinary.Children(list).Where(element => element.Name == "decal")
                .Select(element => DecalEntry.Read(element,
                    list.Name == "fgdecals" ? DecalLayer.Foreground : DecalLayer.Background))).ToArray(),
            ReadTiles("solids"), ReadTiles("bg"));
        room.ReadObjects(node);
        return room;
    }

    public bool Commit(RoomDocument room, DecalEntry[] before, DecalEntry[] after)
    {
        if (before.SequenceEqual(after))
            return false;
        var edit = new EditOperation(() => room.Decals = before, () => room.Decals = after);
        edit.Redo();
        undo.Push(edit);
        redo.Clear();
        Revision++;
        return true;
    }

    public void Commit(TileEdit edit)
    {
        if (edit.Changes.Length == 0)
            return;
        undo.Push(new EditOperation(() => edit.Apply(false), () => edit.Apply(true), edit));
        redo.Clear();
        Revision++;
    }

    public bool Commit(StyleState after)
    {
        StyleState before = Styles;
        if (ReferenceEquals(before, after)) return false;
        styles = after;
        undo.Push(new EditOperation(() => styles = before, () => styles = after, Style: true));
        redo.Clear();
        Revision++;
        return true;
    }

    public bool CommitEnvironment(EnvironmentDefaults after)
    {
        var before = Environment;
        if (after == before) return false;
        Environment = after;
        undo.Push(new EditOperation(() => Environment = before, () => Environment = after));
        redo.Clear();
        Revision++;
        return true;
    }

    public int AllocateObjectId()
    {
        if (objectIds == null)
        {
            var levels = MapBinary.Children(root).FirstOrDefault(node => node.Name == "levels");
            objectIds = levels == null ? [] : MapBinary.Children(levels).SelectMany(MapBinary.Children)
                .Where(node => node.Name is "entities" or "triggers").SelectMany(MapBinary.Children)
                .Select(node => node.AttrInt("id", -1)).Where(id => id is >= 0 and < 10_000_000).ToHashSet();
            foreach (int id in rooms.Values.SelectMany(room => room.Objects).Select(item => item.Data.AttrInt("id", -1)))
                if (id is >= 0 and < 10_000_000) objectIds.Add(id);
            nextObjectId = objectIds.Count == 0 ? 0 : objectIds.Max() + 1;
        }
        const int limit = 10_000_000;
        for (int attempt = 0; attempt < limit; attempt++)
        {
            int candidate = nextObjectId++ % limit;
            if (objectIds.Add(candidate)) return candidate;
        }
        throw new InvalidOperationException("No remaining map object IDs.");
    }

    public bool Commit(RoomDocument room, MapObject[] after)
    {
        MapObject[] before = room.Objects;
        if (before.SequenceEqual(after)) return false;
        room.Objects = after;
        undo.Push(new EditOperation(() => room.Objects = before, () => room.Objects = after, Objects: room));
        redo.Clear();
        Revision++;
        return true;
    }

    public bool Replay(bool forward, out TileEdit? tiles, out bool style, out RoomDocument? objects)
    {
        var source = forward ? redo : undo;
        var destination = forward ? undo : redo;
        tiles = null;
        style = false;
        objects = null;
        if (!source.TryPop(out var edit))
            return false;
        if (forward) edit.Redo(); else edit.Undo();
        destination.Push(edit);
        Revision++;
        tiles = edit.Tiles;
        style = edit.Style;
        objects = edit.Objects;
        return true;
    }

    public Element Snapshot()
    {
        Element clone = MapBinary.Copy(root);
        if (!Environment.Empty)
        {
            var children = clone.Children ??= [];
            var meta = children.FirstOrDefault(node => node.Name == "meta");
            if (meta == null) children.Insert(0, meta = new Element { Name = "meta" });
            var attributes = meta.Attributes ??= new(StringComparer.Ordinal);
            if (Environment.Darkness is { } darkness) attributes["DarknessAlpha"] = darkness;
            if (Environment.BloomBase is { } bloomBase) attributes["BloomBase"] = bloomBase;
            if (Environment.BloomStrength is { } strength) attributes["BloomStrength"] = strength;
            if (Environment.Grade is { } grade) attributes["ColorGrade"] = grade;
        }
        if (!ReferenceEquals(Styles, OriginalStyles)) Styles.Pack(clone, OriginalStyles);
        foreach (RoomDocument room in rooms.Values.Where(room => room.Changed))
        {
            Element node = FindRoom(clone, room.Name);
            PackLayer(node, room, DecalLayer.Foreground, "fgdecals");
            PackLayer(node, room, DecalLayer.Background, "bgdecals");
            room.Tiles(TileLayer.Foreground).Pack(node, "solids");
            room.Tiles(TileLayer.Background).Pack(node, "bg");
            MapObject.Pack(node, room.OriginalObjects, room.Objects);
        }

        return clone;
    }

    public string SuggestedSavePath()
    {
        string name = Path.GetFileName((root.Package ?? "map").Replace('\\', '/'));
        name = string.Concat(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
        if (string.IsNullOrWhiteSpace(name))
            name = "map";
        return Path.Combine(MapSave.ExportDirectory, $"{name}-edited-{DateTime.Now:yyyyMMdd-HHmmss-fff}.bin");
    }

    public string SaveOriginal()
    {
        if (source.File is not { } path || sourceHash == null)
            throw new IOException(sourceProblem ?? source.Blocked ?? MapSource.Unknown);
        void VerifySource()
        {
            MapSource selected = MapSource.Resolve(loadingPath);
            if (selected.File == null || !MapSave.SamePath(selected.File, path) || selected.VirtualPath != source.VirtualPath)
                throw new IOException(MapSource.Conflict);
        }
        VerifySource();
        sourceHash = MapSave.Write(path, Snapshot(), sourceHash, MapSource.Conflict, VerifySource);
        fingerprint = sourceHash;
        MarkSaved();
        return path;
    }

    public string SaveAsPath(string input)
    {
        string path = MapSave.ExportPath(input);
        string? current = MapSource.Resolve(loadingPath).File;
        if (source.File != null && MapSave.SamePath(path, source.File) ||
            current != null && MapSave.SamePath(path, current))
            throw new IOException("Choose a separate file. Use Save to update the source map.");
        return path;
    }

    public string SaveAs(string path, string? expectedHash)
    {
        path = SaveAsPath(path);
        MapSave.Write(path, Snapshot(), expectedHash, MapSave.DestinationChanged);
        MarkSaved();
        return path;
    }

    private void MarkSaved()
    {
        savedStyles = Styles;
        savedEnvironment = Environment;
        foreach (RoomDocument room in rooms.Values)
            room.MarkSaved();
    }

    public Action Restore(string path, IEnumerable<string> names)
    {
        if (Dirty || CanUndo || CanRedo) throw new InvalidOperationException("This chapter already has an edit session.");
        Element restored = BinaryPacker.FromBinary(path) ?? throw new InvalidDataException("Invalid recovery map.");
        if (restored.Package != root.Package || restored.Name != root.Name)
            throw new InvalidDataException("Recovery map package does not match.");
        List<RoomDocument> replacement = [];
        foreach (string name in names)
        {
            Element originalRoom = FindRoom(root, name);
            Element savedRoom = FindRoom(restored, name);
            if (MapBinary.Equivalent(originalRoom, savedRoom)) continue;
            var room = ReadRoom(originalRoom, name);
            var saved = ReadRoom(savedRoom, name);
            bool Changed(params string[] layers) => layers.Any(layer =>
                !MapBinary.Equivalent(Child(originalRoom, layer), Child(savedRoom, layer)));
            if (Changed("fgdecals", "bgdecals")) room.Decals = saved.Decals;
            if (Changed("entities", "triggers"))
            {
                room.Objects = saved.Objects;
                try { room.RebuildObjectData(); }
                catch (Exception error)
                {
                    throw new InvalidDataException($"Recovery objects in room '{name}' are invalid: {error.Message}", error);
                }
            }
            foreach (TileLayer layer in Enum.GetValues<TileLayer>())
            {
                var target = room.Tiles(layer);
                var source = saved.Tiles(layer);
                if (target.Width != source.Width || target.Height != source.Height)
                    throw new InvalidDataException("Recovery room dimensions do not match.");
                for (int i = 0; i < target.Width * target.Height; i++) target[i] = source[i];
            }
            replacement.Add(room);
        }
        Element? beforeMeta = Child(root, "meta"), afterMeta = Child(restored, "meta");
        bool Different(string name) => afterMeta?.HasAttr(name) == true &&
            (beforeMeta?.HasAttr(name) != true || !Equals(beforeMeta.Attributes[name], afterMeta.Attributes[name]));
        float? Number(string name) => Different(name) ? afterMeta!.AttrFloat(name) : null;
        var recoveredEnvironment = new EnvironmentDefaults(Number("DarknessAlpha"), Number("BloomBase"),
            Number("BloomStrength"), Different("ColorGrade") ? afterMeta!.Attr("ColorGrade") : null);
        var recoveredStyles = MapBinary.Equivalent(Child(root, "Style"), Child(restored, "Style")) ?
            null : StyleState.Read(restored);
        var previousRooms = replacement.Select(room => (room.Name, Previous: ExistingRoom(room.Name))).ToArray();
        var previousStyles = styles;
        var previousEnvironment = Environment;
        long previousRevision = Revision;
        foreach (RoomDocument room in replacement) rooms[room.Name] = room;
        styles = recoveredStyles;
        Environment = recoveredEnvironment;
        objectIds = null;
        Revision++;
        return () =>
        {
            foreach (var (name, previous) in previousRooms)
            {
                if (previous == null) rooms.TryRemove(name, out _);
                else rooms[name] = previous;
            }
            styles = previousStyles;
            Environment = previousEnvironment;
            objectIds = null;
            Revision = previousRevision;
        };
    }

    private static Element? Child(Element element, string key) =>
        MapBinary.Children(element).FirstOrDefault(child => child.Name == key);

    private static Element FindRoom(Element tree, string name)
    {
        Element? levels = MapBinary.Children(tree).FirstOrDefault(element => element.Name == "levels");
        return levels == null ? throw new InvalidDataException("The map has no levels node.")
            : MapBinary.Children(levels).FirstOrDefault(element => element.Name == "level"
                && RuntimeRoomName(element.Attr("name")).SequenceEqual(name))
                ?? throw new InvalidDataException($"Room '{name}' is absent from the original map.");
    }

    private static ReadOnlySpan<char> RuntimeRoomName(string packedName)
    {
        ReadOnlySpan<char> name = packedName.AsSpan();
        int tag = name.IndexOf(':');
        if (tag >= 0) name = name[..tag];
        return name.StartsWith(RoomDocument.RoomNamePrefix, StringComparison.Ordinal)
            ? name[RoomDocument.RoomNamePrefix.Length..] : name;
    }

    private static void PackLayer(Element node, RoomDocument room, DecalLayer layer, string name)
    {
        DecalEntry[] items = room.Decals.Where(entry => entry.Layer == layer).ToArray();
        if (items.SequenceEqual(room.Original.Where(entry => entry.Layer == layer)))
            return;
        var children = node.Children ??= [];
        Element? container = children.FirstOrDefault(child => child.Name == name);
        if (container == null)
        {
            container = new Element { Name = name };
            children.Add(container);
        }
        Queue<Element> remaining = new(items.Select(entry => entry.Pack()));
        List<Element> packed = [];
        foreach (Element child in MapBinary.Children(container))
        {
            if (child.Name != "decal")
                packed.Add(child);
            else if (remaining.TryDequeue(out var replacement))
                packed.Add(replacement);
        }
        packed.AddRange(remaining);
        container.Children = packed;
    }
}
