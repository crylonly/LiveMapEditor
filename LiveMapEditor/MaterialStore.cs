using System.Text.Json;
using Element = Celeste.BinaryPacker.Element;

namespace Celeste.Mod.LiveMapEditor;

internal enum MaterialKind { Decal, ForegroundTile, BackgroundTile, Styleground, Entity, Trigger }
internal enum MaterialView { Browse, Favorites, Recent, Presets }

internal sealed record MaterialKey(MaterialKind Kind, string Owner, string Name, string Placement = "")
{
    public static MaterialKey Decal(DecalAsset item) => new(MaterialKind.Decal, "", item.Key.ToLowerInvariant());
    public static MaterialKey Tile(TileLayer layer, TileAsset item) => new(layer == TileLayer.Foreground ?
        MaterialKind.ForegroundTile : MaterialKind.BackgroundTile, item.Path.ToLowerInvariant(), item.Id.ToString());
    public static MaterialKey Object(ObjectAsset item) => new(item.Definition.Plugin.Kind == LoennKind.Trigger ?
        MaterialKind.Trigger : MaterialKind.Entity, item.Source, item.Definition.Name, item.Placement.Name);
    public static MaterialKey Style(StyleAsset item) =>
        new(MaterialKind.Styleground, item.Source, item.Definition.Name,
            item.Placement.Name + (item.Placement.Data.GetValueOrDefault("atlas") is string atlas ? "|" + atlas : ""));
    public static MaterialKey Preset(MaterialPreset item) => new(item.Kind, "@preset", item.Id.ToString("N"));
}

internal sealed record MaterialEntry(MaterialKey Key, string Label);
internal sealed record MaterialPreset(Guid Id, MaterialKind Kind, string Label, string Owner, int Layer, Element Map);

internal sealed class MaterialStore
{
    private sealed record Scalar(string Type, JsonElement Value)
    {
        public static Scalar Read(object value) => new(value switch
        {
            bool => "boolean", byte => "byte", short => "short", int => "integer",
            float => "float", string => "string", _ => throw new InvalidDataException("Unsupported map field.")
        }, JsonSerializer.SerializeToElement(value));

        public object Unpack() => Type switch
        {
            "boolean" => Value.GetBoolean(),
            "byte" => Value.GetByte(),
            "short" => Value.GetInt16(),
            "integer" => Value.GetInt32(),
            "float" => Value.GetSingle(),
            "string" => Value.GetString() ?? throw new InvalidDataException("Missing string."),
            _ => throw new InvalidDataException("Unknown field type.")
        };
    }

    private sealed record MapNode(string Name, Dictionary<string, Scalar>? Attributes, MapNode[]? Children)
    {
        public static MapNode Pack(Element item) => new(item.Name, item.Attributes?.ToDictionary(pair => pair.Key,
            pair => Scalar.Read(pair.Value), StringComparer.Ordinal), item.Children?.Select(Pack).ToArray());
        public Element Unpack() => new()
        {
            Name = !string.IsNullOrWhiteSpace(Name) ? Name : throw new InvalidDataException("Missing type."),
            Attributes = Attributes?.ToDictionary(pair => pair.Key, pair => pair.Value.Unpack(), StringComparer.Ordinal),
            Children = Children?.Select(child => child.Unpack()).ToList()
        };
    }

    private sealed record PresetRow(Guid Id, MaterialKind Kind, string Label, string Owner, int Layer, MapNode Map)
    {
        public static PresetRow Pack(MaterialPreset preset) =>
            new(preset.Id, preset.Kind, preset.Label, preset.Owner, preset.Layer, MapNode.Pack(preset.Map));
        public MaterialPreset Unpack() => new(Id, Kind, Label, Owner, Layer, Map.Unpack());
    }

    private sealed record Row(string Type, MaterialEntry? Entry = null, PresetRow? Preset = null);
    private readonly Dictionary<MaterialKey, MaterialEntry> favorites = new();
    private readonly List<MaterialEntry> recent = [];
    private readonly List<MaterialPreset> presets = [];
    private readonly string file;
    public string Status { get; private set; } = "";

