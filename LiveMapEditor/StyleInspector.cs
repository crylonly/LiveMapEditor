using Element = Celeste.BinaryPacker.Element;

namespace Celeste.Mod.LiveMapEditor;

internal sealed partial class StyleEditor
{
    private readonly Dictionary<Guid, Element> propertyBaseline = [];
    private readonly Dictionary<Guid, LoennPlacement> placedDefaults = [];

    private Element Baseline(StyleRow row)
    {
        if (!propertyBaseline.TryGetValue(row.Id, out var value))
            propertyBaseline[row.Id] = value = document.Document?.OriginalStyles.Find(row.Id)?.Element ?? row.Element;
        return value;
    }

    public bool Modified(LoennField field) => Row is { } row &&
        !Equals(row.Element.Attributes?.GetValueOrDefault(field.Name), Baseline(row).Attributes?.GetValueOrDefault(field.Name));

    public bool HasPlacementDefault(LoennField field) => Row is { } item &&
        placedDefaults.TryGetValue(item.Id, out var placement) && placement.Data.ContainsKey(field.Name);

    public void ResetField(LoennField field, bool placement)
    {
        if (State is not { } state || Row is not { } row) return;
        if (placement)
        {
            if (placedDefaults.TryGetValue(row.Id, out var defaults) && defaults.Data.TryGetValue(field.Name, out var value))
                SetValue(field, value);
            return;
        }
        Element baseline = Baseline(row);
        Apply(state.Transform(row, (nodes, index) =>
        {
            var next = (StyleNode[])nodes.Clone();
            var node = nodes[index];
            var shell = StyleNode.ShellOf(node.Shell);
            if (baseline.Attributes?.TryGetValue(field.Name, out var value) == true)
                (shell.Attributes ??= new())[field.Name] = value;
            else shell.Attributes?.Remove(field.Name);
            next[index] = node with { Shell = shell };
            return next;
        }));
    }
}
