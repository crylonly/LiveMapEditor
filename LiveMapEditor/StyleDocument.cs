using Element = Celeste.BinaryPacker.Element;

namespace Celeste.Mod.LiveMapEditor;

internal enum StyleLayer { Background, Foreground }
internal sealed record StyleRow(StyleLayer Layer, Guid Id, Element Element, Guid? GroupId, Element? Group, int Depth = 0)
{
    public bool IsGroup => Element.Name.Equals("apply", StringComparison.OrdinalIgnoreCase);
}
internal sealed record StyleNode(Guid Id, Element Shell, StyleNode[] Children)
{
    public bool IsGroup => Shell.Name.Equals("apply", StringComparison.OrdinalIgnoreCase);
    public bool Contains(Guid id) => Id == id || Children.Any(child => child.Contains(id));
    public IEnumerable<Guid> LeafIds() => IsGroup ? Children.SelectMany(child => child.LeafIds()) : [Id];

    public static StyleNode Read(Element element) => new(Guid.NewGuid(), ShellOf(element),
        MapBinary.Children(element).Select(Read).ToArray());

    public static Element ShellOf(Element element) => new()
    {
        Name = element.Name,
        Attributes = element.Attributes == null ? null : new(element.Attributes, element.Attributes.Comparer)
    };

    public Element Pack()
    {
        Element element = ShellOf(Shell);
        if (Children.Length > 0)
            element.Children = Children.Select(child => child.Pack()).ToList();
        return element;
    }

    public StyleNode Copy() => this with { Id = Guid.NewGuid(), Children = Children.Select(node => node.Copy()).ToArray() };
}
internal sealed record StyleState(StyleNode[] Background, StyleNode[] Foreground)
{
    public static StyleState Read(Element root)
    {
        Element? style = MapBinary.Children(root).FirstOrDefault(node => node.Name == "Style");
        StyleNode[] ReadLayer(string name) =>
            style == null || MapBinary.Children(style).FirstOrDefault(layer => layer.Name == name) is not { } container
                ? [] : MapBinary.Children(container).Select(StyleNode.Read).ToArray();
        return new(ReadLayer("Backgrounds"), ReadLayer("Foregrounds"));
    }

    public StyleNode[] Nodes(StyleLayer layer) => layer == StyleLayer.Foreground ? Foreground : Background;
    public StyleState With(StyleLayer layer, StyleNode[] nodes) => layer == StyleLayer.Foreground
        ? new(Background, nodes) : new(nodes, Foreground);

    private sealed record RowIndex(StyleRow[] Background, StyleRow[] Foreground,
        Dictionary<Guid, StyleRow> ById, Dictionary<Guid, StyleNode> Nodes);
    private RowIndex? cached;
    private RowIndex Index
    {
        get
        {
            if (cached is { } existing) return existing;
            var background = EnumerateTree(StyleLayer.Background).ToArray();
            var foreground = EnumerateTree(StyleLayer.Foreground).ToArray();
            var nodes = new Dictionary<Guid, StyleNode>();
            void Record(IEnumerable<StyleNode> items)
            {
                foreach (var node in items)
                {
                    nodes.Add(node.Id, node);
                    if (node.IsGroup) Record(node.Children);
                }
            }
            Record(Background);
            Record(Foreground);
            return cached = new(background, foreground, background.Concat(foreground).ToDictionary(row => row.Id), nodes);
        }
    }

    public IEnumerable<StyleRow> Rows(StyleLayer layer) => Tree(layer).Where(row => !row.IsGroup);
    public IEnumerable<StyleRow> Tree(StyleLayer layer) => layer == StyleLayer.Foreground ? Index.Foreground : Index.Background;

    private IEnumerable<StyleRow> EnumerateTree(StyleLayer layer)
    {
        return Walk(Nodes(layer), null, null, 0);

        IEnumerable<StyleRow> Walk(StyleNode[] children, Guid? parent, Element? inherited, int depth)
        {
            foreach (var node in children)
            {
                yield return new(layer, node.Id, node.IsGroup || node.Children.Length == 0 ? node.Shell : node.Pack(), parent, inherited, depth);
                if (!node.IsGroup) continue;
                Element merged = node.Shell;
                if (inherited != null)
                {
                    merged = StyleNode.ShellOf(node.Shell);
                    var values = merged.Attributes ??= new();
                    foreach (var (key, value) in inherited.Attributes ?? [])
                        if (key != "_name") values.TryAdd(key, value);
                }
                foreach (var row in Walk(node.Children, node.Id, merged, depth + 1))
                    yield return row;
            }
        }
    }

    public StyleRow? Find(Guid id) => Index.ById.GetValueOrDefault(id);

