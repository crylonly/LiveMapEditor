using System.Globalization;
using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Monocle;

namespace Celeste.Mod.LiveMapEditor;

internal enum DecalTool { Select, Delete }

internal sealed partial class DecalEditor : IEditorPalette
{
    private readonly ConcurrentDictionary<string, MapDocument> documents = new(StringComparer.OrdinalIgnoreCase);
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<MapData, LoadedMap> loadedMaps = new();
    private sealed record LoadedMap(MapSource Source, string? Hash);
    private readonly ConditionalWeakTable<Level, object> loads = new();
    private readonly DecalRuntime runtime = new();
    private readonly HashSet<Guid> selected = [];
    private readonly bool[] hidden = new bool[2];
    private DecalEntry[] clipboard = [];
    private DecalEntry[]? dragStart;
    private Vector2 dragAnchor;
    private Vector2? boxStart;
    private Vector2 boxEnd;
    private string? inputField;
    private string inputText = "";
    private bool replaceText;
    private int caret;
    private DecalEntry[]? previewStart;
    private bool fieldChanged;
    private Action<string>? externalText;
    private bool externalLive;
    private bool multilineText;
    private Vector2 lastPick;
    private Guid lastPicked;
    private Level? activeLevel;
    private object? boundLoad;

    public TileRuntime Tiles { get; } = new();
    public StyleRuntime Styles { get; } = new();
    public ObjectRuntime Objects { get; } = new();
    public DecalCatalog Catalog { get; } = new();
    private MaterialStore? materials;
    public MaterialStore Materials => materials ??= new(Path.Combine(Everest.PathSettings, "LiveMapEditor-materials.jsonl"));
    private MaterialPreset? placementPreset;
    public DecalEntry? PresetDecal { get; private set; }
    public MapDocument? Document { get; private set; }
    public RoomDocument? Room { get; private set; }
    public DecalAsset? Asset { get; private set; }
    public DecalTool Tool { get; private set; }
    public bool Placing { get; private set; }
    public void SetTool(DecalTool tool)
    {
        Tool = tool;
        Placing = false;
        PresetDecal = null;
        placementBaseline = placementColorBefore = placementNumberBefore = null;
        placementPreset = null;
    }
    public DecalLayer Layer { get; private set; }
    public bool Snap { get; set; } = true;
    public string Folder { get; private set; } = "";
    public string Search { get; private set; } = "";
    public int Scroll { get; set; }
    public string Status { get; private set; } = "";
    public string? LastSaved { get; private set; }
    public float WarningTime { get; private set; }
    public bool Typing => inputField != null;
    public bool TypingIn(string prefix) => inputField?.StartsWith(prefix, StringComparison.Ordinal) == true;
    public Session? ActiveSession => activeLevel?.Session;
    public Action<MapDocument>? Saved { get; set; }
    public void QuietStatus(string message) => Status = message;
    public bool WorkingPreview => previewStart != null || Transforming || CapturesPointer || Picking != ColorDrag.None;
    public bool CapturesPointer => dragStart != null || boxStart.HasValue;
    private Func<DecalLayer, bool?>? decalFilter;
    public bool OwnHidden(DecalLayer layer) => hidden[(int)layer];
    public bool Hidden(DecalLayer layer) => decalFilter?.Invoke(layer) ?? OwnHidden(layer);
    public void SetDecalFilter(Func<DecalLayer, bool?>? filter) { decalFilter = filter; ApplyVisibility(); PruneSelection(); }
    public IReadOnlyCollection<Guid> Selection => selected;
    public IEnumerable<DecalEntry> Selected => Room?.Decals.Where(entry => selected.Contains(entry.Id)) ?? [];
    public (Vector2 Start, Vector2 End)? SelectionBox => boxStart is { } start ? (start, boxEnd) : null;
    public static readonly string[] PropertyNames = ["X", "Y", "Scale X", "Scale Y", "Rotation", "Depth", "Color", "Alpha", "Texture", "Layer"];
    private bool? relativeBatchValues;
    private bool relativeInput;
    public bool RelativeBatchValues => selected.Count > 1 && relativeBatchValues != false;
    public void ToggleBatchValues() => relativeBatchValues = !RelativeBatchValues;
    public Vector2 ToWorld(Vector2 local) => runtime.RoomOrigin + local;
    public bool Visual(DecalEntry entry, out DecalVisual visual) => runtime.TryVisual(entry, out visual);

