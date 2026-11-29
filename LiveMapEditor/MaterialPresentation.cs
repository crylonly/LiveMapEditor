using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Monocle;

namespace Celeste.Mod.LiveMapEditor;

internal enum MaterialPresentation { Grid, Cards, List }

internal sealed partial class EditorOverlay
{
    private readonly record struct MaterialInfo(Rectangle Area, string Label, string Description);
    private readonly List<MaterialInfo> materialInfoHits = [];
    private (string Label, string Description)? materialNote;
    private UiTrack materialNoteMotion, materialLayoutMotion;
    private float materialNoteProgress, materialLayoutProgress = 1;
    private (int Width, int Height, int Columns, int First)? priorMaterialLayout;
    private int noteScroll;
    private (string Text, int Width)? cachedNote;
    private string[] noteLines = [];
    private DecalEditor? libraryDocument;
    private const int MinMaterialSize = 36, MaxMaterialSize = 100;
    private bool materialSizeDragging;
    private int materialSizeAnchor;
    private bool BrowseGutter => libraryForm != LibraryForm.Quick &&
        PresentedPage == MaterialView.Browse;
    private int MaterialSizeKey => LibraryCategory * 3 + (int)Presentation;
    private int MaterialSize => Math.Clamp(preferences?.MaterialSizes?.GetValueOrDefault(MaterialSizeKey,
        preferences.DefaultMaterialSize) ?? 52, MinMaterialSize, MaxMaterialSize);

    private int LibraryCategory => LibraryKind switch
    {
        MaterialKind.ForegroundTile => MapInspection.ForegroundTiles,
        MaterialKind.BackgroundTile => MapInspection.BackgroundTiles,
        MaterialKind.Entity => MapInspection.Entities,
        MaterialKind.Trigger => MapInspection.Triggers,
        MaterialKind.Styleground => MapInspection.Stylegrounds,
        _ => libraryDocument?.Layer == DecalLayer.Background ? MapInspection.BackgroundDecals : MapInspection.ForegroundDecals
    };

    private MaterialPresentation Presentation
    {
        get
        {
            int category = LibraryCategory;
            int configured = preferences?.MaterialPresentations?.GetValueOrDefault(category, -1) ?? -1;
            return configured is >= 0 and <= 2 ? (MaterialPresentation)configured :
                preferences?.DefaultMaterialPresentation is >= 1 and <= 3 ? (MaterialPresentation)(preferences.DefaultMaterialPresentation - 1) :
                category is MapInspection.Triggers or MapInspection.Stylegrounds ? MaterialPresentation.Cards : MaterialPresentation.Grid;
        }
    }

    private static Rectangle PresentationButton(LibraryLayout lib, int index) =>
        new(lib.Frame.Right - 246 + index * 21, lib.Frame.Bottom - 26, 19, 17);

    private static Rectangle MaterialSizeTrack(LibraryLayout lib) =>
        new(lib.Smaller.Right + 2, lib.Smaller.Y, lib.Larger.X - lib.Smaller.Right - 24, lib.Smaller.Height);

    private void DrawMaterialSize(LibraryLayout lib)
    {
        IconButton(lib.Smaller, EditorIcon.Minus, L("Smaller thumbnails"));
        IconButton(lib.Larger, EditorIcon.Plus, L("Larger thumbnails"));
        Rectangle track = MaterialSizeTrack(lib);
        DrawSlider(track, lib.Size, MinMaterialSize, MaxMaterialSize);
        Text(lib.Size.ToString(), track.Right + 4, track.Y + 4, EditorTheme.Text, EditorTheme.Small);
    }

