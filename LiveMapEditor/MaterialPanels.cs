using Microsoft.Xna.Framework;
using Monocle;
using Element = Celeste.BinaryPacker.Element;

namespace Celeste.Mod.LiveMapEditor;

internal sealed partial class EditorOverlay
{
    private readonly MaterialView[] materialViews = new MaterialView[6];
    private readonly int[] materialScroll = new int[6];
    private MaterialView presentedPage;
    private MaterialView RequestedPage => materialViews[(int)LibraryKind];
    private MaterialView PresentedPage => libraryDocument?.Replacing == true || libraryForm == LibraryForm.Quick
        ? MaterialView.Browse : presentedPage;
    private UiTrack materialPageMotion;
    private float materialPageOpacity = 1;
    private bool PageLeaving => PresentedPage != RequestedPage && libraryDocument?.Replacing == false && libraryForm != LibraryForm.Quick;

    private void ResetMaterialPage()
    {
        presentedPage = RequestedPage;
        materialPageMotion = default;
        materialPageOpacity = 1;
    }

    private void StepMaterialPage()
    {
        if (!LibraryOpen || libraryDocument?.Replacing != false || libraryForm == LibraryForm.Quick) return;
        bool leaving = PageLeaving;
        materialPageOpacity = Step(ref materialPageMotion, leaving ? 0 : 1, leaving ? .09f : .15f, UiEase.InOut, 1);
        if (!leaving || materialPageOpacity > 0) return;
        presentedPage = RequestedPage;
        priorMaterialLayout = null;
        libraryHoverFooter = null;
        materialScroll[(int)LibraryKind] = 0;
        if (PresentedPage != MaterialView.Browse) ResetScroll(GalleryKey);
        ClearTooltip();
        materialPageOpacity = Step(ref materialPageMotion, 1, .15f, UiEase.InOut);
    }
    private Guid? managePreset;
    private enum MaterialAction { Choose, Favorite, Rename, Delete }
    private sealed record ShelfItem(MaterialEntry Entry, MaterialPreset? Preset);
    private sealed record ShelfAsset(Action Select, Func<MTexture?> Image, string? Description = null, string? Source = null);
    private static EditorIcon MaterialIcon(MaterialKind kind) => kind switch
    {
        MaterialKind.ForegroundTile => EditorIcon.ForegroundTiles,
        MaterialKind.BackgroundTile => EditorIcon.BackgroundTiles,
        MaterialKind.Entity => EditorIcon.Entity,
        MaterialKind.Trigger => EditorIcon.Trigger,
        MaterialKind.Styleground => EditorIcon.Style,
        _ => EditorIcon.Decal
    };

    private MaterialKind LibraryKind => tileLibrary ? (tiles.Layer == TileLayer.Foreground ?
        MaterialKind.ForegroundTile : MaterialKind.BackgroundTile) : styleLibrary ? MaterialKind.Styleground :
        objectLibrary ? (objects.Layer == ObjectLayer.Entities ? MaterialKind.Entity : MaterialKind.Trigger) : MaterialKind.Decal;
    private static bool SupportsPresets(MaterialKind kind) => kind is not (MaterialKind.ForegroundTile or MaterialKind.BackgroundTile);
    private static Rectangle MaterialTab(LibraryLayout lib, int i) => new(lib.Frame.X + 8 + 61 * i, lib.Frame.Y + 28, 57, 13);
    private static Rectangle PresetSave(LibraryLayout lib) => new(lib.Frame.X + 255, lib.Frame.Y + 28, 81, 13);
    private static Rectangle MaterialStar(Rectangle rect) => new(rect.Right - 15, rect.Y + 1, 14, 13);
    private static Rectangle MaterialRename(Rectangle rect) => new(rect.X + 1, rect.Y + 1, 15, 13);
    private static Rectangle MaterialDelete(Rectangle rect) => new(rect.X + 17, rect.Y + 1, 14, 13);

    private bool FavoriteClick(DecalEditor document, Rectangle card, Point p, MaterialKey key, string label)
    {
        if (!MaterialStar(card).Contains(p)) return false;
        document.Materials.Favorite(key, label);
        return true;
    }

    private void FavoriteButton(DecalEditor document, Rectangle card, MaterialKey key)
    {
        bool saved = document.Materials.IsFavorite(key);
        IconButton(MaterialStar(card), EditorIcon.Star, saved ? L("Remove favorite") : L("Add favorite"), saved,
            size: 10, idleColor: EditorTheme.Muted * .72f, identity: $"Favorite/{LibraryKind}/{key}");
    }