    public void Load()
    {
        On.Celeste.MapData.Load += TrackMapLoad;
        runtime.Load();
        Styles.Load();
        Objects.Load();
        TextInputEXT.TextInput += EnterChar;
        Everest.Events.Level.OnCreatePauseMenuButtons += WarnPauseMenu;
    }

    public void Unload()
    {
        On.Celeste.MapData.Load -= TrackMapLoad;
        Everest.Events.Level.OnCreatePauseMenuButtons -= WarnPauseMenu;
        TextInputEXT.TextInput -= EnterChar;
        Close();
        runtime.Detach();
        runtime.Unload();
        Styles.Unload();
        Objects.Unload();
    }

    private void WarnPauseMenu(Level level, TextMenu menu, bool minimal)
    {
        if (Find(level)?.Dirty == true)
            menu.Insert(0, new TextMenu.SubHeader(L("LiveMapEditor: unsaved map edits")));
    }

    public MapDocument? Find(Level level) => documents.GetValueOrDefault(level.Session.MapData.Filepath);

    private void TrackMapLoad(On.Celeste.MapData.orig_Load orig, MapData map)
    {
        MapSource source = new("", null, MapSource.Unknown);
        FileStream? file = null;
        string? hash = null;
        try
        {
            source = MapSource.Resolve(map.Filepath);
            if (source.File is { } path)
            {
                MapSave.CheckPath(path);
                file = new(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                hash = MapSave.Hash(file);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
            Logger.Log(LogLevel.Warn, "LiveMapEditor", error.Message);
        }
        using (file)
        {
            orig(map);
            try
            {
                if (hash != null && MapSource.Resolve(map.Filepath) != source)
                    hash = null;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
            {
                hash = null;
                Logger.Log(LogLevel.Warn, "LiveMapEditor", error.Message);
            }
            loadedMaps.Remove(map);
            loadedMaps.Add(map, new(source, hash));
        }
    }

    public void Open(Level level)
    {
        activeLevel = level;
        try
        {
            Catalog.Refresh();
            MapData map = level.Session.MapData;
            var document = documents.GetOrAdd(map.Filepath, path =>
            {
                MapSource source = MapSource.Resolve(path);
                string? hash = loadedMaps.TryGetValue(map, out var loaded) && loaded.Source == source ? loaded.Hash : null;
                return new MapDocument(path, source, hash);
            });
            Document = document;
            Room = document.Room(level.Session.Level);
            Tiles.Bind(level, document);
            RebindRoom(level);
            Status = document.Dirty ? "Unsaved changes" : "";
        }
        catch (Exception error)
        {
            Document = null;
            Room = null;
            Report("Map unavailable: " + error.Message);
        }
    }

    public void RebindRoom(Level level)
    {
        if (Room is not { } current) return;
        Objects.Bind(level, current);
        loads.TryGetValue(level, out object? load);
        if (!runtime.IsBound(level, current) || !ReferenceEquals(load, boundLoad))
        {
            runtime.Bind(level, current, level.Entities.OfType<Decal>().Concat(level.Entities.ToAdd.OfType<Decal>()));
            boundLoad = load;
        }
        ApplyVisibility();
    }

    public void Close()
    {
        AcceptText();
        ClosePalette();
        FinishDrag();
        SetTool(DecalTool.Select);
        boxStart = null;
        selected.Clear();
        runtime.Visibility(_ => true);
        Styles.ClearHidden();
        activeLevel = null;
    }

    public void End(Level level)
    {
        if (Find(level)?.Dirty == true)
        {
            WarningTime = 6;
            Logger.Log(LogLevel.Warn, "LiveMapEditor", "Map has unsaved edits. Reopen the same map to save.");
        }
        runtime.Detach(level);
        Tiles.End(level);
        Styles.End(level);
        Objects.End(level);
    }

    public void Tick(Level? scene, float delta)
    {
        WarningTime = MathF.Max(0, WarningTime - delta);
        if (scene is { Completed: true } && Find(scene)?.Dirty == true)
            WarningTime = 6;
        if (activeLevel != null)
            ApplyVisibility();
        if (scene != null && Objects.RetryPending(scene) is { } status)
            Status = status;
    }

    public void LoadChapter(MapData map, Action load, Func<Level> loaded)
    {
        var document = documents.GetValueOrDefault(map.Filepath);
        if (document == null)
        {
            Styles.LoadChapter(map, null, load, loaded);
            return;
        }
        Dictionary<string, LevelData>? rooms = null;
        List<(LevelData Room, string Solids, string Bg)>? originals = null;
        try
        {
            foreach (RoomDocument room in document.OpenRooms)
            {
                RoomTileLayer fg = room.Tiles(TileLayer.Foreground);
                RoomTileLayer bg = room.Tiles(TileLayer.Background);
                bool changedFg = fg.Revision != 0 && fg.Changed;
                bool changedBg = bg.Revision != 0 && bg.Changed;
                if (!changedFg && !changedBg)
                    continue;
                rooms ??= map.Levels.ToDictionary(native => native.Name);
                if (!rooms.TryGetValue(room.Name, out LevelData? data))
                    continue;
                (originals ??= []).Add((data, data.Solids, data.Bg));
                if (changedFg) data.Solids = fg.Text();
                if (changedBg) data.Bg = bg.Text();
            }
            Styles.LoadChapter(map, document, load, loaded);
        }
        finally
        {
            if (originals != null)
                foreach (var (room, solids, bg) in originals)
                    (room.Solids, room.Bg) = (solids, bg);
        }
    }

    public void LoadRoom(Level level, Action load)
    {
        var document = Find(level);
        if (document == null)
        {
            Objects.LoadRoom(level, null, load);
            return;
        }
        var room = document.ExistingRoom(level.Session.Level);
        if (room != null && !ReferenceEquals(room.Decals, room.Original) && !room.Decals.SequenceEqual(room.Original))
        {
            LevelData data = level.Session.LevelData;
            var (oldFg, oldBg) = (data.FgDecals, data.BgDecals);
            try
            {
                data.FgDecals = room.Decals.Where(entry => entry.Layer == DecalLayer.Foreground).Select(entry => entry.RuntimeData()).ToList();
                data.BgDecals = room.Decals.Where(entry => entry.Layer == DecalLayer.Background).Select(entry => entry.RuntimeData()).ToList();
                Objects.LoadRoom(level, room, load);
            }
            finally { (data.FgDecals, data.BgDecals) = (oldFg, oldBg); }
        }
        else
            Objects.LoadRoom(level, room, load);

        // The loader can run on a worker. Bind the native decals on the game thread.
        loads.AddOrUpdate(level, new object());
    }

    public void Navigate(string folder)
    {
        if (Folder == folder && Search.Length == 0)
            return;
        Folder = folder;
        Search = "";
        Scroll = 0;
    }

    public void SearchAssets(string query)
    {
        if (Search == query) return;
        Search = query;
        Scroll = 0;
    }

    public void Choose(DecalAsset asset)
    {
        placementPreset = null;
        Asset = asset;
        Tool = DecalTool.Select;
        Placing = true;
        placementLinkScale = false;
        SetPlacementBaseline(CreatePlacement(asset));
        selected.Clear();
    }

    public void ChoosePreset(DecalAsset asset, MaterialPreset preset)
    {
        Choose(asset);
        SetPlacementBaseline(DecalEntry.Read(preset.Map, (DecalLayer)preset.Layer));
        placementPreset = preset;
    }

    public void SetLayer(DecalLayer layer)
    {
        Layer = layer;
        if (Placing && PresetDecal is { } draft) SetPlacement(draft with { Layer = layer });
    }

    public void MoveSelectionToLayer(DecalLayer layer)
    {
        AcceptText();
        if (!Editable(layer)) { Report("Show the destination layer first."); return; }
        EditSelection(entry => entry with { Layer = layer });
    }
    public void ToggleHidden(DecalLayer layer)
    {
        hidden[(int)layer] = !OwnHidden(layer);
        PruneSelection();
        ApplyVisibility();
    }
    public bool Editable(DecalLayer layer) => !Hidden(layer);

    private void ApplyVisibility() => runtime.Visibility(layer => !Hidden(layer));
    private void PruneSelection() => selected.RemoveWhere(id =>
        Room?.Decals.Any(entry => entry.Id == id && Editable(entry.Layer)) != true);

    public Vector2 PlacementAt(Vector2 world)
    {
        Vector2 local = world - runtime.RoomOrigin;
        float step = Snap ? MapInspection.TileSize : 1;
        return new Vector2(MathF.Round(local.X / step), MathF.Round(local.Y / step)) * step;
    }

    public DecalEntry? Place(Vector2 world)
    {
        if (Room == null || Asset == null || !Editable(Layer))
            return null;
        DecalEntry entry = PresetDecal is { } preset
            ? preset with { Id = Guid.NewGuid(), Layer = Layer, Position = PlacementAt(world) }
            : new(Guid.NewGuid(), Asset.Path + ".png", PlacementAt(world), Vector2.One, 0, "", Layer);
        if (!Change([.. Room.Decals, entry])) return null;
        inspectorBaseline.TryAdd(entry.Id, entry);
        Materials.Used(placementPreset is { } custom ? MaterialKey.Preset(custom) : MaterialKey.Decal(Asset),
            placementPreset?.Label ?? Asset.Path);
        return entry;
    }

    public void Input(EditorInput input, Vector2 mouse, Vector2? world)
    {
        if (inputField != null)
        {
            UpdateText(input);
            return;
        }
        bool control = input.Held(Keys.LeftControl) || input.Held(Keys.RightControl);
        bool shift = input.Held(Keys.LeftShift) || input.Held(Keys.RightShift);
        if (control && input.Pressed(Keys.Z)) Undo();
        if (control && input.Pressed(Keys.Y)) Redo();
        if (control && input.Pressed(Keys.C)) clipboard = Selected.ToArray();
        if (control && input.Pressed(Keys.V) && world is { } paste) Paste(paste);
        if (input.Pressed(Keys.Delete)) DeleteSelection();

        if (input.Pressed(Keys.Escape) || (world.HasValue && input.RightPressed))
        {
            FinishDrag();
            boxStart = null;
            if (Placing)
                SetTool(DecalTool.Select);
            else
                selected.Clear();
        }

        if (world is { } position)
        {
            if (input.LeftPressed)
            {
                if (control && Tool == DecalTool.Select && !Placing)
                {
                    if (!shift)
                        selected.Clear();
                    boxStart = boxEnd = position;
                }
                else
                    WorldPress(mouse, position, shift);
            }
            if (input.LeftHeld)
            {
                if (boxStart.HasValue)
                    boxEnd = position;
                if (dragStart != null)
                    Drag(position, shift);
            }
        }

        if (!input.LeftHeld)
        {
            FinishDrag();
            if (boxStart is { } start)
                BoxSelect(start, boxEnd, shift);
            boxStart = null;
        }
    }

    private void WorldPress(Vector2 mouse, Vector2 world, bool shift)
    {
        if (Room == null)
            return;
        if (Placing)
        {
            Place(world);
            return;
        }
        var hits = Hits(world).ToArray();
        DecalEntry? hit = hits.FirstOrDefault();
        if (hits.Length > 1 && Tool == DecalTool.Select && selected.Count <= 1 && !shift && Vector2.DistanceSquared(lastPick, mouse) <= 16)
        {
            int previous = Array.FindIndex(hits, entry => entry.Id == lastPicked);
            hit = hits[(previous + 1) % hits.Length];
        }
        lastPick = mouse;
        lastPicked = hit?.Id ?? Guid.Empty;

        if (Tool == DecalTool.Delete)
        {
            if (hit != null && selected.Contains(hit.Id))
                DeleteSelection();
            else if (hit != null)
                Change(Room.Decals.Where(entry => entry.Id != hit.Id).ToArray());
            return;
        }
        if (hit == null)
        {
            if (!shift)
                selected.Clear();
            boxStart = boxEnd = world;
            return;
        }
        if (shift)
        {
            if (!selected.Add(hit.Id))
                selected.Remove(hit.Id);
            return;
        }
        if (!selected.Contains(hit.Id))
        {
            selected.Clear();
            selected.Add(hit.Id);
        }
        dragStart = Room.Decals;
        dragAnchor = world;
    }

    private void Drag(Vector2 world, bool precise)
    {
        if (Room == null || dragStart == null)
            return;
        Vector2 delta = world - dragAnchor;
        if (precise) delta *= .2f;
        if (Snap && !precise)
        {
            const int step = MapInspection.TileSize;
            delta = new Vector2(MathF.Round(delta.X / step), MathF.Round(delta.Y / step)) * step;
        }
        DecalEntry[] next = dragStart.Select(entry => selected.Contains(entry.Id)
            ? entry with { Position = entry.Position + delta } : entry).ToArray();
        if (!next.SequenceEqual(Room.Decals))
            Apply(next);
    }

    public void FinishDrag()
    {
        if (dragStart != null && Room != null)
            Document?.Commit(Room, dragStart, Room.Decals);
        dragStart = null;
    }

    public void FinishPointer()
    {
        FinishDrag();
        boxStart = null;
    }

    public void CancelPointer()
    {
        if (dragStart is { } before && !Apply(before))
            FinishDrag();
        dragStart = null;
        boxStart = null;
        if (Picking != ColorDrag.None) RevertPreview(syncPalette: true);
    }

    private void BoxSelect(Vector2 a, Vector2 b, bool append)
    {
        if (Room == null || Vector2.DistanceSquared(a, b) < 0.1f)
            return;
        if (!append)
            selected.Clear();
        Vector2 min = Vector2.Min(a, b);
        Vector2 max = Vector2.Max(a, b);
        foreach (DecalEntry entry in Room.Decals)
        {
            if (!Editable(entry.Layer) || !runtime.TryVisual(entry, out DecalVisual v))
                continue;
            Vector2 tl = v.Corner(0), tr = v.Corner(1), br = v.Corner(2), bl = v.Corner(3);
            Vector2 low = Vector2.Min(Vector2.Min(tl, tr), Vector2.Min(bl, br));
            Vector2 high = Vector2.Max(Vector2.Max(tl, tr), Vector2.Max(bl, br));
            if (low.X <= max.X && high.X >= min.X && low.Y <= max.Y && high.Y >= min.Y)
                selected.Add(entry.Id);
        }
    }

    public void Paste(Vector2 world)
    {
        if (Room == null || clipboard.Length == 0)
            return;
        Vector2 offset = PlacementAt(world) - clipboard[0].Position;
        var pasted = clipboard.Where(entry => Editable(entry.Layer))
            .Select(entry => entry with { Id = Guid.NewGuid(), Position = entry.Position + offset }).ToArray();
        if (pasted.Length > 0 && Change([.. Room.Decals, .. pasted]))
        {
            foreach (var entry in pasted) inspectorBaseline.TryAdd(entry.Id, entry);
            selected.Clear();
            selected.UnionWith(pasted.Select(entry => entry.Id));
        }
    }

    public void DeleteSelection() =>
        Change(Room?.Decals.Where(entry => !selected.Contains(entry.Id) || !Editable(entry.Layer)).ToArray() ?? []);

    private void EditSelection(Func<DecalEntry, DecalEntry> edit)
    {
        if (Placing && PresetDecal is { } draft)
        {
            SetPlacement(edit(draft));
            return;
        }
        if (Room != null)
            Change(Room.Decals.Select(entry => selected.Contains(entry.Id) && Editable(entry.Layer) ? edit(entry) : entry).ToArray());
    }

    private bool Change(DecalEntry[] next)
    {
        if (Room == null || Document == null)
            return false;
        FinishDrag();
        DecalEntry[] before = Room.Decals;
        if (before.SequenceEqual(next) || !Apply(next))
            return false;
        Document.Commit(Room, before, next);
        Status = "Unsaved changes";
        PruneSelection();
        return true;
    }

    private bool Apply(DecalEntry[] next)
    {
        if (Room == null)
            return false;
        try
        {
            runtime.Sync(next);
            Room.Decals = next;
            ApplyVisibility();
            return true;
        }
        catch (Exception error)
        {
            Report("Decal update failed: " + error.Message);
            return false;
        }
    }

    public void Undo() => History(false);
    public void Redo() => History(true);

    private void History(bool forward)
    {
        CancelReplacement();
        FinishDrag();
        FinishPreview();
        if (Document == null || Room == null)
            return;
        if (!Document.Replay(forward, out TileEdit? edit, out bool style, out RoomDocument? objects))
            return;
        string? report = null;
        try
        {
            if (objects != null)
                report = Objects.Sync(objects);
            else if (style)
                Styles.Sync(Document.Styles);
            else if (edit != null ? !Tiles.Sync(edit, forward) : !Apply(Room.Decals))
            {
                Document.Replay(!forward, out _, out _, out _);
                if (edit != null)
                    Report("Move the player clear of the edited tile first.");
                return;
            }
        }
        catch (Exception error)
        {
            Document.Replay(!forward, out _, out _, out _);
            Report("History update failed: " + error.Message);
            return;
        }
        PruneSelection();
        if (report != null) { Report(report); return; }
        Status = Document.Dirty ? "Unsaved changes" : "";
    }

    public void FinishSaveEdits()
    {
        FinishTransform(cancel: false);
        CancelReplacement();
        FinishDrag();
        FinishPreview();
    }

    public string? Save(string? path = null, string? expectedHash = null)
    {
        if (Document is not { } document) return L(MapSource.Unknown);
        try
        {
            LastSaved = path == null ? document.SaveOriginal() : document.SaveAs(path, expectedHash);
        }
        catch (Exception error)
        {
            Report("Save failed: " + error.Message);
            return L(error.Message);
        }

        Status = document.Styles.Tree(StyleLayer.Background).Concat(document.Styles.Tree(StyleLayer.Foreground))
            .Any(row => row.Depth >= 2) ? "Saved · nested Apply preview requires LiveMapEditor on this Everest version"
            : "Saved  " + Path.GetFileName(LastSaved);
        Logger.Log(LogLevel.Info, "LiveMapEditor", LastSaved);
        try { Saved?.Invoke(document); }
        catch (Exception error) { Report("Map saved; recovery history could not be marked: " + error.Message); }
        return null;
    }

    public bool CommitStyle(StyleState state)
    {
        if (Document?.Commit(state) != true) return false;
        Status = "Unsaved changes";
        return true;
    }

    public bool CommitObjects(MapObject[] state)
    {
        if (Room == null || Document?.Commit(Room, state) != true) return false;
        string? issue = Objects.Sync(Room);
        if (issue != null) Report(issue);
        else Status = "Unsaved changes";
        return true;
    }

    public void CommitTiles(TileEdit edit)
    {
        Document?.Commit(edit);
        if (edit.Changes.Length > 0)
            Status = "Unsaved changes";
    }

    public void Report(string message)
    {
        Status = message;
        Logger.Log(LogLevel.Warn, "LiveMapEditor", message);
    }

    public string Field(string name)
    {
        if (inputField == name)
            return inputText;
        if (name == "Search")
            return Search;
        if (name == "Alpha" && InspectorDecals.Select(entry => ReadColor(entry).A).Distinct().Take(2).Count() > 1)
            return "Mixed";
        if (name == "Color" && selected.Count > 1)
        {
            var colors = Selected.Select(ReadColor).Distinct().ToArray();
            if (colors.Length == 1)
                return Hex(colors[0].R, colors[0].G, colors[0].B, colors[0].A, Selected.Any(entry => entry.Color.TrimStart('#').Length == 8));
            if (colors.Length > 1)
                return colors.All(c => c.R == colors[0].R && c.G == colors[0].G && c.B == colors[0].B)
                    ? Hex(colors[0].R, colors[0].G, colors[0].B, 255, includeAlpha: false) : "Mixed";
        }
        string[] values = InspectorDecals.Select(entry => Value(entry, name)).Distinct().Take(2).ToArray();
        return values.Length == 1 ? values[0] : values.Length == 0 ? "" : "Mixed";
    }

    public bool EditingField(string name) => inputField == name;

    public string FieldCaption(string name, string placeholder = "")
    {
        string value = Field(name);
        if (EditingField(name))
            return replaceText ? value : value.Insert(caret, "|");
        if (value.Length == 0 && placeholder.Length > 0)
            return placeholder;
        if (name == "Alpha" && value != "Mixed")
            value += "%";
        return name + "  " + value;
    }

    public void Focus(string name)
    {
        if ((name != "Search" && !HasInspectorDecal) || inputField == name)
            return;
        AcceptText();
        relativeInput = !PaletteOpen && RelativeBatchValues && NumericBatchField(name);
        BeginText(name, relativeInput ? "0" : Field(name));
    }

    public void FocusExternal(string name, string initial, Action<string> save, bool multiline = false, bool live = false)
    {
        if (inputField == name) return;
        AcceptText();
        externalText = save;
        externalLive = live;
        multilineText = multiline;
        BeginText(name, initial);
    }

    private void BeginText(string name, string initial)
    {
        inputText = initial;
        inputField = name;
        caret = inputText.Length;
        replaceText = true;
        fieldChanged = false;
        TextInputEXT.StartTextInput();
    }

    private void Blur()
    {
        if (inputField != null)
            TextInputEXT.StopTextInput();
        inputField = null;
        externalText = null;
        externalLive = false;
        multilineText = false;
        relativeInput = false;
    }

    public void CancelText()
    {
        if (inputField == null)
            return;
        bool color = inputField is "Color" or "RGB";
        Blur();
        RevertPreview(color);
    }

    public void UpdateText(EditorInput input)
    {
        if (inputField == null)
            return;
        if (input.Pressed(Keys.Escape))
        {
            CancelText();
            return;
        }
        if (input.Pressed(Keys.A) && (input.Held(Keys.LeftControl) || input.Held(Keys.RightControl)))
            replaceText = true;
        if (input.Pressed(Keys.V) && (input.Held(Keys.LeftControl) || input.Held(Keys.RightControl)) &&
            EditorClipboard.Read() is { Length: > 0 } paste)
        {
            int cap = externalText != null ? 16384 : 256;
            string text = new(paste.Take(cap).Where(ch => !char.IsControl(ch) || multilineText && ch == '\n').ToArray());
            if (replaceText) { inputText = ""; caret = 0; }
            text = text[..Math.Min(text.Length, Math.Max(0, cap - inputText.Length))];
            inputText = inputText.Insert(caret, text);
            caret += text.Length;
            replaceText = false;
            InputChanged();
        }
        if (input.Pressed(Keys.Left) || input.Pressed(Keys.Home))
        {
            caret = replaceText || input.Pressed(Keys.Home) ? 0 : Math.Max(0, caret - 1);
            replaceText = false;
        }
        if (input.Pressed(Keys.Right) || input.Pressed(Keys.End))
        {
            caret = replaceText || input.Pressed(Keys.End) ? inputText.Length : Math.Min(inputText.Length, caret + 1);
            replaceText = false;
        }
        bool back = input.Pressed(Keys.Back);
        if (back || input.Pressed(Keys.Delete))
        {
            if (replaceText)
            {
                caret = 0;
                inputText = "";
            }
            else if (back ? caret > 0 : caret < inputText.Length)
                inputText = inputText.Remove(back ? --caret : caret, 1);
            replaceText = false;
            InputChanged();
        }
        if (input.Pressed(Keys.Enter))
        {
            if (multilineText && !(input.Held(Keys.LeftControl) || input.Held(Keys.RightControl)))
                EnterChar('\n');
            else
                AcceptText();
        }
    }

    public void ReplaceTextValue(string value)
    {
        foreach (char digit in value) EnterChar(digit);
        AcceptText();
    }

    private void EnterChar(char value)
    {
        if (inputField == null || (activeLevel == null && !TypingIn("Runtime/") && !TypingIn("Chapter/")) || (char.IsControl(value) && !(multilineText && value == '\n')) ||
            (inputText.Length >= (externalText != null ? 16384 : 256) && !replaceText))
            return;
        if (replaceText)
        {
            inputText = "";
            caret = 0;
            replaceText = false;
        }
        inputText = inputText.Insert(caret++, value.ToString());
        InputChanged();
    }

    private void InputChanged()
    {
        fieldChanged = true;
        if (externalText != null)
        {
            if (externalLive) externalText(inputText);
            return;
        }
        if (inputField == "Search")
        {
            SearchAssets(inputText);
        }
        else if (inputField is { } field && !relativeInput && IsLiveField(field) && ApplyLiveField(field, inputText.Trim())
            && (field is "Color" or "RGB"))
            SyncPalette();
    }

    private static bool IsLiveField(string field) => field is "Color" or "RGB" or "Alpha" or "Depth";
    private static bool NumericBatchField(string field) => field is "X" or "Y" or "Scale X" or "Scale Y" or "Rotation" or "Depth" or "Alpha";

    private bool ApplyLiveField(string field, string value)
    {
        if (field == "Alpha")
        {
            if (!byte.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out byte percent) || percent > 100)
                return false;
            byte alpha = ToByte(percent / 100f);
            PreviewSelection(entry => entry with { Color = WithAlpha(entry, alpha) });
            return true;
        }
        if (field == "Depth")
        {
            if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int depth))
                return false;
            PreviewSelection(entry => entry with { Depth = depth });
            return true;
        }
        if (field == "RGB")
        {
            if (!TryRgb(value, out Color rgb))
                return false;
            PreviewSelection(entry => entry with { Color = WithRgb(entry, rgb) });
            return true;
        }
        string hex = value.TrimStart('#');
        if (hex.Length is not (6 or 8) || !hex.All(Uri.IsHexDigit))
            return false;
        PreviewSelection(entry => entry with { Color = hex.Length == 8 ? hex.ToUpperInvariant() :
            WithRgb(entry, Calc.HexToColorWithAlpha(hex)) });
        return true;
    }

