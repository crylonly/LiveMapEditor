using System.Runtime.CompilerServices;
using Microsoft.Xna.Framework;
using Element = Celeste.BinaryPacker.Element;

namespace Celeste.Mod.LiveMapEditor;

internal enum ObjectLayer { Entities, Triggers }
internal readonly record struct ObjectKey(ObjectLayer Layer, int Id);
internal sealed record MapObject(Guid Key, ObjectLayer Layer, Element Data)
{
    public int Id => Data.AttrInt("id", -1);
    public string Name => Data.Name;
    public Vector2 Position => new(Data.AttrFloat("x"), Data.AttrFloat("y"));
    public int Width => Data.AttrInt("width");
    public int Height => Data.AttrInt("height");
    public Element[] Nodes => MapBinary.Children(Data).Where(node => node.Name == "node").ToArray();
    public static Vector2 NodePosition(Element node) => new(node.AttrFloat("x"), node.AttrFloat("y"));
    public ObjectKey RuntimeKey => new(Layer, Id);

    public EntityData ToRuntime(LevelData room) => CreateEntityData(room, MapBinary.Copy(Data));

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "CreateEntityData")]
    private static extern EntityData CreateEntityData(LevelData room, Element element);

    public MapObject Attribute(string name, object value)
    {
        if (Equals(Data.Attributes?.GetValueOrDefault(name), value)) return this;
        Element result = MapBinary.Copy(Data);
        (result.Attributes ??= new())[name] = value;
        return this with { Data = result };
    }

    public MapObject Move(Vector2 position, bool withNodes = true)
    {
        Vector2 delta = position - Position;
        if (delta == Vector2.Zero) return this;
        Element result = MapBinary.Copy(Data);
        var attributes = result.Attributes ??= new();
        if (delta.X != 0) attributes["x"] = position.X;
        if (delta.Y != 0) attributes["y"] = position.Y;
        if (withNodes)
            foreach (Element node in MapBinary.Children(result).Where(node => node.Name == "node"))
                SetNodePosition(node, NodePosition(node) + delta);
        return this with { Data = result };
    }

    public MapObject WithNodes(Element[] nodes)
    {
        Element result = MapBinary.Copy(Data);
        var remaining = new Queue<Element>(nodes.Select(MapBinary.Copy));
        var children = new List<Element>();
        foreach (Element child in MapBinary.Children(result))
            if (child.Name != "node") children.Add(child);
            else if (remaining.TryDequeue(out var node)) children.Add(node);
        children.AddRange(remaining);
        result.Children = children;
        return this with { Data = result };
    }

    public static Element Node(Vector2 position)
    {
        var node = new Element { Name = "node" };
        SetNodePosition(node, position);
        return node;
    }

    public static void SetNodePosition(Element node, Vector2 position)
    {
        var attrs = node.Attributes ??= new();
        if (!attrs.ContainsKey("x") || node.AttrFloat("x") != position.X) attrs["x"] = position.X;
        if (!attrs.ContainsKey("y") || node.AttrFloat("y") != position.Y) attrs["y"] = position.Y;
    }

    public static string Container(ObjectLayer layer) => layer == ObjectLayer.Entities ? "entities" : "triggers";
    public static MapObject[] Read(Element room) => Enum.GetValues<ObjectLayer>().SelectMany(layer =>
        MapBinary.Children(room).Where(list => list.Name == Container(layer)).SelectMany(MapBinary.Children)
            .Select(node => new MapObject(Guid.NewGuid(), layer, node))).ToArray();

    public static void Pack(Element room, MapObject[] before, MapObject[] after)
    {
        foreach (ObjectLayer layer in Enum.GetValues<ObjectLayer>())
        {
            MapObject[] items = after.Where(item => item.Layer == layer).ToArray();
            if (items.SequenceEqual(before.Where(item => item.Layer == layer))) continue;
            var children = room.Children ??= [];
            string name = Container(layer);
            Element? container = children.Find(child => child.Name == name);
            if (container == null)
            {
                container = new Element { Name = name };
                children.Add(container);
            }
            container.Children = items.Select(item => MapBinary.Copy(item.Data)).ToList();
        }
    }
}

internal sealed partial class RoomDocument
{
    public MapObject[] Objects { get; set; } = [];
    public MapObject[] OriginalObjects { get; private set; } = [];
    public MapObject[] SavedObjects { get; set; } = [];
    private Element? source;
    public void ReadObjects(Element node)
    {
        source = node;
        Objects = OriginalObjects = SavedObjects = MapObject.Read(node);
    }

    public LevelData RebuildObjectData()
    {
        Element node = MapBinary.Copy(source ?? throw new InvalidOperationException("Room source is unavailable."));
        // Everest normally runs the map fixup before LevelData strips the four-character prefix.
        // Use the resolved room name here while preserving the raw name in snapshots and exports.
        (node.Attributes ??= new())["name"] = RoomNamePrefix + Name;
        MapObject.Pack(node, OriginalObjects, Objects);
        return new LevelData(node);
    }

}