    public MaterialStore(string file)
    {
        this.file = file;
        if (!File.Exists(file)) return;
        try
        {
            int invalid = 0;
            foreach (string line in File.ReadLines(file))
            {
                try
                {
                    if (line.Length > 2_000_000) { invalid++; continue; }
                    Row? row = JsonSerializer.Deserialize<Row>(line);
                    if (row is { Entry: { } entry } && Valid(entry.Key) && !string.IsNullOrWhiteSpace(entry.Label))
                    {
                        if (row.Type == "favorite") favorites.TryAdd(entry.Key, entry);
                        else if (row.Type == "recent" && !recent.Any(existing => existing.Key == entry.Key)) recent.Add(entry);
                        else invalid++;
                    }
                    else if (row is { Type: "preset", Preset: { } preset } && Enum.IsDefined(preset.Kind) &&
                             preset.Owner != null && preset.Id != Guid.Empty && !string.IsNullOrWhiteSpace(preset.Label) &&
                             !presets.Any(existing => existing.Id == preset.Id))
                        presets.Add(preset.Unpack());
                    else invalid++;
                }
                catch (Exception error) when (error is JsonException or InvalidOperationException or InvalidDataException or
                                             FormatException or NullReferenceException or ArgumentException or OverflowException)
                { invalid++; }
            }
            if (invalid > 0) Status = F($"{invalid} unreadable material records skipped");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        { Status = "Material data could not be loaded: " + error.Message; }
    }

    private static bool Valid(MaterialKey? key) => key != null && Enum.IsDefined(key.Kind) &&
        key.Owner != null && key.Placement != null && !string.IsNullOrWhiteSpace(key.Name);

    public bool IsFavorite(MaterialKey key) => favorites.ContainsKey(key);
    public IEnumerable<MaterialEntry> Get(MaterialView view, MaterialKind kind) =>
        (view == MaterialView.Favorites ? favorites.Values.OrderBy(item => item.Label, StringComparer.OrdinalIgnoreCase) : recent.AsEnumerable())
        .Where(item => item.Key.Kind == kind);
    public IEnumerable<MaterialPreset> Presets(MaterialKind kind) => presets.Where(item => item.Kind == kind);
    public MaterialPreset? FindPreset(MaterialKey key) =>
        presets.FirstOrDefault(item => MaterialKey.Preset(item) == key);

    public void Favorite(MaterialKey key, string label)
    {
        if (!favorites.Remove(key)) favorites.Add(key, new(key, label));
        Save();
    }

    public void Used(MaterialKey key, string label)
    {
        if (recent.Count > 0 && recent[0].Key == key) return;
        recent.RemoveAll(item => item.Key == key);
        recent.Insert(0, new(key, label));
        int count = 0;
        recent.RemoveAll(item => item.Key.Kind == key.Kind && ++count > 80);
        Save();
    }

    public void SetPreset(MaterialPreset value, string label)
    {
        if (string.IsNullOrWhiteSpace(label)) { Status = "Enter a preset name"; return; }
        int index = presets.FindIndex(item => item.Id == value.Id);
        var next = value with { Label = label.Trim() };
        if (index < 0) presets.Add(next);
        else presets[index] = next;
        var key = MaterialKey.Preset(next);
        if (favorites.ContainsKey(key)) favorites[key] = new(key, next.Label);
        int recentIndex = recent.FindIndex(entry => entry.Key == key);
        if (recentIndex >= 0) recent[recentIndex] = new(key, next.Label);
        Save();
    }

    public void DeletePreset(Guid id)
    {
        var item = presets.FirstOrDefault(preset => preset.Id == id);
        if (item == null) return;
        presets.Remove(item);
        var key = MaterialKey.Preset(item);
        favorites.Remove(key);
        recent.RemoveAll(entry => entry.Key == key);
        Save();
    }

    private void Save()
    {
        string temp = file + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            using (var stream = File.Create(temp))
            using (var writer = new StreamWriter(stream))
            {
                foreach (MaterialEntry entry in favorites.Values) Write(new("favorite", entry));
                foreach (MaterialEntry entry in recent) Write(new("recent", entry));
                foreach (MaterialPreset preset in presets) Write(new("preset", Preset: PresetRow.Pack(preset)));
                writer.Flush();
                stream.Flush(true);
                void Write(Row row) => writer.WriteLine(JsonSerializer.Serialize(row));
            }
            File.Move(temp, file, overwrite: true);
            Status = "";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or JsonException or ArgumentException)
        { Status = "Material data could not be saved: " + error.Message; }
    }
}
