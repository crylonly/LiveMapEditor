using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using KeraLua;
using Microsoft.Xna.Framework;

namespace Celeste.Mod.LiveMapEditor;

internal sealed record LoennOption(string Label, object Value);
internal sealed record LoennPlacement(string Name, IReadOnlyDictionary<string, object> Data, Vector2[]? Nodes = null, Vector2 Offset = default, string? Display = null, string? Description = null);
internal sealed record LoennField(string Name, string Type, object? Default, LoennOption[] Options, bool Editable,
    double? Minimum = null, double? Maximum = null, string? Description = null, bool Alpha = false, bool AllowEmpty = false,
    bool HasValidator = false, bool TransformsText = false);
internal sealed record LoennDefinition(LoennPlugin Plugin, string Name, string Display, LoennPlacement[] Placements,
    LoennField[] Fields, bool Foreground, bool Background, string[] Diagnostics, LoennGeometry? Geometry = null,
    IReadOnlySet<string>? HiddenFields = null, string? Validation = null, string? Description = null);
internal enum LoennPolygon { None, AnchorAndNodes, NodesOnly }
internal sealed record LoennGeometry(bool? ResizeX, bool? ResizeY, int MinWidth, int MinHeight,
    int MaxWidth, int MaxHeight, int MinNodes, int MaxNodes, string NodeLine, string NodeVisibility,
    Rectangle? Selection, string? Texture, Vector2 Justification, Vector2 SpriteOffset, string? Category,
    IReadOnlyDictionary<int, Rectangle> NodeBounds, Rectangle? SpriteQuad, Vector2 SpriteScale, float SpriteRotation, Vector2 SpriteOriginOffset,
    LoennPolygon Polygon);

internal sealed class LoennDefinitions(LoennResources resources)
{
    private const long LuaMemory = 16 * 1024 * 1024;
    private const int TableLimit = 2048;
    private static readonly Lazy<string> bootstrap = new(() =>
    {
        var assembly = typeof(LoennDefinitions).Assembly;
        using var reader = new StreamReader(assembly.GetManifestResourceStream("Loenn/bootstrap.lua")!);
        return reader.ReadToEnd();
    });

    public IReadOnlyList<string> Diagnostics => resources.Diagnostics;

    public LoennDefinition[] Scan(LoennKind kind)
    {
        string? auditPath = Environment.GetEnvironmentVariable("LIVE_MAP_EDITOR_LOENN_DIAGNOSTICS");
        using var audit = string.IsNullOrWhiteSpace(auditPath) ? null : OpenAudit(auditPath, kind);
        Dictionary<string, LoennDefinition> results = new(StringComparer.Ordinal);
        foreach (LoennPlugin plugin in resources.Plugins.Where(plugin => plugin.Kind == kind))
        {
            try
            {
                Record(plugin, "discovered");
                var parsed = Read(plugin);
                if (parsed.Length == 0) Record(plugin, "no_handler");
                foreach (LoennDefinition definition in parsed)
                {
                    if (results.TryGetValue(definition.Name, out var previous))
                    {
                        resources.Diagnostics.Add($"{definition.Name}: {previous.Plugin.Source.Owner} replaced by {plugin.Source.Owner}");
                        Record(previous.Plugin, "overridden", previous.Name, reason: plugin.Source.Owner + "/" + plugin.Source.Path);
                    }
                    results[definition.Name] = definition;
                    foreach (string issue in definition.Diagnostics)
                    {
                        resources.Diagnostics.Add($"{plugin.Source.Owner}/{definition.Name}: {issue}");
                        Record(plugin, "optional_field_failed", definition.Name, reason: issue);
                    }
                }
            }
            catch (Exception error)
            {
                resources.Diagnostics.Add($"{plugin.Source.Owner}/{plugin.Source.Path}: {error.Message}");
                Record(plugin, "plugin_failed", reason: error.Message);
            }
        }
        if (audit != null)
            foreach (var definition in results.Values)
            {
                Record(definition.Plugin, definition.Placements.Length == 0 ? "type_without_placement" : "type_registered", definition.Name);
                foreach (var placement in definition.Placements)
                    Record(definition.Plugin, "placement_registered", definition.Name, placement.Name);
            }
        return results.Values.OrderBy(definition => definition.Plugin.Source.Owner).ThenBy(definition => definition.Display).ToArray();

        void Record(LoennPlugin plugin, string stage, string? id = null, string? placement = null, string? reason = null)
        {
            if (audit == null) return;
            audit.WriteLine(JsonSerializer.Serialize(new { stage, kind = kind.ToString(), owner = plugin.Source.Owner,
                path = plugin.Source.Path, id, placement, reason }));
        }
    }