    private bool InputMaterialSize(EditorLayout layout, LibraryLayout lib, Point point, EditorInput input, DecalEditor editor)
    {
        Rectangle track = MaterialSizeTrack(lib);
        if (materialSizeDragging)
        {
            if (!input.LeftHeld)
            {
                materialSizeDragging = false;
                persistPreferences?.Invoke();
            }
            else ApplyMaterialSize(SliderValue(track, point.X, MinMaterialSize, MaxMaterialSize));
            return true;
        }
        if (!input.LeftPressed) return false;
        if (!track.Contains(point) && !lib.Smaller.Contains(point) && !lib.Larger.Contains(point)) return false;
        editor.AcceptText();
        materialSizeDragging = track.Contains(point);
        materialSizeAnchor = MaterialScrollRow(editor) * lib.Columns;
        ApplyMaterialSize(materialSizeDragging ? SliderValue(track, point.X, MinMaterialSize, MaxMaterialSize) :
            lib.Size + (lib.Smaller.Contains(point) ? -8 : 8));
        if (!materialSizeDragging) persistPreferences?.Invoke();
        return true;

        void ApplyMaterialSize(int value)
        {
            value = Math.Clamp(value, MinMaterialSize, MaxMaterialSize);
            if (preferences == null || lib.Size == value) return;
            (preferences.MaterialSizes ??= [])[MaterialSizeKey] = value;
            SetMaterialScrollRow(editor, materialSizeAnchor / LibraryBounds(layout).Columns);
            priorMaterialLayout = null;
        }
    }

    private int MaterialScrollRow(DecalEditor document)
    {
        if (!document.Replacing && PresentedPage != MaterialView.Browse)
            return materialScroll[(int)LibraryKind];
        return tileLibrary ? tileScroll : styleLibrary ? styles.CatalogScroll : objectLibrary ? objects.Scroll : document.Scroll;
    }

    private void SetMaterialScrollRow(DecalEditor document, int row)
    {
        if (!document.Replacing && PresentedPage != MaterialView.Browse)
            materialScroll[(int)LibraryKind] = row;
        else if (tileLibrary) tileScroll = row;
        else if (styleLibrary) styles.CatalogScroll = row;
        else if (objectLibrary) objects.Scroll = row;
        else document.Scroll = row;
    }

    private void AnimateMaterialLibrary()
    {
        StepMaterialPage();
        materialNoteProgress = Step(ref materialNoteMotion, materialNote.HasValue ? 1 : 0, .18f, initial: 0);
        materialLayoutProgress = Step(ref materialLayoutMotion, 1, .18f, UiEase.InOut, 0);
        if (materialLayoutProgress >= 1) priorMaterialLayout = null;
    }

    private bool InputMaterialPresentation(EditorLayout layout, LibraryLayout lib, Point point, EditorInput input, DecalEditor document)
    {
        if (materialNote is { } activeNote)
        {
            var scroll = MaterialNoteScroll(lib, activeNote.Description);
            if (InputScroll("Asset note", scroll, point, input, noteScroll, out noteScroll, wheel: 2)) return true;
            if (lib.Note.Contains(point))
            {
                if (input.LeftPressed && NoteClose(lib).Contains(point)) materialNote = null;
                return true;
            }
        }
        if (!input.LeftPressed) return false;
        for (int i = 0; i < 3; i++)
        {
            if (!PresentationButton(lib, i).Contains(point)) continue;
            if (preferences == null || Presentation == (MaterialPresentation)i) return true;
            int first = MaterialScrollRow(document) * lib.Columns;
            priorMaterialLayout = (lib.CardWidth, lib.CardHeight, lib.Columns, first);
            materialLayoutMotion = default;
            materialLayoutProgress = 0;
            (preferences.MaterialPresentations ??= [])[LibraryCategory] = i;
            SetMaterialScrollRow(document, first / LibraryBounds(layout).Columns);
            persistPreferences?.Invoke();
            return true;
        }
        foreach (var note in materialInfoHits)
        {
            if (!note.Area.Contains(point)) continue;
            document.AcceptText();
            materialNote = materialNote?.Label == note.Label ? null : (note.Label, note.Description);
            noteScroll = 0;
            return true;
        }
        return false;
    }

    private static Rectangle NoteClose(LibraryLayout lib) => new(lib.Note.Right - 22, lib.Note.Y + 2, 19, 16);

