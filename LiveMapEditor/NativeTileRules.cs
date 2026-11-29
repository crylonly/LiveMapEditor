using System.Collections;
using System.Linq.Expressions;
using System.Reflection;
using System.Xml;
using Microsoft.Xna.Framework;
using Monocle;

namespace Celeste.Mod.LiveMapEditor;

internal sealed record TileAsset(char Id, string Name, string Path, MTexture? Thumbnail);

internal static class NativeTileRules
{
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private static readonly FieldInfo lookup = typeof(Autotiler).GetField("lookup", Instance)!;
    private static readonly Type terrain = lookup.FieldType.GetGenericArguments()[1];
    private static readonly FieldInfo scanWidth = terrain.GetField("ScanWidth", Instance)!;
    private static readonly FieldInfo scanHeight = terrain.GetField("ScanHeight", Instance)!;
    private static readonly FieldInfo customFills = terrain.GetField("CustomFills", Instance)!;
    private static readonly MethodInfo tileHandler = typeof(Autotiler).GetMethod("TileHandler", Instance)!;
    private static readonly Func<Autotiler, VirtualMap<char>, int, int, Rectangle, char, Autotiler.Behaviour, object?> getRule = CreateRuleReader();
    private static readonly Func<object, List<MTexture>> textures = Getter<List<MTexture>>(tileHandler.ReturnType, "Textures");
    private static readonly Func<object, List<string>> overlays = Getter<List<string>>(tileHandler.ReturnType, "OverlapSprites");
    private static readonly FieldInfo animationTiles = typeof(AnimatedTiles).GetField("tiles", Instance)!;
    private static readonly Func<AnimatedTiles, int, int, IList?> animationCell = CreateAnimationReader();
    private static readonly Func<object, int> animationId = Getter<int>(
        animationTiles.FieldType.GetGenericArguments()[0].GetGenericArguments()[0], "AnimationID");

    public static Autotiler Autotiler(TileLayer layer) => layer == TileLayer.Foreground ? GFX.FGAutotiler : GFX.BGAutotiler;

    public static Point Radius(Autotiler tiler)
    {
        Point size = new(2, 2);
        foreach (object rule in ((IDictionary)lookup.GetValue(tiler)!).Values)
        {
            int padding = (((IList?)customFills.GetValue(rule))?.Count ?? 0) + 1;
            size.X = Math.Max(size.X, (int)scanWidth.GetValue(rule)! / 2 + padding);
            size.Y = Math.Max(size.Y, (int)scanHeight.GetValue(rule)! / 2 + padding);
        }
        return size;
    }

    public static TileAsset[] Catalog(MapData map, TileLayer layer)
    {
        bool foreground = layer == TileLayer.Foreground;
        string file = (foreground ? map.Data.Meta?.ForegroundTiles : map.Data.Meta?.BackgroundTiles)
            ?? (foreground ? "Graphics/ForegroundTiles.xml" : "Graphics/BackgroundTiles.xml");
        var xml = new Dictionary<char, (string Name, string Path)>();
        try
        {
            foreach (XmlElement node in Calc.LoadContentXML(file).GetElementsByTagName("Tileset").OfType<XmlElement>())
            {
                string id = node.GetAttribute("id");
                if (id.Length == 0) continue;
                string path = node.GetAttribute("path");
                string name = node.GetAttribute("displayName");
                if (name.Length == 0) name = node.GetAttribute("name");
                if (name.Length == 0) name = Path.GetFileNameWithoutExtension(path);
                xml[id[0]] = (name, path);
            }
        }
        catch (Exception error)
        {
            Logger.Log(LogLevel.Warn, "LiveMapEditor", $"Could not read tileset labels from {file}: {error.Message}");
        }
        var rules = (IDictionary)lookup.GetValue(Autotiler(layer))!;
        return rules.Keys.Cast<char>().Where(id => id is not ('0' or '\0')).Order().Select(id =>
        {
            xml.TryGetValue(id, out var info);
            string atlasKey = "tilesets/" + info.Path;
            MTexture? texture = !string.IsNullOrEmpty(info.Path) && GFX.Game.Has(atlasKey) ? GFX.Game[atlasKey] : null;
            return new TileAsset(id, string.IsNullOrEmpty(info.Name) ? $"Tile {id}" : info.Name, info.Path ?? "", texture);
        }).ToArray();
    }

    public static void Refresh(Autotiler tiler, TileLayer layer, VirtualMap<char> chars, TileGrid grid,
        AnimatedTiles animated, Point p, bool scenery, int seed)
    {
        var behaviour = new Autotiler.Behaviour { EdgesExtend = true, PaddingIgnoreOutOfLevel = layer == TileLayer.Foreground };
        object? rule = getRule(tiler, chars, p.X, p.Y, Rectangle.Empty, '0', behaviour);
        List<MTexture>? variants = rule != null ? textures(rule) : null;
        MTexture? old = grid.Tiles[p.X, p.Y];
        uint pick = unchecked((uint)((seed * 16777619) ^ (p.X * 73856093) ^ (p.Y * 19349663)));
        if (!scenery)
        {
            if (variants is not { Count: > 0 }) grid.Tiles[p.X, p.Y] = null;
            else if (old == null || !variants.Contains(old)) grid.Tiles[p.X, p.Y] = variants[(int)(pick % variants.Count)];
        }

        IList? cell = animationCell(animated, p.X, p.Y);
        List<string>? names = rule != null ? overlays(rule) : null;
        if (names is not { Count: > 0 })
        {
            cell?.Clear();
            return;
        }
        var bank = animated.Bank.AnimationsByName;
        if (cell is { Count: 1 } && names.Any(name => bank.TryGetValue(name, out var entry) && entry.ID == animationId(cell[0]!)))
            return;
        cell?.Clear();
        string next = names[(int)((pick >> 12) % names.Count)];
        if (!string.IsNullOrEmpty(next) && bank.ContainsKey(next))
            animated.Set(p.X, p.Y, next, 1, 1);
    }

    private static Func<object, T> Getter<T>(Type owner, string name)
    {
        ParameterExpression instance = Expression.Parameter(typeof(object));
        return Expression.Lambda<Func<object, T>>(
            Expression.Field(Expression.Convert(instance, owner), owner.GetField(name, Instance)!),
            instance).Compile();
    }

    private static Func<Autotiler, VirtualMap<char>, int, int, Rectangle, char, Autotiler.Behaviour, object?> CreateRuleReader()
    {
        ParameterExpression self = Expression.Parameter(typeof(Autotiler));
        var arguments = tileHandler.GetParameters().Select(arg => Expression.Parameter(arg.ParameterType)).ToArray();
        return Expression.Lambda<Func<Autotiler, VirtualMap<char>, int, int, Rectangle, char, Autotiler.Behaviour, object?>>(
            Expression.Convert(Expression.Call(self, tileHandler, arguments), typeof(object)), [self, ..arguments]).Compile();
    }

    private static Func<AnimatedTiles, int, int, IList?> CreateAnimationReader()
    {
        ParameterExpression self = Expression.Parameter(typeof(AnimatedTiles));
        ParameterExpression x = Expression.Parameter(typeof(int)), y = Expression.Parameter(typeof(int));
        var field = Expression.Field(self, animationTiles);
        return Expression.Lambda<Func<AnimatedTiles, int, int, IList?>>(
            Expression.Convert(Expression.Property(field, "Item", x, y), typeof(IList)), self, x, y).Compile();
    }
}
