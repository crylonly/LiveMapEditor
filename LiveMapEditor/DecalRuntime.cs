using System.Runtime.CompilerServices;
using Microsoft.Xna.Framework;
using MonoMod.Cil;
using Monocle;

namespace Celeste.Mod.LiveMapEditor;

internal readonly record struct DecalVisual(Vector2 Center, Vector2 Size, Vector2 Scale, float Rotation)
{
    public bool Contains(Vector2 point)
    {
        Vector2 local = Vector2.Transform(point - Center, Matrix.CreateRotationZ(-Rotation));
        Vector2 half = Size * new Vector2(MathF.Abs(Scale.X), MathF.Abs(Scale.Y)) / 2;
        return MathF.Abs(local.X) <= half.X && MathF.Abs(local.Y) <= half.Y;
    }

    public Vector2 Corner(int index)
    {
        Vector2 corner = new((index is 0 or 3 ? -1 : 1) * Size.X, (index < 2 ? -1 : 1) * Size.Y);
        return Center + Vector2.Transform(corner * Scale / 2, Matrix.CreateRotationZ(Rotation));
    }
}

internal sealed class DecalRuntime
{
    private sealed record Instance(DecalEntry Entry, Decal Decal);
    private readonly Dictionary<Guid, Instance> instances = new();
    private readonly Dictionary<Decal, DecalVisual> visuals = new();
    private readonly Dictionary<Decal, bool> hiddenVisibility = new();
    private Dictionary<Guid, DecalEntry> unbound = new();
    private Guid[] order = [];
    private Level? level;
    private RoomDocument? room;
    private Vector2 roomOrigin;
    private string? previewTexture;
    private HashSet<Decal> previewDecals = [];
    private List<MTexture>? previewFrames;

    public void PreviewTexture(HashSet<Guid>? ids, DecalAsset? asset)
    {
        if (previewTexture == asset?.Path) return;
        previewTexture = asset?.Path;
        previewFrames = asset == null ? null : GFX.Game.GetAtlasSubtextures(asset.Key).ToList();
        previewDecals = ids == null || previewFrames?.Count is null or 0 ? [] :
            ids.Where(instances.ContainsKey).Select(id => instances[id].Decal).ToHashSet();
    }

    public bool IsBound(Level target, RoomDocument document) => level == target && room == document;
    public Vector2 RoomOrigin => roomOrigin;

    public void Load()
    {
        IL.Celeste.Decal.Render += PatchRender;
        On.Celeste.Decal.Render += RenderWithOpacity;
    }

    public void Unload()
    {
        On.Celeste.Decal.Render -= RenderWithOpacity;
        IL.Celeste.Decal.Render -= PatchRender;
    }

    private void RenderWithOpacity(On.Celeste.Decal.orig_Render orig, Decal decal)
    {
        Color color = decal.Color;
        bool preview = previewFrames is { Count: > 0 } && previewDecals.Contains(decal);
        bool tint = color.A != 255;
        if (!preview && !tint)
        {
            orig(decal);
            return;
        }
        List<MTexture>? frames = preview ? Textures(decal) : null;
        float frame = preview ? Frame(decal) : 0;
        // Decal stores the map's straight RGBA but the gameplay batch blends
        // premultiplied colors. Adapt the tint only for the native draw call.
        if (tint) decal.Color = Color.FromNonPremultiplied(color.R, color.G, color.B, color.A);
        if (preview)
        {
            Textures(decal) = previewFrames!;
            Frame(decal) = frame % previewFrames!.Count;
        }
        try
        {
            orig(decal);
        }
        finally
        {
            if (tint) decal.Color = color;
            if (preview)
            {
                Textures(decal) = frames!;
                Frame(decal) = frame;
            }
        }
    }

