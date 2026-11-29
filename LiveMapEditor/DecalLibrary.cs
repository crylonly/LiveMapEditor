using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Monocle;

namespace Celeste.Mod.LiveMapEditor;

internal sealed partial class EditorOverlay
{
    private sealed record DirectoryRow(string Path, string Name, int Level, bool HasChildren);
    private readonly HashSet<string> expanded = new(StringComparer.OrdinalIgnoreCase) { "" };
    private readonly Dictionary<string, List<DirectoryRow>> directories = new(StringComparer.OrdinalIgnoreCase);
    private List<DirectoryRow> treeRows = [];
    private IReadOnlyList<DecalAsset>? catalogVersion;
    private string? galleryFolder;
    private string? galleryQuery;
    private DecalAsset[] galleryItems = [];
    private int treeScroll;
    private bool libraryPinned;
    private bool objectLibrary;
    private enum LibraryForm { Quick, Floating, Full }
    private LibraryForm libraryForm;
    private DecalAsset? replacementCandidate;
    private static Rectangle LibraryFormButton(LibraryLayout lib, int i) =>
        new(lib.Frame.Right - 181 + i * 25, lib.Frame.Bottom - 27, 21, 19);

    private readonly record struct LibraryLayout(Rectangle Frame, Rectangle Search, Rectangle Pin, Rectangle Close,
        Rectangle Smaller, Rectangle Larger, Rectangle Tree, Rectangle Gallery, Rectangle Note, int Size,
        MaterialPresentation Presentation, float Transition, (int Width, int Height, int Columns, int First)? Prior, int First)
    {
        public int GalleryOffset { get; init; }
        public int TreeOffset { get; init; }
        public int AvailableWidth => Gallery.Width - ScrollGutter;
        public int CardWidth => Presentation == MaterialPresentation.Grid ? Size :
            Presentation == MaterialPresentation.List ? AvailableWidth : Math.Max(1, AvailableWidth / Math.Max(1, AvailableWidth / (Size + 70)));
        public int CardHeight => Presentation == MaterialPresentation.Grid ? Size : Presentation == MaterialPresentation.List ?
            17 + (Size - 36) / 7 : 31 + (Size - 36) / 3;
        public int Columns => Math.Max(1, AvailableWidth / Math.Max(1, CardWidth));
        public int Rows => Math.Max(1, Gallery.Height / CardHeight);
        public int TreeRows => Math.Max(1, Tree.Height / 18);
        public Rectangle Tile(int i)
        {
            Rectangle current = new(Gallery.X + i % Columns * CardWidth, Gallery.Y + i / Columns * CardHeight - GalleryOffset, CardWidth - 3, CardHeight - 3);
            if (Prior is not { } prior || Transition >= 1) return current;
            int old = i + First * Columns - prior.First;
            if (old < 0) return current;
            int x = Gallery.X + old % prior.Columns * prior.Width;
            int y = Gallery.Y + old / prior.Columns * prior.Height - GalleryOffset;
            if (y >= Gallery.Bottom) return current;
            float amount = Transition;
            int Lerp(int a, int b) => (int)MathF.Round(MathHelper.Lerp(a, b, amount));
            return new(Lerp(x, current.X), Lerp(y, current.Y),
                Lerp(prior.Width - 3, current.Width), Lerp(prior.Height - 3, current.Height));
        }
        public Rectangle FolderRow(int i) => new(Tree.X, Tree.Y + i * 18 - TreeOffset, Tree.Width - ScrollGutter, 17);
    }

    private LibraryLayout LibraryBounds(EditorLayout layout) => LibraryBoundsForPage(layout, RequestedPage);