    private MaterialPreset? MakePreset(DecalEditor document, MaterialKind kind)
    {
        if (kind == MaterialKind.Decal && document.Selection.Count == 1 && document.Selected.FirstOrDefault() is { } decal)
        {
            Element data = decal.Pack();
            data.Attributes?.Remove("id");
            data.Attributes?.Remove("x");
            data.Attributes?.Remove("y");
            return new(Guid.NewGuid(), kind, decal.Texture, "", (int)decal.Layer, data);
        }
        if (kind is MaterialKind.Entity or MaterialKind.Trigger && objects.Selection.Count == 1 && objects.Selected is { } item)
        {
            Element data = MapBinary.Copy(item.Move(Vector2.Zero).Data);
            data.Attributes?.Remove("id");
            return new(Guid.NewGuid(), kind, item.Name, objects.PresetDefinition(item.Name)?.Plugin.Source.Owner ?? "", (int)item.Layer, data);
        }
        if (kind == MaterialKind.Styleground && styles.Row is { } row)
            return new(Guid.NewGuid(), kind, styles.Label(row), styles.PresetDefinition(row.Element.Name)?.Plugin.Source.Owner ?? "",
                (int)row.Layer, MapBinary.Copy(row.Element));
        return null;
    }

    private bool CanSavePreset(DecalEditor document, MaterialKind kind) => kind switch
    {
        MaterialKind.Decal => document.Selection.Count == 1,
        MaterialKind.Entity or MaterialKind.Trigger => objects.Selection.Count == 1 && objects.Selected != null,
        MaterialKind.Styleground => styles.Row != null,
        _ => false
    };

    private bool InputMaterialHeader(LibraryLayout lib, Point p, EditorInput input, DecalEditor document)
    {
        if (!input.LeftPressed) return false;
        MaterialKind kind = LibraryKind;
        int category = (int)kind;
        for (int i = 0; i < (SupportsPresets(kind) ? 4 : 3); i++)
            if (MaterialTab(lib, i).Contains(p))
            {
                document.AcceptText();
                materialViews[category] = (MaterialView)i;
                managePreset = null;
                return true;
            }
        if (!PresetSave(lib).Contains(p) || !CanSavePreset(document, kind)) return false;
        document.AcceptText();
        if (MakePreset(document, kind) is { } preset)
        {
            materialViews[category] = MaterialView.Presets;
            materialScroll[category] = 0;
            SetLibrarySearch(document, "");
            document.FocusExternal("Materials/Name", preset.Label, name => document.Materials.SetPreset(preset, name));
        }
        return true;
    }

    private void RenderMaterialHeader(LibraryLayout lib, DecalEditor document)
    {
        MaterialKind kind = LibraryKind;
        string[] labels = [L("Browse"), L("Favorites"), L("Recent"), L("Presets")];
        for (int i = 0; i < (SupportsPresets(kind) ? 4 : 3); i++)
            Button(MaterialTab(lib, i), labels[i], (int)materialViews[(int)kind] == i);
        if (CanSavePreset(document, kind)) Button(PresetSave(lib), L("Save selection"), false);
    }

    private IEnumerable<ShelfItem> ShelfRows(DecalEditor document, MaterialKind kind)
    {
        if (libraryForm == LibraryForm.Quick)
            return document.Materials.Get(MaterialView.Favorites, kind).Concat(document.Materials.Get(MaterialView.Recent, kind))
                .DistinctBy(entry => entry.Key).Select(entry => new ShelfItem(entry, document.Materials.FindPreset(entry.Key)));
        MaterialView view = PresentedPage;
        if (view == MaterialView.Presets)
            return document.Materials.Presets(kind).Select(preset => new ShelfItem(new(MaterialKey.Preset(preset), preset.Label), preset));
        return document.Materials.Get(view, kind).Select(entry => new ShelfItem(entry, document.Materials.FindPreset(entry.Key)));
    }

    private string LibrarySearch(DecalEditor document) => tileLibrary ? tileQueries[(int)tiles.Layer] :
        styleLibrary ? styles.Search : objectLibrary ? objects.Search : document.Search;

    private void SetLibrarySearch(DecalEditor document, string query)
    {
        if (tileLibrary) { tileQueries[(int)tiles.Layer] = query; tileScroll = 0; }
        else if (styleLibrary) { styles.Search = query; styles.Filter(); }
        else if (objectLibrary) { objects.Search = query; objects.Filter(); }
        else document.SearchAssets(query);
        materialScroll[(int)LibraryKind] = 0;
    }