    private void PatchRender(ILContext il)
    {
        ILCursor cursor = new(il);
        if (cursor.TryGotoNext(MoveType.Before, instruction => instruction.MatchCall<Entity>("Render")))
        {
            // Entity.Render receives the position temporarily offset by native
            // parallax/wave. Capture it before Decal.Render restores Position.
            cursor.EmitDelegate<Func<Decal, Decal>>(decal =>
            {
                if (visuals.ContainsKey(decal))
                    visuals[decal] = ReadVisual(decal);
                return decal;
            });
        }
    }

    public void Bind(Level target, RoomDocument document, IEnumerable<Decal> candidates)
    {
        Visibility(_ => true);
        instances.Clear();
        visuals.Clear();
        level = target;
        room = document;
        roomOrigin = target.Session.LevelData.Position;
        order = document.Decals.Select(entry => entry.Id).ToArray();
        unbound = new();
        List<Decal> available = candidates.Distinct().ToList();
        foreach (var entry in document.Decals)
        {
            Vector2 expected = entry.Position + roomOrigin;
            string name = DecalCatalog.Normalize("decals/" + entry.Texture);
            int index = available.FindIndex(decal => decal.Position == expected
                && string.Equals(decal.Name, name, StringComparison.OrdinalIgnoreCase));
            if (index < 0)
            {
                unbound.Add(entry.Id, entry);
                continue;
            }
            Decal decal = available[index];
            available.RemoveAt(index);
            AddBinding(entry, decal);
        }
    }

    public void Sync(DecalEntry[] entries)
    {
        if (level == null)
            return;
        var expected = entries.ToDictionary(entry => entry.Id);
        Guid[] nextOrder = entries.Select(entry => entry.Id).ToArray();
        bool reordered = !order.SequenceEqual(nextOrder);
        Dictionary<Guid, Decal> pending = new();
        // Construct first, so an invalid texture does not remove the old object.
        foreach (DecalEntry entry in entries)
        {
            if (unbound.TryGetValue(entry.Id, out var missing) && missing == entry)
                continue;
            if (!instances.TryGetValue(entry.Id, out Instance? instance) || NeedsRebuild(instance.Entry, entry))
                pending.Add(entry.Id, Build(entry));
        }

        bool removed = false;
        bool depthChanged = false;
        foreach (Instance instance in instances.Values.ToArray())
        {
            if (!expected.ContainsKey(instance.Entry.Id) || pending.ContainsKey(instance.Entry.Id))
            {
                instance.Decal.RemoveSelf();
                foreach (Solid solid in Solids(instance.Decal).ToArray())
                    solid.RemoveSelf();
                instances.Remove(instance.Entry.Id);
                visuals.Remove(instance.Decal);
                hiddenVisibility.Remove(instance.Decal);
                removed = true;
            }
        }

        foreach (DecalEntry entry in entries)
        {
            if (pending.TryGetValue(entry.Id, out Decal? fresh))
            {
                level.Add(fresh);
                unbound.Remove(entry.Id);
                AddBinding(entry, fresh);
            }
            else if (instances.TryGetValue(entry.Id, out Instance? instance))
            {
                Decal decal = instance.Decal;
                Vector2 delta = entry.Position - instance.Entry.Position;
                decal.Position += delta;
                if (delta != Vector2.Zero)
                    foreach (Solid solid in Solids(decal))
                        solid.Position += delta;
                if (entry.Rotation != instance.Entry.Rotation)
                    decal.Rotation = MathHelper.ToRadians(entry.Rotation);
                if (entry.Depth is { } depth && entry.Depth != instance.Entry.Depth)
                {
                    decal.DepthSetByPlacement = true;
                    decal.Depth = depth;
                    depthChanged = true;
                }
                if (entry.Color != instance.Entry.Color)
                    decal.Color = Calc.HexToColorWithAlpha(entry.Color);
                instances[entry.Id] = new Instance(entry, decal);
                if (entry != instance.Entry)
                    visuals[decal] = ReadVisual(decal);
            }
        }

        if (pending.Count == 0 && !removed && !reordered && !depthChanged)
            return;
        order = nextOrder;
        level.Entities.UpdateLists(); // Also flush removals while the editor has paused the scene.

        // Reuse the native depth slots so same-depth Decals follow map order.
        foreach (var group in entries.Where(entry => instances.ContainsKey(entry.Id))
            .Select(entry => instances[entry.Id].Decal).GroupBy(decal => decal.Depth))
        {
            Decal[] decals = group.ToArray();
            var depths = decals.Select(decal => ActualDepth(decal)).OrderByDescending(depth => depth).ToArray();
            for (int i = 0; i < decals.Length; i++)
                ActualDepth(decals[i]) = depths[i];
        }
        MarkUnsorted(level.Entities);
        level.Entities.UpdateLists();
    }