    private StreamWriter? OpenAudit(string basePath, LoennKind kind)
    {
        try { return File.CreateText(basePath + "." + kind.ToString().ToLowerInvariant() + ".jsonl"); }
        catch (Exception error)
        {
            resources.Diagnostics.Add($"Cannot write Loenn catalog diagnostics: {error.Message}");
            return null;
        }
    }

    public LoennDefinition[] Read(LoennPlugin plugin, string? name = null, IReadOnlyDictionary<string, object>? properties = null,
        IReadOnlyDictionary<string, object>? room = null) => ReadObject(plugin, name, properties, room, null);

    public LoennDefinition[] ReadObject(LoennPlugin plugin, string? name, IReadOnlyDictionary<string, object>? properties,
        IReadOnlyDictionary<string, object>? room, Func<string, Point?>? textureSize)
    {
        long allocated = 0;
        LuaAlloc allocator = (_, address, previous, next) =>
        {
            long old = address == IntPtr.Zero ? 0 : (long)previous;
            long size = (long)next;
            if (size == 0)
            {
                if (address != IntPtr.Zero) Marshal.FreeHGlobal(address);
                allocated -= old;
                return IntPtr.Zero;
            }
            if (size < 0 || allocated - old + size > LuaMemory) return IntPtr.Zero;
            try
            {
                IntPtr pointer = address == IntPtr.Zero ? Marshal.AllocHGlobal((nint)size) :
                    Marshal.ReAllocHGlobal(address, (nint)size);
                allocated += size - old;
                return pointer;
            }
            catch (OutOfMemoryException) { return IntPtr.Zero; }
        };

        LuaFunction source = pointer =>
        {
            var stack = Lua.FromIntPtr(pointer);
            try
            {
                string? mod = stack.ToString(2);
                string? request = stack.ToString(1);
                LoennSource? file = request == null || mod == null ? null : resources.Find(mod, request);
                if (file == null || allocated + file.Text.Length * 8L + 65536 >= LuaMemory || !stack.CheckStack(3))
                    return 0;
                string text = stack.ToBoolean(3) ? file.Normalized : file.Text;
                if (allocated + text.Length * 8L + 65536 >= LuaMemory) return 0;
                stack.PushString(text);
                stack.PushString(file.Owner);
                stack.PushString(file.Owner + "/" + file.Path);
                return 3;
            }
            catch { return 0; }
        };
        LuaFunction dimensions = pointer =>
        {
            var stack = Lua.FromIntPtr(pointer);
            try
            {
                if (textureSize == null || stack.ToString(1) is not { } path || textureSize(path) is not { } size) return 0;
                stack.PushInteger(size.X);
                stack.PushInteger(size.Y);
                return 2;
            }
            catch { return 0; }
        };
        LuaFunction modExists = pointer =>
        {
            var stack = Lua.FromIntPtr(pointer);
            stack.PushBoolean(stack.ToString(1) is { } mod && resources.HasMod(mod));
            return 1;
        };
        LuaFunction translate = pointer =>
        {
            var stack = Lua.FromIntPtr(pointer);
            if (stack.ToString(1) is not { } mod || stack.ToString(2) is not { } key ||
                resources.Language(mod, key) is not { } value) return 0;
            stack.PushString(value);
            return 1;
        };
        try
        {
            using var lua = new Lua(allocator, IntPtr.Zero) { Encoding = Encoding.UTF8 };
            lua.OpenLibs();
            lua.PushCFunction(source);
            lua.SetGlobal("lmeSource");
            lua.PushCFunction(dimensions);
            lua.SetGlobal("lmeTextureSize");
            lua.PushCFunction(modExists);
            lua.SetGlobal("lmeModExists");
            lua.PushCFunction(translate);
            lua.SetGlobal("lmeTranslate");
            lua.PushString(plugin.Source.Owner);
            lua.SetGlobal("lmeOwner");
            Check(lua, lua.LoadBuffer(Encoding.UTF8.GetBytes(bootstrap.Value), "@LiveMapEditor", "t"));
            Check(lua, lua.PCall(0, 0, 0));
            lua.GetGlobal("lmeExtract");
            lua.PushString(plugin.Source.Path);
            lua.PushString(plugin.Kind switch { LoennKind.Styleground => "effect", LoennKind.Entity => "entity", _ => "trigger" });
            lua.PushString(Path.GetFileNameWithoutExtension(plugin.Source.Path));
            if (name == null) lua.PushNil(); else lua.PushString(name);
            PushTable(lua, properties);
            PushTable(lua, room);
            Check(lua, lua.PCall(5 + 1, 1, 0));
            var parsed = new List<LoennDefinition>();
            int root = lua.GetTop();
            for (int index = 1; index <= TableLimit; index++)
            {
                lua.RawGetInteger(root, index);
                int conversionBudget = 16000;
                var entry = Convert(lua, -1, 0, [], ref conversionBudget);
                lua.Pop(1);
                if (entry == null) break;
                var handler = Table(entry);
                if (conversionBudget <= 0)
                    resources.Diagnostics.Add($"{plugin.Source.Owner}/{plugin.Source.Path}/{handler.GetValueOrDefault("name")}: metadata table limit reached");
                if (handler.GetValueOrDefault("error") is string error)
                {
                    resources.Diagnostics.Add($"{plugin.Source.Owner}/{plugin.Source.Path}/{handler.GetValueOrDefault("name")}: {error}");
                    continue;
                }
                if (ToDefinition(plugin, handler) is { } definition) parsed.Add(definition);
            }
            return parsed.ToArray();
        }
        finally
        {
            GC.KeepAlive(allocator);
            GC.KeepAlive(source);
            GC.KeepAlive(dimensions);
            GC.KeepAlive(modExists);
            GC.KeepAlive(translate);
        }
    }