    private ShelfItem[] VisibleShelf(DecalEditor document, MaterialKind kind)
    {
        string search = LibrarySearch(document);
        return ShelfRows(document, kind).Where(item => item.Entry.Label.Contains(search, StringComparison.OrdinalIgnoreCase) ||
            item.Entry.Key.Name.Contains(search, StringComparison.OrdinalIgnoreCase)).ToArray();
    }

    private ShelfAsset? ResolveShelf(DecalEditor document, ShelfItem shelf)
    {
        MaterialKey key = shelf.Entry.Key;
        if (shelf.Preset is { } preset)
        {
            if (key.Kind == MaterialKind.Decal && document.Catalog.Resolve(preset.Map.Attr("texture")) is { } decal)
                return new(() => document.ChoosePreset(decal, preset), () => document.Catalog.Thumbnail(decal));
            if (key.Kind is MaterialKind.Entity or MaterialKind.Trigger &&
                objects.PresetDefinition(preset.Map.Name) is { } definition &&
                (preset.Owner == "" || preset.Owner == definition.Plugin.Source.Owner))
            {
                ObjectAsset? source = objects.AllAssets.FirstOrDefault(item => item.Definition == definition);
                var asset = new ObjectAsset(definition, new LoennPlacement(preset.Label, preset.Map.Attributes ?? new()),
                    definition.Plugin.Source.Owner, preset.Label, source?.Texture);
                return new(() => objects.ChoosePreset(asset, preset), () => asset.Texture, definition.Description, definition.Plugin.Source.Owner);
            }
            if (key.Kind == MaterialKind.Styleground && styles.PresetDefinition(preset.Map.Name) is { } style &&
                (preset.Owner == "" || preset.Owner == style.Plugin.Source.Owner))
            {
                MTexture? texture = null;
                if (preset.Map.Name == "parallax")
                {
                    var atlas = preset.Map.Attr("atlas") == "misc" ? GFX.Misc : GFX.Game;
                    string path = preset.Map.Attr("texture");
                    if (!atlas.Has(path)) return null;
                    texture = atlas[path];
                }
                return new(() => styles.AddPreset(preset), () => texture, style.Description, style.Plugin.Source.Owner);
            }
            return null;
        }
        switch (key.Kind)
        {
            case MaterialKind.Decal:
                if (document.Catalog.Resolve(key.Name) is { } decal)
                    return new(() => document.Choose(decal), () => document.Catalog.Thumbnail(decal));
                break;
            case MaterialKind.ForegroundTile:
            case MaterialKind.BackgroundTile:
                if (tiles.Catalog.FirstOrDefault(item => MaterialKey.Tile(tiles.Layer, item) == key) is { } tile)
                    return new(() => tiles.Choose(tile), () => tile.Thumbnail);
                break;
            case MaterialKind.Styleground:
                if (styles.AllAssets.FirstOrDefault(item => MaterialKey.Style(item) == key) is { } style)
                    return new(() => styles.Add(style), () => style.Texture, style.Placement.Description ?? style.Definition.Description, style.Source);
                break;
            case MaterialKind.Entity:
            case MaterialKind.Trigger:
                if (objects.AllAssets.FirstOrDefault(item => MaterialKey.Object(item) == key) is { } obj)
                    return new(() => objects.Choose(obj), () => obj.Texture, obj.Placement.Description ?? obj.Definition.Description, obj.Source);
                break;
        }
        return null;
    }