    public void AcceptText()
    {
        string? field = inputField;
        var external = externalText;
        string value = external != null ? inputText : inputText.Trim();
        bool changed = fieldChanged;
        bool relative = relativeInput;
        Blur();
        if (external != null)
        {
            if (changed) external(value);
            return;
        }
        if (field is null or "Search" || !fieldChanged)
            return;
        if (relative && field == "Depth")
        {
            if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int delta) ||
                Selected.Any(entry => (long)runtime.EffectiveDepth(entry) + delta is < int.MinValue or > int.MaxValue))
            { Report("Enter a depth offset that keeps each depth in the 32-bit range."); return; }
            if (delta != 0) EditSelection(entry => entry with { Depth = runtime.EffectiveDepth(entry) + delta });
            return;
        }
        if (relative && field == "Alpha")
        {
            if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int percent) || percent is < -100 or > 100)
            { Report("Enter an alpha offset from -100 to 100 percentage points."); return; }
            if (percent != 0) EditSelection(entry => entry with { Color = WithAlpha(entry,
                ToByte(Math.Clamp(ReadColor(entry).A / 255f + percent / 100f, 0, 1))) });
            return;
        }
        if (IsLiveField(field))
        {
            bool color = field is "Color" or "RGB";
            if (field == "Color" && value.Length == 0)
                PreviewSelection(entry => entry with { Color = "" });
            else if (!ApplyLiveField(field, value))
            {
                RevertPreview(color);
                Report(field switch
                {
                    "Depth" => "Enter a signed 32-bit integer.",
                    "RGB" => "Enter three RGB values from 0 to 255.",
                    "Alpha" => "Enter an alpha percentage from 0 to 100.",
                    _ => "Color needs 6 or 8 hex digits."
                });
            }
            FinishPreview();
            if (color)
                SyncPalette();
            return;
        }
        if (field == "Texture")
        {
            if (Catalog.Resolve(value) is { } asset)
                EditSelection(entry => entry with { Texture = asset.Path + ".png" });
            else
                Report("Unknown Decal texture.");
            return;
        }
        if (!float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out float number)
            || !float.IsFinite(number) || MathF.Abs(number) > 1_000_000)
        {
            Report("Enter a finite number.");
            return;
        }
        EditSelection(entry => Numeric(entry, field, number, relative));
    }

    private string Value(DecalEntry entry, string name)
    {
        float number = name switch
        {
            "X" => entry.Position.X, "Y" => entry.Position.Y, "Scale X" => entry.Scale.X,
            "Scale Y" => entry.Scale.Y, "Rotation" => entry.Rotation, _ => 0
        };
        return name switch
        {
            "Texture" => entry.Texture,
            "Layer" => entry.Layer == DecalLayer.Foreground ? "FG" : "BG",
            "Color" => entry.Color.Length == 0 ? "FFFFFF" : entry.Color,
            "RGB" => RgbText(ReadColor(entry)),
            "Alpha" => MathF.Round(ReadColor(entry).A * (100f / 255)).ToString(CultureInfo.InvariantCulture),
            "Depth" => runtime.EffectiveDepth(entry).ToString(CultureInfo.InvariantCulture),
            _ => number.ToString("G9", CultureInfo.InvariantCulture)
        };
    }
}