    public string? Validate(LoennDefinition definition, LoennField field, object value, Dictionary<string, object> properties,
        IReadOnlyDictionary<string, object> room)
    {
        properties["_lmeValidationField"] = field.Name;
        properties["_lmeValidationValue"] = value;
        properties["_lmeValidationText"] = Text(value);
        try
        {
            string? result = Read(definition.Plugin, definition.Name, properties, room).FirstOrDefault()?.Validation;
            return result == "ok" ? null : result ?? "Loenn could not validate this value.";
        }
        catch (Exception error) { return "Loenn validator: " + error.GetBaseException().Message; }
    }

    private static void Check(Lua lua, LuaStatus status)
    {
        if (status != LuaStatus.OK)
            throw new InvalidDataException(lua.ToString(-1) ?? $"Lua returned {status}");
    }

    private static void PushTable(Lua lua, IReadOnlyDictionary<string, object>? table)
    {
        lua.NewTable();
        if (table == null) return;
        foreach (var (key, value) in table.Take(TableLimit))
        {
            switch (value)
            {
                case bool boolean: lua.PushBoolean(boolean); break;
                case int integer: lua.PushInteger(integer); break;
                case byte small: lua.PushInteger(small); break;
                case short small: lua.PushInteger(small); break;
                case float number: lua.PushNumber(number); break;
                case double number: lua.PushNumber(number); break;
                case string text: lua.PushString(text.Length > 32768 ? text[..32768] : text); break;
                case Vector2[] nodes:
                    lua.NewTable();
                    for (int i = 0; i < Math.Min(nodes.Length, TableLimit); i++)
                    {
                        PushTable(lua, new Dictionary<string, object> { ["x"] = nodes[i].X, ["y"] = nodes[i].Y });
                        lua.RawSetInteger(-2, i + 1);
                    }
                    break;
                default: continue;
            }
            lua.SetField(-2, key);
        }
    }