    private void DrawMaterialPresentation(LibraryLayout lib)
    {
        IconButton(PresentationButton(lib, 0), EditorIcon.Grid, L("Thumbnail grid"), Presentation == MaterialPresentation.Grid);
        IconButton(PresentationButton(lib, 1), EditorIcon.Rectangle, L("Compact cards"), Presentation == MaterialPresentation.Cards);
        IconButton(PresentationButton(lib, 2), EditorIcon.List, L("Text list"), Presentation == MaterialPresentation.List);
        if (materialNote is not { } note || lib.Note.Height < 5) return;
        UiSurface(lib.Note);
        Text(Trim(note.Label, lib.Note.Width - 28, EditorTheme.Small), lib.Note.X + 5, lib.Note.Y + 4, Accent, EditorTheme.Small);
        if (lib.Note.Height < 22) return;
        WindowClose(NoteClose(lib), L("Close asset information"));
        var scroll = MaterialNoteScroll(lib, note.Description);
        ClipUi(scroll.Content, () =>
        {
            for (int i = 0; i < scroll.Visible && i + scroll.First < noteLines.Length; i++)
                Text(noteLines[i + scroll.First], scroll.Area.X, scroll.Area.Y + i * scroll.Stride - scroll.Remainder, EditorTheme.Text, EditorTheme.Body);
        });
        DrawScroll("Asset note", scroll);
    }

    private ScrollView MaterialNoteScroll(LibraryLayout lib, string text)
    {
        const int stride = 12;
        int width = lib.Note.Width - 13;
        if (cachedNote != (text, width))
        {
            cachedNote = (text, width);
            noteLines = WrapTooltip(text, width - ScrollGutter, maxLines: 512);
        }
        return RowScroll("Asset note", new(lib.Note.X + 5, lib.Note.Y + 20, width, stride),
            stride, Math.Max(0, (lib.Note.Height - 22) / stride), noteLines.Length, noteScroll);
    }

    private void MaterialCard(LibraryLayout lib, Rectangle rect, string label, string identity, string? source,
        string? description, MTexture? image, EditorIcon fallback, bool active, bool preview = true)
    {
        if (rect.IsEmpty) return;
        HoverControl(rect);
        bool over = PointOver(rect);
        Color color = ControlColor(rect, "material", active ? EditorTheme.Selected :
            over ? EditorTheme.Hover : EditorTheme.Card, .12f, $"{LibraryKind}/{PresentedPage}/{identity}");
        EditorTheme.Surface(rect, color);
        bool grid = lib.Presentation == MaterialPresentation.Grid;
        bool list = lib.Presentation == MaterialPresentation.List;
        Rectangle thumbnail = grid ? new(rect.X + 3, rect.Y + 3, rect.Width - 6, rect.Height - 17) :
            new(rect.X + 3, rect.Y + 2, list ? rect.Height - 5 : Math.Min(48, rect.Height - 5), rect.Height - 4);
        if (image != null && preview && thumbnail.Width > 0 && thumbnail.Height > 0) DrawThumbnail(image, thumbnail);
        else if (thumbnail.Width > 0 && thumbnail.Height > 0)
            EditorIcons.DrawAt(fallback, thumbnail.Center.ToVector2(), Muted, size: list ? 9 : 12);
        Rectangle info = new(rect.Right - 28, rect.Y + 1, 12, 13);
        float x = grid ? rect.X + 3 : thumbnail.Right + 4;
        float width = rect.Right - x - (grid ? 4 : description == null ? 16 : 30);
        if (width > 5)
        {
            float y = grid ? rect.Bottom - 12 : rect.Y + (list ? 3 : 4);
            Color ink = active ? Accent : EditorTheme.Text;
            if (lib.Presentation == MaterialPresentation.Cards && !string.IsNullOrEmpty(source) && Fit(label, width, .14f) == label.Length)
            {
                Text(label, x, y, ink, .14f);
                Text(Trim(source, width, .12f), x, y + 11, Muted, .12f);
            }
            else Text(Trim(label, width, .14f), x, y, ink, .14f);
            if (over && (!string.IsNullOrWhiteSpace(source) || label != identity || Fit(label, width, .14f) < label.Length))
                TooltipAt(rect, string.Join(" · ", new[] { label, label == identity ? null : identity, source }.Where(value => !string.IsNullOrWhiteSpace(value))));
        }
        if (active && EditorTheme.IsCanvas) Draw.Rect(rect.X + 3, rect.Bottom - 1, Math.Min(9, rect.Width - 3), 1, Accent);
        if (!string.IsNullOrWhiteSpace(description))
        {
            materialInfoHits.Add(new(info, label, description));
            IconButton(info, EditorIcon.Info, description);
        }
    }
}
