namespace Celeste.Mod.LiveMapEditor;

internal sealed partial class DecalEditor
{
    private HashSet<Guid>? replacementSelection;
    public bool Replacing => replacementSelection != null;

    public bool StartReplacement()
    {
        FinishPointer();
        replacementSelection = Selected.Where(entry => Editable(entry.Layer)).Select(entry => entry.Id).ToHashSet();
        if (replacementSelection.Count > 0) return true;
        replacementSelection = null;
        return false;
    }

    public void ShowReplacement(DecalAsset? asset) => runtime.PreviewTexture(replacementSelection, asset);

    public void CancelReplacement()
    {
        replacementSelection = null;
        runtime.PreviewTexture(null, null);
    }

    public bool ConfirmReplacement(DecalAsset asset)
    {
        if (replacementSelection == null || Room == null || Document == null) return false;
        DecalEntry[] before = Room.Decals;
        var next = before.Select(entry => replacementSelection.Contains(entry.Id) && Editable(entry.Layer)
            ? entry with { Texture = asset.Path + ".png" } : entry).ToArray();
        var depths = before.Zip(next).Where(pair => pair.First.Texture != pair.Second.Texture)
            .ToDictionary(pair => pair.First.Id, pair => runtime.EffectiveDepth(pair.First));
        CancelReplacement();
        if (depths.Count == 0 || !Apply(next)) return false;
        var preserved = next.Select(entry => depths.TryGetValue(entry.Id, out int depth) && runtime.EffectiveDepth(entry) != depth
            ? entry with { Depth = depth } : entry).ToArray();
        if (!preserved.SequenceEqual(next) && !Apply(preserved))
        {
            if (!Apply(before)) Document.Commit(Room, before, Room.Decals);
            return false;
        }
        Document.Commit(Room, before, Room.Decals);
        Status = "Unsaved changes";
        PruneSelection();
        Materials.Used(MaterialKey.Decal(asset), asset.Path);
        return true;
    }
}