    private static object? Convert(Lua lua, int index, int depth, HashSet<IntPtr> active, ref int budget)
    {
        if (budget-- <= 0) return null;
        switch (lua.Type(index))
        {
            case LuaType.Boolean: return lua.ToBoolean(index);
            case LuaType.String:
                string? text = lua.ToString(index);
                return text?.Length <= 32768 ? text : null;
            case LuaType.Number:
                if (lua.IsInteger(index) && lua.ToInteger(index) is >= int.MinValue and <= int.MaxValue)
                    return (int)lua.ToInteger(index);
                double number = lua.ToNumber(index);
                return double.IsFinite(number) && Math.Abs(number) <= float.MaxValue ? (float)number : null;
            case LuaType.Table:
                if (depth >= 12 || !lua.CheckStack(4)) return null;
                IntPtr pointer = lua.ToPointer(index);
                if (!active.Add(pointer)) return null;
                if (index < 0) index = lua.GetTop() + index + 1;
                var values = new Dictionary<object, object>();
                lua.PushNil();
                int count = 0;
                while (lua.Next(index))
                {
                    object? key = lua.Type(-2) switch
                    {
                        LuaType.String => lua.ToString(-2),
                        LuaType.Number when lua.IsInteger(-2) && lua.ToInteger(-2) is >= int.MinValue and <= int.MaxValue => (int)lua.ToInteger(-2),
                        _ => null
                    };
                    if (key != null && Convert(lua, -1, depth + 1, active, ref budget) is { } value)
                        values[key] = value;
                    lua.Pop(1);
                    if (++count < TableLimit && budget > 0) continue;
                    lua.Pop(1);
                    break;
                }
                active.Remove(pointer);
                return values;
            default: return null;
        }
    }

