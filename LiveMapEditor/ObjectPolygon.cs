using Microsoft.Xna.Framework;

namespace Celeste.Mod.LiveMapEditor;

internal sealed partial class ObjectEditor
{
    public Vector2[] PolygonPoints(MapObject item)
    {
        var polygon = Geometry(item)?.Polygon ?? LoennPolygon.None;
        if (polygon == LoennPolygon.None) return [];
        var nodes = item.Nodes.Select(MapObject.NodePosition);
        return polygon == LoennPolygon.AnchorAndNodes ? nodes.Prepend(item.Position).ToArray() : nodes.ToArray();
    }

    private bool PolygonHit(MapObject item, Vector2 cursor)
    {
        var ring = PolygonPoints(item);
        if (ring.Length < 3) return false;
        bool inside = false;
        for (int i = 0, previous = ring.Length - 1; i < ring.Length; previous = i++)
        {
            var a = ring[i];
            var b = ring[previous];
            if ((a.Y > cursor.Y) != (b.Y > cursor.Y) &&
                cursor.X < (b.X - a.X) * (cursor.Y - a.Y) / (b.Y - a.Y) + a.X)
                inside = !inside;
        }
        return inside;
    }

    public bool InsertPolygonVertex(MapObject item, Vector2 local)
    {
        var geometry = Geometry(item);
        var ring = PolygonPoints(item);
        var nodes = item.Nodes;
        if (geometry == null || ring.Length < 3 || nodes.Length >= geometry.MaxNodes) return false;
        int edge = -1;
        float best = 25;
        Vector2 point = default;
        for (int i = 0; i < ring.Length; i++)
        {
            Vector2 from = ring[i], to = ring[(i + 1) % ring.Length];
            Vector2 delta = to - from;
            if (delta == Vector2.Zero) continue;
            Vector2 candidate = from + delta * Math.Clamp(Vector2.Dot(local - from, delta) / delta.LengthSquared(), 0, 1);
            float distance = Vector2.DistanceSquared(local, candidate);
            Vector2 snapped = Align(candidate);
            if (distance >= best || snapped == from || snapped == to) continue;
            edge = i;
            best = distance;
            point = snapped;
        }
        if (edge < 0) return false;
        int insertion = geometry.Polygon == LoennPolygon.AnchorAndNodes ? edge : edge + 1;
        Change(item.WithNodes([..nodes.Take(insertion), MapObject.Node(point), ..nodes.Skip(insertion)]));
        nodeIndex = insertion;
        return true;
    }

    private Vector2[] SeedPolygon(LoennPolygon polygon, Vector2[] original, int count)
    {
        int anchorVertices = polygon == LoennPolygon.AnchorAndNodes ? 1 : 0;
        int total = count + anchorVertices;
        float radius = Math.Max(16, total * 3);
        var seeded = new Vector2[count];
        for (int i = 0; i < count; i++)
        {
            float angle = MathHelper.Pi + MathHelper.TwoPi * (i + anchorVertices) / total;
            seeded[i] = Align(new Vector2(radius + MathF.Cos(angle) * radius, MathF.Sin(angle) * radius));
            if (i < original.Length && original[i] != Vector2.Zero) seeded[i] = original[i];
        }
        return seeded;
    }
}
