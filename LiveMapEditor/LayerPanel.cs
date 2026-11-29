using Microsoft.Xna.Framework;
using Monocle;

namespace Celeste.Mod.LiveMapEditor;

internal sealed partial class EditorOverlay
{
    private bool layerPanel;
    private int? soloCategory;
    private readonly HashSet<int> hiddenLayers = [];
    private static Rectangle LayerPanelButton(float width) => RightToolbarButton(width, 7);
    private static Rectangle LayerBox(float width) => new((int)width - 225, 33, 211, 207);
    private static Rectangle LayerAction(Rectangle box, int row, int action) =>
        new(box.Right - 70 + action * 22, box.Y + 27 + row * 21, 20, 19);

    private bool LayerHidden(int category) => soloCategory is { } solo ? solo != category : hiddenLayers.Contains(category);

    private bool LayerOwnHidden(int category, DecalEditor editor) => category switch
    {
        MapInspection.ForegroundTiles => tiles.OwnHidden(TileLayer.Foreground),
        MapInspection.BackgroundTiles => tiles.OwnHidden(TileLayer.Background),
        MapInspection.ForegroundDecals => editor.OwnHidden(DecalLayer.Foreground),
        MapInspection.BackgroundDecals => editor.OwnHidden(DecalLayer.Background),
        _ => hiddenLayers.Contains(category)
    };

    public void ApplyLayerFilters(DecalEditor editor)
    {
        editor.SetDecalFilter(layer => soloCategory is { } solo ?
            solo != (layer == DecalLayer.Foreground ? MapInspection.ForegroundDecals : MapInspection.BackgroundDecals) : null);
        tiles.SetLayerFilter(layer => soloCategory is { } solo ?
            solo != (layer == TileLayer.Foreground ? MapInspection.ForegroundTiles : MapInspection.BackgroundTiles) : null);
        objects.SetLayerFilter(layer =>
        {
            int category = layer == ObjectLayer.Entities ? MapInspection.Entities : MapInspection.Triggers;
            return !LayerHidden(category);
        });
        styles.SetLayerEditable(!LayerHidden(MapInspection.Stylegrounds));
        editor.Styles.HideAll = LayerHidden(MapInspection.Stylegrounds);
    }

    public void ReleaseLayerFilters(DecalEditor editor)
    {
        soloCategory = null;
        editor.SetDecalFilter(null);
        tiles.SetLayerFilter(null);
        objects.SetLayerFilter(null);
        styles.SetLayerEditable(true);
        editor.Styles.HideAll = false;
    }

    private void ChangeLayerFilter(int category, int action, DecalEditor editor)
    {
        if (action == 2)
        {
            soloCategory = soloCategory == category ? null : category;
            ApplyLayerFilters(editor);
            return;
        }

        switch (category)
        {
            case MapInspection.ForegroundTiles:
            case MapInspection.BackgroundTiles:
                TileLayer tile = category == MapInspection.ForegroundTiles ? TileLayer.Foreground : TileLayer.Background;
                tiles.ToggleHidden(tile);
                break;
            case MapInspection.ForegroundDecals:
            case MapInspection.BackgroundDecals:
                DecalLayer decal = category == MapInspection.ForegroundDecals ? DecalLayer.Foreground : DecalLayer.Background;
                editor.ToggleHidden(decal);
                break;
            default:
                if (!hiddenLayers.Add(category)) hiddenLayers.Remove(category);
                break;
        }
        ApplyLayerFilters(editor);
    }

    private static Rectangle ResetLayers(Rectangle box) => new(box.X + 8, box.Bottom - 24, box.Width - 16, 18);

    private void ShowAllLayers(DecalEditor editor)
    {
        soloCategory = null;
        hiddenLayers.Clear();
        foreach (TileLayer layer in Enum.GetValues<TileLayer>())
            if (tiles.OwnHidden(layer)) tiles.ToggleHidden(layer);
        foreach (DecalLayer layer in Enum.GetValues<DecalLayer>())
            if (editor.OwnHidden(layer)) editor.ToggleHidden(layer);
        ApplyLayerFilters(editor);
    }

    private void InputLayers(float width, Point point, EditorInput input, DecalEditor editor)
    {
        if (input.Pressed(Microsoft.Xna.Framework.Input.Keys.Escape) || input.RightPressed)
        { layerPanel = false; return; }
        if (!input.LeftPressed) return;
        Rectangle box = LayerBox(width);
        if (!box.Contains(point)) { layerPanel = false; return; }
        if (ResetLayers(box).Contains(point)) { ShowAllLayers(editor); return; }
        for (int row = 0; row < MapInspection.SidebarOrder.Count; row++)
            foreach (int action in new[] { 0, 2 })
                if (LayerAction(box, row, action).Contains(point)) ChangeLayerFilter(MapInspection.SidebarOrder[row], action, editor);
    }

    private void DrawLayerPanel(float width, DecalEditor editor)
    {
        Rectangle box = LayerBox(width);
        UiSurface(box);
        Text(L("Editor layer visibility"), box.X + 8, box.Y + 8, Accent, EditorTheme.Group);
        Button(ResetLayers(box), L("Show all layers"), false);
        for (int row = 0; row < MapInspection.SidebarOrder.Count; row++)
        {
            int category = MapInspection.SidebarOrder[row];
            string label = L(MapInspection.Categories[category]);
            Text(label, box.X + 8, box.Y + 33 + row * 21, EditorTheme.Text, EditorTheme.Body);
            IconButton(LayerAction(box, row, 0), EditorIcon.Visible, F($"Hide/show {label}"), !LayerOwnHidden(category, editor));
            IconButton(LayerAction(box, row, 2), EditorIcon.Star, F($"Solo {label}"), soloCategory == category);
        }
    }

    public void RenderObjectVisibility(DecalEditor editor, Action render)
    {
        if (!LayerHidden(MapInspection.Entities) && !LayerHidden(MapInspection.Triggers)) { render(); return; }
        var suppressed = editor.Room?.Objects.Where(item => LayerHidden(item.Layer == ObjectLayer.Entities
                ? MapInspection.Entities : MapInspection.Triggers) && item.Name != "player")
            .Select(editor.Objects.Instance).OfType<Monocle.Entity>().Where(instance => instance.Visible).Distinct().ToArray() ?? [];
        foreach (var entity in suppressed) entity.Visible = false;
        try { render(); }
        finally { foreach (var entity in suppressed) entity.Visible = true; }
    }
}