    private LoennDefinition? ToDefinition(LoennPlugin plugin, Dictionary<object, object> data)
    {
        if (data.GetValueOrDefault("name") is not string name || name.Length == 0) return null;
        string languagePath = plugin.Kind switch
        {
            LoennKind.Entity => "entities." + name,
            LoennKind.Trigger => "triggers." + name,
            _ => name == "parallax" ? "style.parallax" : "style.effects." + name
        };
        string? Lang(string key) => resources.Language(plugin.Source.Owner, key);
        var values = Primitives(Table(data.GetValueOrDefault("defaultData")));
        var placements = new List<LoennPlacement>();
        var placementData = Table(data.GetValueOrDefault("placements"));
        var placementDefaults = Table(Table(placementData.GetValueOrDefault("default")).GetValueOrDefault("data"));
        IEnumerable<object> entries = placementData.ContainsKey(1)
            ? placementData.Where(pair => pair.Key is int).OrderBy(pair => (int)pair.Key).Select(pair => pair.Value)
            : data.GetValueOrDefault("placements") is Dictionary<object, object> ? [placementData] : [];
        foreach (object raw in entries)
        {
            var placement = Table(raw);
            if (raw is not Dictionary<object, object>) continue;
            var overrides = Table(placement.GetValueOrDefault("data"));
            var merged = new Dictionary<string, object>(values);
            foreach (var (key, value) in Primitives(placementDefaults)) merged[key] = value;
            foreach (var (key, value) in Primitives(overrides)) merged[key] = value;
            var nodes = Table(overrides.GetValueOrDefault("nodes") ?? placementDefaults.GetValueOrDefault("nodes"))
                .Where(pair => pair.Key is int).OrderBy(pair => (int)pair.Key)
                .Select(pair => Table(pair.Value)).Select(node => Vector(node, "x", "y")).ToArray();
            var offset = Table(placement.GetValueOrDefault("offset"));
            string placementName = placement.GetValueOrDefault("name") as string ?? "nil";
            placements.Add(new LoennPlacement(placementName, merged, nodes, Vector(offset, "x", "y"),
                Lang($"{languagePath}.placements.name.{placementName}"),
                Lang($"{languagePath}.placements.description.{placementName}")));
        }
        if (plugin.Kind == LoennKind.Styleground)
        {
            foreach (var (key, value) in new (string, string)[] { ("only", "*"), ("exclude", ""), ("flag", ""), ("notflag", ""), ("tag", "") })
                values.TryAdd(key, value);
            if (placements.Count == 0) placements.Add(new LoennPlacement("Default", values));
        }

        Dictionary<object, object> info = Table(data.GetValueOrDefault("fieldInformation"));
        var order = Table(data.GetValueOrDefault("fieldOrder")).Where(pair => pair.Key is int)
            .OrderBy(pair => (int)pair.Key).Select(pair => pair.Value).OfType<string>();
        var ignored = Table(data.GetValueOrDefault("ignoredFields")).Values.OfType<string>().ToHashSet();
        // Lua's hash iteration order can change when a contextual definition is evaluated in a new VM.
        var remaining = values.Keys.Concat(placements.SelectMany(placement => placement.Data.Keys))
            .Concat(info.Keys.OfType<string>()).Order(StringComparer.Ordinal);
        var fields = order.Concat(remaining).Distinct().Where(key => !key.StartsWith('_') && !ignored.Contains(key))
            .Select(key =>
            {
                var field = Table(info.GetValueOrDefault(key));
                object? fallback = values.GetValueOrDefault(key) ?? placements.Select(p => p.Data.GetValueOrDefault(key)).FirstOrDefault(v => v != null);
                string type = (field.GetValueOrDefault("fieldType") as string ?? Infer(fallback)) switch
                {
                    "hexColor" or "hex_color" => "color",
                    "int" or "integerField" => "integer",
                    "bool" => "boolean",
                    string fieldType => fieldType
                };
                LoennOption[] options = Table(field.GetValueOrDefault("options"))
                    .OrderBy(pair => pair.Key is int index ? index : int.MaxValue)
                    .ThenBy(pair => pair.Key as string, StringComparer.Ordinal)
                    .Select(Option).OfType<LoennOption>().ToArray();
                return new LoennField(key, type, fallback, options, !Equals(field.GetValueOrDefault("editable"), false),
                    Number(field.GetValueOrDefault("minimumValue")), Number(field.GetValueOrDefault("maximumValue")),
                    Lang((plugin.Kind == LoennKind.Styleground ? languagePath + ".description." : languagePath + ".attributes.description.") + key)
                    ?? field.GetValueOrDefault("description") as string, Equals(field.GetValueOrDefault("useAlpha"), true),
                    Equals(field.GetValueOrDefault("allowEmpty"), true), Equals(field.GetValueOrDefault("hasValidator"), true),
                    Equals(field.GetValueOrDefault("transformsText"), true));
            }).ToArray();
        return new LoennDefinition(plugin, name, Lang(languagePath + ".name") ?? data.GetValueOrDefault("displayName") as string ?? name,
            placements.ToArray(), fields, !Equals(data.GetValueOrDefault("foreground"), false),
            !Equals(data.GetValueOrDefault("background"), false), Table(data.GetValueOrDefault("errors")).Values.OfType<string>().ToArray(),
            plugin.Kind == LoennKind.Styleground ? null : Geometry(Table(data.GetValueOrDefault("geometry"))), ignored,
            data.GetValueOrDefault("validation") as string, Lang(languagePath + ".description"));
    }

