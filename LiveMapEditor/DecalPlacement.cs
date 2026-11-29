using Microsoft.Xna.Framework;

namespace Celeste.Mod.LiveMapEditor;

internal sealed partial class DecalEditor
{
    private DecalEntry? placementBaseline;
    private DecalEntry? placementColorBefore;
    private DecalEntry? placementNumberBefore;
    private bool placementLinkScale;
    public int DraftDepth(DecalEntry draft) => runtime.EffectiveDepth(draft);
    public bool HasInspectorDecal => Placing ? PresetDecal != null : Selection.Count != 0;
    private IEnumerable<DecalEntry> InspectorDecals => Placing && PresetDecal is { } draft ? [draft] : Selected;
    public MaterialKey? ActiveMaterial => Asset == null ? null : placementPreset is { } preset
        ? MaterialKey.Preset(preset) : MaterialKey.Decal(Asset);

    private DecalEntry CreatePlacement(DecalAsset asset) =>
        new(Guid.Empty, asset.Path + ".png", Vector2.Zero, Vector2.One, 0, "", Layer);

    private void SetPlacement(DecalEntry draft)
    {
        PresetDecal = draft;
        Layer = draft.Layer;
        if (Asset != null && !string.Equals(Asset.Path + ".png", draft.Texture, StringComparison.OrdinalIgnoreCase) &&
            Catalog.Resolve(draft.Texture) is { } asset)
        {
            Asset = asset;
            placementPreset = null;
        }
    }

    private void SetPlacementBaseline(DecalEntry draft)
    {
        placementBaseline = draft with { Id = Guid.Empty, Position = Vector2.Zero };
        SetPlacement(placementBaseline);
    }

    public void ResetPlacement()
    {
        AcceptText();
        if (Placing && placementBaseline is { } baseline)
        {
            SetPlacement(baseline);
            placementLinkScale = false;
            SyncPalette();
        }
    }

    public void ResetSelectedTransforms() => EditSelection(entry =>
    {
        var baseline = inspectorBaseline.GetValueOrDefault(entry.Id) ?? Room?.Original.FirstOrDefault(original => original.Id == entry.Id);
        return baseline == null ? entry : entry with { Position = baseline.Position, Scale = baseline.Scale, Rotation = baseline.Rotation };
    });

    public void ApplySample(IEditorPalette palette, Color sample)
    {
        palette.Focus("RGB");
        foreach (char digit in $"{sample.R},{sample.G},{sample.B}") EnterChar(digit);
        AcceptText();
    }

    public bool PickPlacement(Vector2 world)
    {
        DecalEntry? hit = Hits(world).FirstOrDefault();
        if (hit == null || Catalog.Resolve(hit.Texture) is not { } asset) return false;
        Choose(asset);
        SetPlacementBaseline(hit with { Depth = runtime.EffectiveDepth(hit), Original = null });
        return true;
    }

    private IEnumerable<DecalEntry> Hits(Vector2 world) => Room == null ? [] : Room.Decals
        .Where(entry => Editable(entry.Layer) && runtime.TryVisual(entry, out var visual) && visual.Contains(world))
        .OrderBy(runtime.DepthOf);

    public (Guid Id, string Label, DecalVisual Visual)[] Overlaps(Vector2 world) => Hits(world)
        .Select(entry => (entry.Id, $"{entry.Layer} · {runtime.EffectiveDepth(entry)} · {entry.Texture}",
            runtime.TryVisual(entry, out var visual) ? visual : default)).ToArray();

    public void PickExisting(Guid id)
    {
        if (Room?.Decals.FirstOrDefault(entry => entry.Id == id && Editable(entry.Layer)) is not { } entry) return;
        SetTool(DecalTool.Select);
        selected.Clear();
        selected.Add(id);
        SetLayer(entry.Layer);
    }
}