    public StyleNode? Node(StyleLayer layer, Guid id) =>
        Find(id)?.Layer == layer ? Index.Nodes.GetValueOrDefault(id) : null;

    public static bool HasNestedApply(Element? element) => element != null && MapBinary.Children(element)
        .Any(group => group.Name.Equals("apply", StringComparison.OrdinalIgnoreCase) &&
            MapBinary.Children(group).Any(child => child.Name.Equals("apply", StringComparison.OrdinalIgnoreCase)));

    public Element PackRuntime(StyleLayer layer, Element? original = null)
    {
        var packed = PackLayer(layer, original);
        if (!HasNestedApply(packed)) return packed;
        packed.Children = Rows(layer).Select(RuntimeNode).ToList();
        return packed;
    }

    public static Element RuntimeNode(StyleRow row)
    {
        if (row.Group == null) return row.Element;
        Element group = StyleNode.ShellOf(row.Group);
        group.Children = [row.Element];
        return group;
    }

    public Element PackLayer(StyleLayer layer, Element? original = null) => new()
    {
        Name = layer == StyleLayer.Foreground ? "Foregrounds" : "Backgrounds",
        Attributes = original?.Attributes,
        Children = Nodes(layer).Select(node => node.Pack()).ToList()
    };

    public void Pack(Element tree, StyleState original)
    {
        List<Element> children = tree.Children ??= [];
        Element? style = children.Find(node => node.Name == "Style");
        if (style == null)
        {
            style = new Element { Name = "Style", Children = [] };
            children.Add(style);
        }
        var layers = style.Children ??= [];
        foreach (StyleLayer layer in Enum.GetValues<StyleLayer>())
        {
            if (ReferenceEquals(Nodes(layer), original.Nodes(layer))) continue;
            string name = layer == StyleLayer.Foreground ? "Foregrounds" : "Backgrounds";
            int index = layers.FindIndex(element => element.Name == name);
            if (index < 0) layers.Add(PackLayer(layer));
            else layers[index] = PackLayer(layer, layers[index]);
        }
    }

    public StyleState Transform(StyleRow row, Func<StyleNode[], int, StyleNode[]> change) =>
        EditParent(row.Layer, row.GroupId, nodes =>
        {
            int index = Array.FindIndex(nodes, node => node.Id == row.Id);
            return index < 0 ? nodes : change(nodes, index);
        });

    public StyleState EditParent(StyleLayer layer, Guid? parent, Func<StyleNode[], StyleNode[]> change)
    {
        StyleNode[] Edit(StyleNode[] nodes)
        {
            for (int i = 0; i < nodes.Length; i++)
            {
                var node = nodes[i];
                if (!node.IsGroup || !node.Contains(parent!.Value)) continue;
                var children = node.Id == parent ? change(node.Children) : Edit(node.Children);
                if (ReferenceEquals(children, node.Children)) return nodes;
                var copy = (StyleNode[])nodes.Clone();
                copy[i] = node with { Children = children };
                return copy;
            }
            return nodes;
        }
        var original = Nodes(layer);
        var result = parent == null ? change(original) : Edit(original);
        return ReferenceEquals(original, result) ? this : With(layer, result);
    }

    public StyleState Reparent(StyleLayer layer, IReadOnlyCollection<Guid> ids, Guid? parent, Guid? before)
    {
        var wanted = ids.ToHashSet();
        var moving = new List<StyleNode>();
        StyleNode[] Remove(StyleNode[] nodes)
        {
            var kept = new List<StyleNode>(nodes.Length);
            foreach (var node in nodes)
            {
                if (wanted.Contains(node.Id)) moving.Add(node);
                else if (node.IsGroup) kept.Add(node with { Children = Remove(node.Children) });
                else kept.Add(node);
            }
            return kept.ToArray();
        }
        foreach (var id in wanted)
        {
            var item = Node(layer, id);
            if (item == null || parent is { } group && item.Contains(group) || before is { } sibling && item.Contains(sibling))
                return this;
        }
        if (parent is { } target && Node(layer, target)?.IsGroup != true) return this;
        if (before is { } targetBefore &&
            (Find(targetBefore) is not { } row || row.Layer != layer || row.GroupId != parent)) return this;
        if (wanted.Count == 0) return this;
        var removed = With(layer, Remove(Nodes(layer)));
        return removed.EditParent(layer, parent, nodes =>
        {
            int index = before is { } next ? Array.FindIndex(nodes, node => node.Id == next) : nodes.Length;
            if (index < 0) return nodes;
            return [..nodes[..index], ..moving, ..nodes[index..]];
        });
    }
}