    private static LoennGeometry Geometry(Dictionary<object, object> data)
    {
        object? Pair(string key, int index) => Table(data.GetValueOrDefault(key)).GetValueOrDefault(index);
        int Size(string key, int index, int fallback) => Number(Pair(key, index)) is { } value && value is >= 0 and <= 65535 ? (int)value : fallback;
        Rectangle? selection = ReadRectangle(data.GetValueOrDefault("selection"));
        var nodeBounds = new Dictionary<int, Rectangle>();
        foreach (var (key, value) in Table(data.GetValueOrDefault("nodeBounds")))
            if (key is int index && ReadRectangle(value) is { } rect) nodeBounds[index - 1] = rect;
        var sprite = Table(data.GetValueOrDefault("sprite"));
        Vector2 justification = new((float)(Number(sprite.GetValueOrDefault("justifyX")) ?? .5),
            (float)(Number(sprite.GetValueOrDefault("justifyY")) ?? .5));
        return new LoennGeometry(Pair("resize", 1) as bool?, Pair("resize", 2) as bool?,
            Size("minimum", 1, 1), Size("minimum", 2, 1), Size("maximum", 1, 65535), Size("maximum", 2, 65535),
            Size("nodes", 1, 0), Pair("nodes", 2) is int maximum && maximum == -1 ? short.MaxValue : Size("nodes", 2, 0),
            data.GetValueOrDefault("line") as string ?? "line", data.GetValueOrDefault("nodeVisibility") as string ?? "selected",
            selection, sprite.GetValueOrDefault("texture") as string ?? data.GetValueOrDefault("texture") as string,
            justification, Vector(sprite, "x", "y"), data.GetValueOrDefault("category") as string, nodeBounds,
            ReadRectangle(sprite.GetValueOrDefault("quad")),
            new Vector2((float)(Number(sprite.GetValueOrDefault("sx")) ?? 1), (float)(Number(sprite.GetValueOrDefault("sy")) ?? 1)),
            (float)(Number(sprite.GetValueOrDefault("rotation")) ?? 0), Vector(sprite, "originX", "originY"),
            data.GetValueOrDefault("polygon") switch { "anchor" => LoennPolygon.AnchorAndNodes, "nodes" => LoennPolygon.NodesOnly, _ => LoennPolygon.None });
    }

    private static Rectangle? ReadRectangle(object? value)
    {
        var rect = Table(value);
        Vector2 size = Vector(rect, "width", "height");
        Vector2 origin = Vector(rect, "x", "y");
        return size.X is > 0 and < 65536 && size.Y is > 0 and < 65536 &&
            Math.Abs(origin.X) < 10_000_000 && Math.Abs(origin.Y) < 10_000_000
            ? new Rectangle((int)origin.X, (int)origin.Y, (int)size.X, (int)size.Y) : null;
    }

    private static Vector2 Vector(Dictionary<object, object> table, string x, string y) => new(
        (float)(Number(table.GetValueOrDefault(x)) ?? Number(table.GetValueOrDefault(1)) ?? 0),
        (float)(Number(table.GetValueOrDefault(y)) ?? Number(table.GetValueOrDefault(2)) ?? 0));

    private static LoennOption? Option(KeyValuePair<object, object> pair)
    {
        if (pair.Value is Dictionary<object, object> option)
        {
            object? value = option.GetValueOrDefault("value") ?? option.GetValueOrDefault(2) ?? option.GetValueOrDefault(1);
            object? label = option.GetValueOrDefault("name") ?? option.GetValueOrDefault("label") ?? option.GetValueOrDefault(1) ?? value;
            return Primitive(value) && label != null ? new LoennOption(Text(label), value!) : null;
        }
        return Primitive(pair.Value) ? new LoennOption(pair.Key is string text ? text : Text(pair.Value), pair.Value) : null;
    }

    private static Dictionary<object, object> Table(object? value) => value as Dictionary<object, object> ?? [];
    private static bool Primitive(object? value) => value is string or bool or int or float;
    private static Dictionary<string, object> Primitives(Dictionary<object, object> value) =>
        value.Where(pair => pair.Key is string && Primitive(pair.Value)).ToDictionary(pair => (string)pair.Key, pair => pair.Value);
    private static double? Number(object? value) => value is int integer ? integer : value is float number ? number : null;
    public static string Infer(object? value) => value switch { bool => "boolean", int or byte or short => "integer", float => "number", _ => "string" };
    public static string Text(object value) => value is bool b ? (b ? "true" : "false") :
        System.Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
    public static string Pretty(string name)
    {
        name = name[(name.LastIndexOf('/') + 1)..].Replace('_', ' ');
        return name.Length == 0 ? name : char.ToUpperInvariant(name[0]) + name[1..];
    }
}
