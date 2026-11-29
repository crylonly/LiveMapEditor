using System.Text;
using System.Security.Cryptography;
using Element = Celeste.BinaryPacker.Element;

namespace Celeste.Mod.LiveMapEditor;

// Celeste's reader retains the typed node tree. Its public writer takes XML
// and infers value types, which can silently change third-party string fields.
internal static class MapBinary
{
    public static void Write(Stream stream, Element root)
    {
        Dictionary<string, short> strings = new(StringComparer.Ordinal);
        void Index(Element node)
        {
            Add(node.Name);
            if (node.Attributes != null)
                foreach (string key in node.Attributes.Keys)
                    Add(key);
            if (node.Children != null)
                foreach (Element child in node.Children)
                    Index(child);
        }
        void Add(string value)
        {
            if (!strings.ContainsKey(value))
                strings.Add(value, checked((short)strings.Count));
        }
        Index(root);
        using BinaryWriter writer = new(stream, Encoding.UTF8, true);
        writer.Write("CELESTE MAP");
        writer.Write(root.Package ?? "");
        writer.Write(checked((short)strings.Count));
        foreach (string value in strings.Keys)
            writer.Write(value);
        WriteNode(root);

        void WriteNode(Element node)
        {
            writer.Write(strings[node.Name]);
            writer.Write(checked((byte)(node.Attributes?.Count ?? 0)));
            if (node.Attributes != null)
            {
                foreach (var (key, value) in node.Attributes)
                {
                    writer.Write(strings[key]);
                    switch (value)
                    {
                        case bool flag: writer.Write((byte)0); writer.Write(flag); break;
                        case byte small: writer.Write((byte)1); writer.Write(small); break;
                        case short medium: writer.Write((byte)2); writer.Write(medium); break;
                        case int integer: writer.Write((byte)3); writer.Write(integer); break;
                        case float number: writer.Write((byte)4); writer.Write(number); break;
                        case string text: writer.Write((byte)6); writer.Write(text); break;
                        default: throw new InvalidDataException($"Unsupported map attribute: {node.Name}.{key}");
                    }
                }
            }
            writer.Write(checked((short)(node.Children?.Count ?? 0)));
            if (node.Children != null)
                foreach (Element child in node.Children)
                    WriteNode(child);
        }
    }

    public static string Fingerprint(Element root)
    {
        using var stream = new MemoryStream();
        Write(stream, root);
        return Convert.ToHexString(SHA256.HashData(stream.GetBuffer().AsSpan(0, (int)stream.Length)));
    }

    public static bool Equivalent(Element? first, Element? second)
    {
        if (ReferenceEquals(first, second)) return true;
        if (first == null || second == null || first.Name != second.Name ||
            (first.Attributes?.Count ?? 0) != (second.Attributes?.Count ?? 0) ||
            (first.Children?.Count ?? 0) != (second.Children?.Count ?? 0)) return false;
        if (first.Attributes != null && first.Attributes.Any(pair =>
            second.Attributes?.TryGetValue(pair.Key, out var value) != true || !Equals(pair.Value, value))) return false;
        return Children(first).Zip(Children(second)).All(pair => Equivalent(pair.First, pair.Second));
    }

    public static Element Copy(Element node) => new()
    {
        Name = node.Name,
        Package = node.Package,
        Attributes = node.Attributes == null ? null : new(node.Attributes, StringComparer.Ordinal),
        Children = node.Children?.Select(Copy).ToList()
    };

    public static IEnumerable<Element> Children(Element node) =>
        node.Children ?? Enumerable.Empty<Element>();
}