    private LibraryLayout LibraryBoundsForPage(EditorLayout layout, MaterialView page)
    {
        int width = (int)(layout.Frame.Width / layout.UiScale);
        int height = (int)(layout.Frame.Height / layout.UiScale);
        int panelWidth = libraryForm switch { LibraryForm.Quick => Math.Min(width - 36, 503),
            LibraryForm.Floating => Math.Min(width - 36, 364), _ => width - 36 };
        int panelHeight = libraryForm switch { LibraryForm.Quick => 128, LibraryForm.Floating => 249, _ => height - 36 };
        int y = libraryForm switch { LibraryForm.Quick => height - panelHeight - 25, LibraryForm.Floating => 34, _ => 18 };
        Rectangle rect = new(18, y, panelWidth, panelHeight);
        bool browse = libraryForm != LibraryForm.Quick &&
            (libraryDocument?.Replacing == true || page == MaterialView.Browse);
        int left = browse ? (libraryForm == LibraryForm.Floating ? 102 : 139) : 0;
        int noteHeight = Math.Max(0, (int)MathF.Round(Math.Min(68, (rect.Height - 84) * .27f) * materialNoteProgress));
        var gallery = new Rectangle(rect.X + left + 10, rect.Y + 41, rect.Width - left - 18, rect.Height - 75 - noteHeight);
        var note = new Rectangle(gallery.X, gallery.Bottom + 1, gallery.Width, noteHeight);
        return new LibraryLayout(rect, new Rectangle(rect.X + 111, rect.Y + 7, rect.Width - 170, 20),
            new Rectangle(rect.Right - 54, rect.Y + 7, 21, 20), new Rectangle(rect.Right - 29, rect.Y + 7, 20, 20),
            new Rectangle(rect.Right - 108, rect.Bottom - 26, 15, 17), new Rectangle(rect.Right - 26, rect.Bottom - 26, 16, 17),
            new Rectangle(rect.X + 8, rect.Y + 43, Math.Max(0, left - 8), rect.Height - 76),
            gallery, note, MaterialSize, Presentation, materialLayoutProgress, priorMaterialLayout,
            libraryDocument is { } document ? MaterialScrollRow(document) : 0);
    }

    private void OpenLibrary(DecalEditor decals, bool forTiles = false, bool forStyles = false, bool forObjects = false,
        LibraryForm form = LibraryForm.Full)
    {
        decals.ClosePalette();
        styles.ClosePalette();
        decals.CancelReplacement();
        locatedMaterial = null;
        locateName = locateTexture = null;
        libraryDocument = decals;
        libraryHoverFooter = null;
        materialNote = null;
        priorMaterialLayout = null;
        libraryForm = form;
        tileLibrary = forTiles;
        styleLibrary = forStyles;
        objectLibrary = forObjects;
        ResetMaterialPage();
        if (forObjects) objects.EnsureCatalog();
        if (forStyles) styles.EnsureCatalog();
        LibraryOpen = true;
    }

    private void CloseLibrary(DecalEditor decals)
    {
        decals.AcceptText();
        decals.CancelReplacement();
        replacementCandidate = null;
        if (materialSizeDragging) persistPreferences?.Invoke();
        materialSizeDragging = false;
        locateName = locateTexture = null;
        locatedMaterial = null;
        LibraryOpen = false;
    }

    private void OpenReplacement(DecalEditor decals)
    {
        OpenLibrary(decals, form: LibraryForm.Floating);
        if (!decals.StartReplacement()) CloseLibrary(decals);
    }

