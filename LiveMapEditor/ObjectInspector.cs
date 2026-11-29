using System.Globalization;
using Microsoft.Xna.Framework;

namespace Celeste.Mod.LiveMapEditor;

internal sealed partial class ObjectEditor
{
    private MapObject[]? fieldBefore;
    private readonly Dictionary<Guid, MapObject> propertyBaseline = [];
    private readonly Dictionary<Guid, LoennPlacement> placedDefaults = [];
    public bool FieldPreviewing => fieldBefore != null;

    public void BeginFieldPreview()
    {
        Finish();
        fieldBefore = document.Room?.Objects;
    }

    public void PreviewFields(params (LoennField Field, object Value)[] values)
    {
        if (fieldBefore == null || document.Room is not { } room || primary is not { } key) return;
        MapObject? source = fieldBefore.FirstOrDefault(item => item.Key == key);
        if (source == null) return;
        var context = RoomContext();
        MapObject[] next = fieldBefore.Select(item =>
        {
            if (item.Key != key && (!selection.Contains(item.Key) || item.Name != source.Name || item.Layer != source.Layer))
                return item;
            MapObject change = item;
            foreach (var (field, value) in values)
                change = change.Attribute(field.Name, value);
            return change;
        }).ToArray();
        for (int i = 0; i < next.Length; i++)
        {
            if (next[i] == fieldBefore[i] || reader == null || Definition(next[i]) is not { } schema) continue;
            foreach (var (field, value) in values)
                if (field.HasValidator && reader.Validate(schema, field, value, ObjectContext(next[i]), context) is { } reason)
                { document.Report(reason); return; }
        }
        if (preview != null && preview.Zip(next).All(pair => SameFields(pair.First, pair.Second, values))) return;
        preview = next;
        string? issue = document.Objects.Sync(room, next);
        if (issue != null) document.Report(issue);
    }

    public void PreviewNode(int index, bool x, double number)
    {
        if (fieldBefore == null || document.Room is not { } room || primary is not { } key ||
            !double.IsFinite(number) || Math.Abs(number) > float.MaxValue) return;
        MapObject? source = fieldBefore.FirstOrDefault(item => item.Key == key);
        if (source == null) return;
        var nodes = source.Nodes.Select(MapBinary.Copy).ToArray();
        if ((uint)index >= (uint)nodes.Length) return;
        Vector2 point = MapObject.NodePosition(nodes[index]), previous = point;
        if (x) point.X = (float)number; else point.Y = (float)number;
        if (point == previous && preview == null) return;
        MapObject.SetNodePosition(nodes[index], point);
        MapObject next = point == previous ? source : source.WithNodes(nodes);
        if (preview?.FirstOrDefault(item => item.Key == key) is { } active &&
            MapObject.NodePosition(active.Nodes[index]) == point) return;
        preview = fieldBefore.Select(item => item.Key == key ? next : item).ToArray();
        var issue = document.Objects.Sync(room, preview);
        if (issue != null) document.Report(issue);
    }

    private static bool SameFields(MapObject a, MapObject b, (LoennField Field, object Value)[] fields) =>
        a.Key == b.Key && fields.All(pair => Equals(a.Data.Attributes?.GetValueOrDefault(pair.Field.Name),
            b.Data.Attributes?.GetValueOrDefault(pair.Field.Name)));

    public void EndFieldPreview(bool cancel)
    {
        if (fieldBefore == null) return;
        var final = preview;
        preview = fieldBefore = null;
        if (document.Room is not { } room) return;
        if (cancel)
        {
            var issue = document.Objects.Sync(room);
            if (issue != null) document.Report(issue);
        }
        else if (final != null)
            document.CommitObjects(final);
    }

    private MapObject Baseline(MapObject item)
    {
        if (!propertyBaseline.TryGetValue(item.Key, out var baseline))
            propertyBaseline.Add(item.Key, baseline = document.Room?.OriginalObjects.FirstOrDefault(original => original.Key == item.Key) ?? item);
        return baseline;
    }

    public bool Modified(LoennField field) => Selected is { } item && !Equals(item.Data.Attributes?.GetValueOrDefault(field.Name),
        Baseline(item).Data.Attributes?.GetValueOrDefault(field.Name));

    public bool HasPlacementDefault(LoennField field) => selection.Count == 1 && Selected is { } item &&
        placedDefaults.TryGetValue(item.Key, out var placement) && placement.Data.ContainsKey(field.Name);

    public void ResetField(LoennField field, bool placement)
    {
        if (Selected is not { } item) return;
        if (placement)
        {
            if (selection.Count == 1 && placedDefaults.TryGetValue(item.Key, out var defaults) &&
                defaults.Data.TryGetValue(field.Name, out var value))
                Set(field, value);
            return;
        }
        if (document.Room is not { } room) return;
        MapObject Restore(MapObject target)
        {
            if (Baseline(target).Data.Attributes?.TryGetValue(field.Name, out var value) == true) return target.Attribute(field.Name, value);
            if (target.Data.Attributes?.ContainsKey(field.Name) != true) return target;
            var data = MapBinary.Copy(target.Data);
            data.Attributes.Remove(field.Name);
            return target with { Data = data };
        }
        document.CommitObjects(room.Objects.Select(target => selection.Contains(target.Key) &&
            target.Name == item.Name && target.Layer == item.Layer ? Restore(target) : target).ToArray());
    }
}

internal static class InspectorNumber
{
    public static bool Supports(LoennField field) => field.Options.Length == 0 &&
        (field.Type is "integer" or "number" or "float" or "alpha" ||
        field.Type == "string" && field.TransformsText && field.Default is int or float or double);

    public static bool Read(object? value, out double number) =>
        double.TryParse(value is IFormattable text ? text.ToString(null, CultureInfo.InvariantCulture) : value?.ToString(),
            NumberStyles.Float, CultureInfo.InvariantCulture, out number) && double.IsFinite(number);

    public static bool TryValue(LoennField field, double value, out object result, object? storage = null)
    {
        value = Math.Min(field.Maximum ?? double.MaxValue, Math.Max(field.Minimum ?? double.MinValue, value));
        if (field.Type == "integer" || field.TransformsText && field.Default is int) value = Math.Round(value);
        if (field.TransformsText && field.Type == "string" && storage is not string)
            field = field with { Type = field.Default is int ? "integer" : "number" };
        return StyleEditor.TryParse(field, value.ToString("G15", CultureInfo.InvariantCulture), out result);
    }

    public static string Caption(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);
    public static bool Range(LoennField field, out double minimum, out double maximum)
    {
        minimum = field.Minimum ?? (field.Type == "alpha" ? 0 : double.NaN);
        maximum = field.Maximum ?? (field.Type == "alpha" ? 1 : double.NaN);
        return Supports(field) && double.IsFinite(minimum) && double.IsFinite(maximum) && maximum > minimum;
    }

    public static double Step(LoennField field) => field.Type == "alpha" ? .01 :
        field.Minimum is { } lo && field.Maximum is { } hi && hi - lo is > 0 and < 10 ? (hi - lo) / 100 : 1;
}