    public bool TryVisual(DecalEntry entry, out DecalVisual visual)
    {
        if (instances.TryGetValue(entry.Id, out var instance) && visuals.TryGetValue(instance.Decal, out visual))
            return true;
        visual = default;
        return false;
    }

    public int EffectiveDepth(DecalEntry entry) =>
        instances.TryGetValue(entry.Id, out var instance) ? instance.Decal.Depth : entry.Depth ?? DefaultDepth(entry.Layer);

    public double DepthOf(DecalEntry entry) =>
        instances.TryGetValue(entry.Id, out var instance) ? ActualDepth(instance.Decal) : EffectiveDepth(entry);

    public void Visibility(Func<DecalLayer, bool> visible)
    {
        foreach (Instance instance in instances.Values)
        {
            if (!visible(instance.Entry.Layer))
            {
                hiddenVisibility.TryAdd(instance.Decal, instance.Decal.Visible);
                instance.Decal.Visible = false;
            }
            else if (hiddenVisibility.Remove(instance.Decal, out bool prior))
                instance.Decal.Visible = prior;
        }
    }

    public void Detach(Level? target = null)
    {
        if (target != null && target != level)
            return;
        PreviewTexture(null, null);
        Visibility(_ => true);
        instances.Clear();
        visuals.Clear();
        level = null;
        room = null;
        order = [];
        unbound.Clear();
    }

    private static int DefaultDepth(DecalLayer layer) => layer == DecalLayer.Foreground ? -10500 : 9000;

    private Decal Build(DecalEntry entry)
    {
        var decal = new Decal(entry.Texture, roomOrigin + entry.Position, entry.Scale,
            entry.Depth ?? DefaultDepth(entry.Layer), entry.Rotation, entry.Color);
        decal.DepthSetByPlacement = entry.Depth.HasValue;
        if (entry.Parallax is { } parallax)
        {
            decal.MakeParallax(parallax);
            decal.ParallaxSetByPlacement = true;
        }
        return decal;
    }

    private void AddBinding(DecalEntry entry, Decal decal)
    {
        instances.Add(entry.Id, new Instance(entry, decal));
        visuals[decal] = ReadVisual(decal);
    }

    private static bool NeedsRebuild(DecalEntry a, DecalEntry b) =>
        a.Texture != b.Texture || a.Scale != b.Scale || a.Layer != b.Layer || (a.Depth.HasValue && !b.Depth.HasValue) || a.Parallax != b.Parallax;

    private static DecalVisual ReadVisual(Decal decal)
    {
        var textures = Textures(decal);
        MTexture? frame = textures.Count == 0 ? null : textures[Math.Clamp((int)Frame(decal), 0, textures.Count - 1)];
        return new DecalVisual(decal.Position, new Vector2(frame?.Width ?? 8, frame?.Height ?? 8), decal.Scale, decal.Rotation);
    }

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "textures")]
    private static extern ref List<MTexture> Textures(Decal decal);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "frame")]
    private static extern ref float Frame(Decal decal);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "solids")]
    private static extern ref List<Solid> Solids(Decal decal);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "actualDepth")]
    private static extern ref double ActualDepth(Entity entity);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "MarkUnsorted")]
    private static extern void MarkUnsorted(EntityList entities);
}