    private void UpdateLibrary(DecalEditor decals)
    {
        if (!ReferenceEquals(catalogVersion, decals.Catalog.Assets))
        {
            catalogVersion = decals.Catalog.Assets;
            directories.Clear();
            HashSet<string> paths = new(StringComparer.OrdinalIgnoreCase) { "" };
            foreach (DecalAsset asset in catalogVersion)
                for (string folder = asset.Folder; folder.Length > 0 && paths.Add(folder); folder = Parent(folder)) { }
            foreach (string path in paths.Where(path => path.Length > 0).Order(StringComparer.OrdinalIgnoreCase))
            {
                string parent = Parent(path);
                if (!directories.TryGetValue(parent, out var children))
                    directories.Add(parent, children = []);
                children.Add(new DirectoryRow(path, path[(parent.Length == 0 ? 0 : parent.Length + 1)..],
                    path.Count(c => c == '/') + 1, false));
            }
            RebuildTree();
            galleryQuery = null;
        }
        if (galleryFolder == decals.Folder && galleryQuery == decals.Search)
            return;
        galleryFolder = decals.Folder;
        galleryQuery = decals.Search;
        string prefix = galleryFolder.Length == 0 ? "" : galleryFolder + "/";
        galleryItems = catalogVersion.Where(asset => galleryQuery.Length > 0
            ? asset.Path.Contains(galleryQuery, StringComparison.OrdinalIgnoreCase)
            : asset.Path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToArray();
    }

    private static string Parent(string folder)
    {
        int slash = folder.LastIndexOf('/');
        return slash >= 0 ? folder[..slash] : "";
    }

    private void RebuildTree()
    {
        treeRows = [];
        void Add(DirectoryRow row)
        {
            bool hasChildren = directories.TryGetValue(row.Path, out var children);
            treeRows.Add(row with { HasChildren = hasChildren });
            if (children != null && expanded.Contains(row.Path))
                foreach (DirectoryRow child in children)
                    Add(child);
        }
        Add(new DirectoryRow("", "All decals", 0, true));
    }

    private string GalleryKey => $"Gallery/{LibraryKind}/{PresentedPage}";
    private string TreeKey => $"Directory/{LibraryKind}";

    private ScrollView GalleryView(LibraryLayout lib, int assets, int scroll) =>
        ReadScroll(GalleryKey, lib.Gallery, (assets + lib.Columns - 1) / lib.Columns - lib.Rows, lib.CardHeight, scroll);

    private ScrollView DirectoryView(LibraryLayout lib, int items, int scroll) =>
        ReadScroll(TreeKey, lib.Tree, items - lib.TreeRows, 18, scroll);

    private string? libraryHoverFooter;
    private Point MaterialPageOffset(EditorLayout layout) =>
        new((int)MathF.Round(layout.UiScale * 16 * (1 - materialPageOpacity)), 0);

    private void ShowLibraryHoverFooter(LibraryLayout lib, string? value)
    {
        if (value != null) libraryHoverFooter = value;
        if (libraryHoverFooter != null) LibraryFooter(lib, libraryHoverFooter);
    }

    private void LibraryFooter(LibraryLayout lib, string value, Color? color = null)
    {
        int x = lib.Frame.X + 8;
        int width = PresentationButton(lib, 0).Left - x - EditorTheme.Gap;
        DrawReservedLabel(new(x, lib.Frame.Bottom - 26, width, 17), value, color ?? Muted, EditorTheme.Body);
    }

    private void DrawReservedLabel(Rectangle area, string value, Color color, float font)
    {
        if (area.Width < 12) return;
        string caption = Trim(value, area.Width, font);
        Text(caption, area.X, area.Y + 3, color, font);
        if (caption != value && PointOver(area)) TooltipAt(area, value);
    }

    private void InputLibrary(EditorLayout layout, Vector2 pixel, EditorInput input, DecalEditor decals)
    {
        if (input.Pressed(Keys.Escape))
        {
            if (decals.Typing) decals.CancelText();
            else CloseLibrary(decals);
            return;
        }
        if (decals.Replacing && !decals.Typing && (input.Held(Keys.LeftControl) || input.Held(Keys.RightControl)) &&
            (input.Pressed(Keys.Z) || input.Pressed(Keys.Y)))
        {
            CloseLibrary(decals);
            if (input.Pressed(Keys.Z)) decals.Undo();
            else decals.Redo();
            return;
        }
        LibraryLayout lib = LibraryBounds(layout);
        Point p = Local(layout, layout.Frame, pixel);
        if (input.LeftPressed && lib.Close.Contains(p))
        {
            CloseLibrary(decals);
            return;
        }
        if (input.LeftPressed && lib.Pin.Contains(p))
        {
            decals.AcceptText();
            libraryPinned = !libraryPinned;
            return;
        }
        if (PageLeaving || materialPageOpacity < .35f)
        {
            if (!decals.Replacing && libraryForm != LibraryForm.Quick) InputMaterialHeader(lib, p, input, decals);
            return;
        }
        if (InputMaterialSize(layout, lib, p, input, decals)) return;
        if (InputMaterialPresentation(layout, lib, p, input, decals)) return;
        if (input.LeftPressed)
            for (int i = decals.Replacing ? 1 : 0; i < 3; ++i)
                if (LibraryFormButton(lib, i).Contains(p))
                {
                    bool browse = BrowseGutter;
                    int scroll = tileLibrary ? tileScroll : styleLibrary ? styles.CatalogScroll : objectLibrary ? objects.Scroll : decals.Scroll;
                    int first = scroll * lib.Columns;
                    if (i == (int)LibraryForm.Quick)
                    {
                        CloseLibrary(decals);
                        if (preferences?.ShelfOpen != true) ToggleShelf();
                        return;
                    }
                    libraryForm = (LibraryForm)i;
                    if (browse && libraryForm != LibraryForm.Quick)
                    {
                        int row = first / LibraryBounds(layout).Columns;
                        if (tileLibrary) tileScroll = row;
                        else if (styleLibrary) styles.CatalogScroll = row;
                        else if (objectLibrary) objects.Scroll = row;
                        else decals.Scroll = row;
                    }
                    return;
                }
        if (!decals.Replacing && libraryForm != LibraryForm.Quick && InputMaterialHeader(lib, p, input, decals)) return;
        pixel -= MaterialPageOffset(layout).ToVector2();
        p = Local(layout, layout.Frame, pixel);
        if (!decals.Replacing && (libraryForm == LibraryForm.Quick || PresentedPage != MaterialView.Browse))
        { InputShelf(lib, p, input, decals); return; }
        if (objectLibrary)
        {
            InputObjectLibrary(lib, p, input, decals);
            return;
        }
        if (styleLibrary)
        {
            InputStyleLibrary(lib, p, input, decals);
            return;
        }
        if (tileLibrary)
        {
            InputTileLibrary(lib, p, input, decals);
            return;
        }
        decals.UpdateText(input);
        UpdateLibrary(decals);
        var gallery = GalleryView(lib, galleryItems.Length, decals.Scroll);
        var tree = DirectoryView(lib, treeRows.Count, treeScroll);
        if (InputScroll(GalleryKey, gallery, p, input, decals.Scroll, out int next)) { decals.Scroll = next; return; }
        if (InputScroll(TreeKey, tree, p, input, treeScroll, out treeScroll)) return;
        lib = lib with { GalleryOffset = gallery.Remainder, TreeOffset = tree.Remainder };
        if (decals.Replacing)
        {
            int index = gallery.Content.Contains(p)
                ? Enumerable.Range(0, gallery.Visible * lib.Columns).FirstOrDefault(i => lib.Tile(i).Contains(p), -1) : -1;
            int first = gallery.First * lib.Columns;
            DecalAsset? hovered = index >= 0 && first + index < galleryItems.Length ? galleryItems[first + index] : null;
            if (hovered != replacementCandidate)
            {
                replacementCandidate = hovered;
                decals.ShowReplacement(hovered);
            }
            if (hovered != null && !decals.Typing && input.Pressed(Keys.Enter))
            {
                decals.ConfirmReplacement(hovered);
                CloseLibrary(decals);
                return;
            }
        }
        if (!input.LeftPressed)
            return;
        if (lib.Search.Contains(p))
        {
            decals.Focus("Search");
            return;
        }
        decals.AcceptText();
        if (tree.Content.Contains(p))
        {
            int item = (tree.Offset + p.Y - lib.Tree.Y) / 18;
            if (item >= treeRows.Count)
                return;
            DirectoryRow row = treeRows[item];
            if (row.HasChildren && (decals.Folder == row.Path || p.X < lib.Tree.X + Indent(row) + 14))
            {
                if (!expanded.Add(row.Path))
                    expanded.Remove(row.Path);
                RebuildTree();
                treeScroll = Math.Clamp(treeScroll, 0, Math.Max(0, treeRows.Count - lib.TreeRows));
            }
            else
            {
                decals.Navigate(row.Path);
                if (row.HasChildren && expanded.Add(row.Path))
                    RebuildTree();
            }
        }
        else if (gallery.Content.Contains(p))
        {
            int start = gallery.First * lib.Columns;
            int count = Math.Min(gallery.Visible * lib.Columns, galleryItems.Length - start);
            for (int i = 0; i < count; i++)
            {
                if (!lib.Tile(i).Contains(p))
                    continue;
                var item = galleryItems[start + i];
                if (FavoriteClick(decals, lib.Tile(i), p, MaterialKey.Decal(item), item.Path)) return;
                if (decals.Replacing)
                {
                    decals.ConfirmReplacement(item);
                    CloseLibrary(decals);
                    break;
                }
                decals.Choose(item);
                if (!libraryPinned)
                    CloseLibrary(decals);
                break;
            }
        }
    }

    private static int Indent(DirectoryRow row) => Math.Min(row.Level * 10, 60);

    private void RenderLibrary(GraphicsDevice graphics, EditorLayout layout, DecalEditor decals)
    {
        LibraryLayout lib = LibraryBoundsForPage(layout, PresentedPage);
        ApplyLocate(lib, decals);
        materialInfoHits.Clear();
        PanelAt(graphics, layout, layout.Frame, _ => RenderLibraryChrome(lib, decals));
        if (materialPageOpacity <= 0) return;
        Rectangle clip = PhysicalBounds(layout, lib.Frame);
        bool hover = collectHover;
        if (PageLeaving || materialPageOpacity < .35f) collectHover = false;
        try
        {
            TransientUi(graphics, layout, materialPageSurface, clip, materialPageOpacity,
                () => PanelAt(graphics, layout, layout.Frame, _ => RenderLibraryPage(layout, lib, decals)), MaterialPageOffset(layout));
        }
        finally { collectHover = hover; }
    }

    private void RenderLibraryChrome(LibraryLayout lib, DecalEditor decals)
    {
        UiSurface(lib.Frame);
        IconButton(lib.Pin, EditorIcon.Pin, libraryPinned ? L("Unpin asset library") : L("Pin asset library"), libraryPinned);
        WindowClose(lib.Close, L("Close asset library"));
        DrawMaterialSize(lib);
        string[] forms = [L("Quick shelf"), L("Floating browser"), L("Full library")];
        EditorIcon[] icons = [EditorIcon.Decal, EditorIcon.Overlay, EditorIcon.Library];
        for (int i = decals.Replacing ? 1 : 0; i < forms.Length; ++i)
            IconButton(LibraryFormButton(lib, i), icons[i], forms[i], i == (int)libraryForm);
        DrawMaterialPresentation(lib);
        if (!decals.Replacing && libraryForm != LibraryForm.Quick) RenderMaterialHeader(lib, decals);
    }

    private void RenderLibraryPage(EditorLayout layout, LibraryLayout lib, DecalEditor decals)
    {
        if (!decals.Replacing && (libraryForm == LibraryForm.Quick || PresentedPage != MaterialView.Browse))
        { RenderShelf(lib, decals); return; }
        if (objectLibrary)
        {
            RenderObjectGallery(layout, lib, decals);
            return;
        }
        if (styleLibrary)
        {
            RenderStyleGallery(layout, lib, decals);
            return;
        }
        if (tileLibrary)
        {
            RenderTileGallery(lib, decals);
            return;
        }

        UpdateLibrary(decals);
        Text(decals.Replacing ? L("Replace decals") : L("Decal library"), lib.Tree.X, lib.Frame.Y + 11, Accent, EditorTheme.Group);
        string search = decals.EditingField("Search") ? decals.FieldCaption("Search") : decals.Search;
        FieldBox(lib.Search, search.Length == 0 ? L("Search all decals") : search, decals.EditingField("Search"));
        EditorTheme.Surface(lib.Tree, EditorTheme.Canvas * .78f);
        var tree = DirectoryView(lib, treeRows.Count, treeScroll);
        var gallery = GalleryView(lib, galleryItems.Length, decals.Scroll);
        lib = lib with { GalleryOffset = gallery.Remainder, TreeOffset = tree.Remainder };
        int treeFirst = tree.First;
        ClipUi(tree.Content, () =>
        {
            for (int i = 0; i < tree.Visible && treeFirst + i < treeRows.Count; i++)
            {
                DirectoryRow row = treeRows[treeFirst + i];
                Rectangle rect = lib.FolderRow(i);
                HoverControl(rect);
                bool active = decals.Folder == row.Path && decals.Search.Length == 0;
                if (active)
                    EditorTheme.Surface(rect, EditorTheme.Selected);
                int x = rect.X + Indent(row);
                if (row.HasChildren)
                    DrawDisclosure(new Vector2(x + 7, rect.Center.Y), expanded.Contains(row.Path), "Folder/" + row.Path);
                string name = row.Path.Length == 0 ? L(row.Name) : row.Name;
                Text(Trim(name, rect.Right - x - 17, 0.16f), x + 15, rect.Y + 4, active ? Accent : Color.White, 0.16f);
            }
        });
        DrawScroll(TreeKey, tree);
        int first = gallery.First * lib.Columns;
        int count = Math.Min(lib.Columns * gallery.Visible, galleryItems.Length - first);
        ClipUi(gallery.Content, () =>
        {
            for (int i = 0; i < count; i++)
            {
                DecalAsset asset = galleryItems[first + i];
                Rectangle rect = lib.Tile(i);
                MaterialCard(lib, rect, asset.Name, asset.Path, null, null, decals.Catalog.Thumbnail(asset),
                    EditorIcon.Decal, asset == decals.Asset || asset == replacementCandidate);
                if (asset.Frames > 1 && lib.Presentation == MaterialPresentation.Grid)
                {
                    Draw.Rect(rect.X + 1, rect.Y + 1, 14, 10, Panel);
                    Text(asset.Frames.ToString(), rect.X + 3, rect.Y + 2, Accent, 0.12f);
                }
                FavoriteButton(decals, rect, MaterialKey.Decal(asset));
                MarkLocated(rect, MaterialKey.Decal(asset));
            }
        });
        DrawScroll(GalleryKey, gallery);
        if (count == 0)
            Text(L("No matching decals"), lib.Gallery.X + 4, lib.Gallery.Y + 4, Muted, 0.17f);
        string details = decals.Asset is { } chosen ? "decals/" + chosen.Path : F($"{galleryItems.Length} decals");
        LibraryFooter(lib, details);
    }

    private static void DrawThumbnail(MTexture texture, Rectangle bounds)
    {
        float fit = Math.Min(bounds.Width / (float)Math.Max(1, texture.Width), bounds.Height / (float)Math.Max(1, texture.Height));
        texture.DrawCentered(bounds.Center.ToVector2(), Color.White, fit);
    }
}