    private void InputShelf(LibraryLayout lib, Point p, EditorInput input, DecalEditor document)
    {
        if (document.TypingIn("Materials/")) document.UpdateText(input);
        MaterialKind kind = LibraryKind;
        int index = (int)kind;
        var items = VisibleShelf(document, kind);
        var gallery = GalleryView(lib, items.Length, materialScroll[index]);
        if (InputScroll(GalleryKey, gallery, p, input, materialScroll[index], out materialScroll[index], wheel: 2)) return;
        lib = lib with { GalleryOffset = gallery.Remainder };
        if (!input.LeftPressed) return;
        if (lib.Search.Contains(p))
        {
            document.FocusExternal("Materials/Search", LibrarySearch(document), text => SetLibrarySearch(document, text), live: true);
            return;
        }
        document.AcceptText();
        if (tileLibrary && (lib.FolderRow(0).Contains(p) || lib.FolderRow(1).Contains(p)))
        {
            tiles.SetLayer(lib.FolderRow(0).Contains(p) ? TileLayer.Foreground : TileLayer.Background);
            return;
        }
        if (!gallery.Content.Contains(p)) return;
        int first = gallery.First * lib.Columns;
        for (int i = 0; i < lib.Columns * gallery.Visible && first + i < items.Length; i++)
        {
            Rectangle rect = lib.Tile(i);
            if (!rect.Contains(p)) continue;
            var item = items[first + i];
            if (FavoriteClick(document, rect, p, item.Entry.Key, item.Entry.Label)) return;
            if (item.Preset is { } preset && PresentedPage == MaterialView.Presets)
            {
                if (MaterialRename(rect).Contains(p))
                {
                    document.FocusExternal("Materials/Name", preset.Label, name => document.Materials.SetPreset(preset, name));
                    return;
                }
                if (MaterialDelete(rect).Contains(p))
                {
                    if (managePreset == preset.Id) { document.Materials.DeletePreset(preset.Id); managePreset = null; }
                    else managePreset = preset.Id;
                    return;
                }
            }
            managePreset = null;
            if (ResolveShelf(document, item) is { } asset)
            {
                asset.Select();
                if (!libraryPinned) CloseLibrary(document);
            }
            return;
        }
    }

    private void RenderShelf(LibraryLayout lib, DecalEditor document)
    {
        MaterialKind kind = LibraryKind;
        int index = (int)kind;
        bool naming = document.EditingField("Materials/Name"), searching = document.EditingField("Materials/Search");
        if (naming) FieldBox(lib.Search, document.FieldCaption("Materials/Name"), true);
        else FieldBox(lib.Search, searching ? document.FieldCaption("Materials/Search") :
            LibrarySearch(document).Length == 0 ? L("Search this list") : LibrarySearch(document), searching);
        Text(kind switch { MaterialKind.ForegroundTile => L("FG Tiles"), MaterialKind.BackgroundTile => L("BG Tiles"),
            MaterialKind.Styleground => L("Stylegrounds"), MaterialKind.Entity => L("Entities"), MaterialKind.Trigger => L("Triggers"),
            _ => L("Decals") }, lib.Tree.X, lib.Frame.Y + 10, Accent);
        if (tileLibrary && lib.Tree.Width > 22 && libraryForm != LibraryForm.Quick)
        {
            Button(lib.FolderRow(0), L(TileEditor.LayerNames[0]), tiles.Layer == TileLayer.Foreground, alignment: UiTextAlignment.Left);
            Button(lib.FolderRow(1), L(TileEditor.LayerNames[1]), tiles.Layer == TileLayer.Background, alignment: UiTextAlignment.Left);
        }
        if (naming) LibraryFooter(lib, L("Preset name · Enter to save"), Accent);
        else if (managePreset != null) LibraryFooter(lib, L("Click X again to delete this preset"), Color.Gold);
        else if (document.Materials.Status.Length > 0) LibraryFooter(lib, Message(document.Materials.Status), Color.Gold);
        var items = VisibleShelf(document, kind);
        if (items.Length == 0) Text(L("No saved materials here"), lib.Gallery.X + 4, lib.Gallery.Y + 4, Muted, .17f);
        var gallery = GalleryView(lib, items.Length, materialScroll[index]);
        lib = lib with { GalleryOffset = gallery.Remainder };
        int first = gallery.First * lib.Columns;
        ClipUi(gallery.Content, () =>
        {
            for (int i = 0; i < lib.Columns * gallery.Visible && first + i < items.Length; i++)
            {
                var item = items[first + i];
                Rectangle rect = lib.Tile(i);
                var asset = ResolveShelf(document, item);
                MaterialCard(lib, rect, item.Entry.Label, item.Entry.Key.Name,
                    asset?.Source ?? item.Preset?.Owner, asset?.Description, asset?.Image(), MaterialIcon(kind), false);
                if (asset == null) Text(L("Unavailable"), rect.X + 4, rect.Bottom - 10, EditorTheme.Warning, EditorTheme.Small);
                FavoriteButton(document, rect, item.Entry.Key);
                if (item.Preset is { } preset && PresentedPage == MaterialView.Presets)
                {
                    Button(MaterialRename(rect), "R", false);
                    Button(MaterialDelete(rect), "X", managePreset == preset.Id);
                }
            }
        });
        DrawScroll(GalleryKey, gallery);
    }
}
