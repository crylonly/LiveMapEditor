using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Monocle;

namespace Celeste.Mod.LiveMapEditor;

internal sealed partial class EditorOverlay
{
    private static readonly ColorDrag[] PaletteControls = [ColorDrag.SaturationValue, ColorDrag.Hue, ColorDrag.Alpha];
    private Texture2D? svTexture;
    private Vector3 svHue;
    private Color[] svPixels = [];
    public bool LibraryOpen { get; private set; }
    private IEditorPalette Palette(DecalEditor decals) => styles.PaletteOpen ? styles : decals;
    public bool PopupOpen(DecalEditor decals) =>
        LibraryOpen || decals.PaletteOpen || styles.PaletteOpen || choices != null || multiline != null ||
        ContextOpen || Environment.Open || layerPanel || Recovery?.Open == true || gizmoField != null ||
        settingsOpen || toolbarOverflow.Length != 0 || SavePopupOpen;

    public void ClosePopups(DecalEditor decals)
    {
        CloseContext(decals);
        CloseSavePopup(decals);
        EndSettings();
        toolbarOverflow = [];
        Recovery?.Close();
        gizmoField = null;
        gizmoAdvanced = false;
        Environment.Close();
        layerPanel = false;
        if (LibraryOpen)
            CloseLibrary(decals);
        decals.ClosePalette();
        styles.ClosePalette();
        CloseStyleControls();
    }

    public void DisposePopups()
    {
        scrollRasterizer?.Dispose();
        scrollRasterizer = null;
        hoverTexture?.Dispose();
        hoverTexture = null;
        foreach (var layer in windowLayers.Values.Concat(TransientSurfaces)) layer.Dispose();
        windowLayers.Clear();
        svTexture?.Dispose();
        svTexture = null;
    }

    public void InputPopup(EditorLayout layout, Vector2 pixel, EditorInput input, DecalEditor decals)
    {
        pixel = WindowInput(layout, ActiveWindow(decals), pixel);
        if (SavePopupOpen) { InputSavePopup(layout, pixel, input, decals); return; }
        if (settingsOpen) { InputSettings(layout, pixel, input, decals); return; }
        if (toolbarOverflow.Length != 0) { InputOverflow(layout, pixel, input); return; }
        if (Recovery?.Open == true) { InputRecovery(layout, pixel, input, decals); return; }
        if (gizmoField != null) { InputGizmoMenu(layout, pixel, input, decals); return; }
        if (InputContext(layout, pixel, input, decals)) return;
        if (Environment.Open) { InputEnvironment(layout, pixel, input, decals); return; }
        if (layerPanel) { InputLayers(layout.Frame.Width / layout.UiScale, Local(layout, layout.Frame, pixel), input, decals); return; }
        if (LibraryOpen)
        {
            InputLibrary(layout, pixel, input, decals);
            return;
        }

        if (choices != null || multiline != null)
        {
            InputStylePopup(layout, pixel, input, decals);
            return;
        }
        IEditorPalette palette = Palette(decals);
        Point p = Local(layout, layout.Frame, pixel);
        Rectangle frame = ActivePaletteFrame(layout, decals);
        Rectangle board = SvBoard(layout, frame);
        if (palette.Picking != ColorDrag.None)
        {
            if (input.Pressed(Keys.Escape) || input.RightPressed)
            {
                palette.CancelColorDrag();
                return;
            }
            if (input.LeftHeld)
                SampleColor(frame, board, p, pixel, palette);
            else
            {
                palette.EndColorDrag();
                if (!ReferenceEquals(palette, decals)) RememberColor(palette.Swatch);
            }
        }
        if (input.Pressed(Keys.Escape) || input.RightPressed)
        {
            if (input.Pressed(Keys.Escape) && decals.Typing)
            {
                decals.CancelText();
                return;
            }
            palette.ClosePalette();
            radialWorld = null;
            return;
        }
        if (decals.Typing)
            decals.UpdateText(input);
        else if (palette.Picking == ColorDrag.None && (input.Held(Keys.LeftControl) || input.Held(Keys.RightControl)))
        {
            if (input.Pressed(Keys.Z))
            {
                Color before = palette.Swatch;
                decals.Undo();
                palette.RefreshPalette(before);
            }
            if (input.Pressed(Keys.Y))
            {
                Color before = palette.Swatch;
                decals.Redo();
                palette.RefreshPalette(before);
            }
        }
        if (!input.LeftPressed)
            return;
        if (PaletteScenePick(frame).Contains(p))
        {
            decals.AcceptText();
            context = DecalContext.PickColor;
        }
        else if (PaletteClose(frame).Contains(p) || !frame.Contains(p))
        {
            palette.ClosePalette();
            radialWorld = null;
        }
        else if (PaletteField(frame, 0).Contains(p))
            palette.Focus("Color");
        else if (PaletteField(frame, 1).Contains(p))
            palette.Focus("RGB");
        else if (palette.SupportsAlpha && PaletteField(frame, 2).Contains(p))
            palette.Focus("Alpha");
        else if (ClickRecentColor(frame, p, decals, palette))
            return;
        else
        {
            decals.AcceptText();
            foreach (ColorDrag control in PaletteControls)
            {
                if (control == ColorDrag.Alpha && !palette.SupportsAlpha) continue;
                bool hit = control switch
                {
                    ColorDrag.SaturationValue => WheelTriangle(board, pixel, out _),
                    ColorDrag.Hue => WheelRing(board, pixel),
                    _ => PaletteControl(frame, control).Contains(p)
                };
                if (!hit)
                    continue;
                palette.StartColorDrag(control);
                SampleColor(frame, board, p, pixel, palette);
                break;
            }
        }
    }

    private static void SampleColor(Rectangle frame, Rectangle board, Point local, Vector2 pixel, IEditorPalette decals)
    {
        if (decals.Picking == ColorDrag.SaturationValue)
        {
            WheelTriangle(board, pixel, out Vector2 sample);
            decals.PickColor(sample);
            return;
        }
        float value = decals.Picking == ColorDrag.Hue ? WheelHue(WheelPoint(board, pixel))
            : 1 - Fraction(local.Y - PaletteControl(frame, ColorDrag.Alpha).Y, PaletteControl(frame, ColorDrag.Alpha).Height);
        decals.PickColor(new Vector2(value, 0));
    }

    // The same physical pixel indices define the texture and the input range.
    // Snap each edge to the first back-buffer pixel whose center reaches it.
    private static Rectangle SvBoard(EditorLayout layout, Rectangle frame)
    {
        Rectangle logical = PaletteControl(frame, ColorDrag.SaturationValue);
        int Edge(int value) => (int)MathF.Ceiling(value * layout.UiScale - 0.5f);
        int x = Edge(logical.X), y = Edge(logical.Y);
        return new Rectangle(layout.Frame.X + x, layout.Frame.Y + y,
            Edge(logical.Right) - x, Edge(logical.Bottom) - y);
    }

    private static float Fraction(float index, int length) => index / Math.Max(1, length - 1);

    private void RenderPopup(GraphicsDevice graphics, EditorLayout layout, DecalEditor decals)
    {
        foreach (var kind in windowLayers.Keys)
            if (kind != windowMotion && kind != WindowMotion.Variables)
                DrawWindow(graphics, layout, kind, false, Rectangle.Empty, null);
        if (wheelReveal > 0)
            PanelAt(graphics, layout, layout.Frame, _ => DrawRadial(decals));
        if (windowMotion == WindowMotion.None)
        {
            if (ContextOpen && context != DecalContext.Radial)
                PanelAt(graphics, layout, layout.Frame, _ => DrawContext(layout, decals));
            return;
        }
        DrawWindow(graphics, layout, windowMotion, true, WindowBounds(layout, decals, windowMotion), () =>
        {
            if (windowMotion == WindowMotion.Library)
            {
                RenderLibrary(graphics, layout, decals);
                return;
            }
            PanelAt(graphics, layout, layout.Frame, width =>
            {
                switch (windowMotion)
                {
                    case WindowMotion.Settings: DrawSettings(layout, decals); break;
                    case WindowMotion.Overflow: DrawOverflow(width); break;
                    case WindowMotion.Recovery: DrawRecovery(layout); break;
                    case WindowMotion.Save: DrawSavePopup(layout, decals); break;
                    case WindowMotion.Gizmo: DrawGizmoMenu(layout, decals); break;
                    case WindowMotion.Overlap: DrawContext(layout, decals); break;
                    case WindowMotion.Environment: DrawEnvironment(layout, decals); break;
                    case WindowMotion.Layers: DrawLayerPanel(width, decals); break;
                    case WindowMotion.Inspector: RenderStylePopup(layout, decals); break;
                    case WindowMotion.Palette: RenderPalette(ActivePaletteFrame(layout, decals), Palette(decals)); break;
                }
            });
            if (windowMotion == WindowMotion.Palette)
                RenderSvBoard(graphics, layout, SvBoard(layout, ActivePaletteFrame(layout, decals)), Palette(decals));
        });
    }

    private static Rectangle PaletteFrame(EditorLayout layout) =>
        new(Math.Max(6, (int)(layout.Frame.Width / layout.UiScale) - 175), 42, 166, 191);

    private Rectangle ActivePaletteFrame(EditorLayout layout, DecalEditor decals)
    {
        Rectangle frame = PaletteFrame(layout);
        Vector2? anchor = radialWorld ?? (decals.TransformBounds() is { } transform ? transform.Center : null);
        if (anchor is { } world && displayedToolView is { } view)
        {
            Point logical = Local(layout, layout.Frame, Vector2.Transform(world, view.WorldToScreen));
            int width = (int)(layout.Frame.Width / layout.UiScale);
            frame.X = logical.X < width / 2 ? Math.Min(frame.X, logical.X + 46) : Math.Max(6, logical.X - frame.Width - 30);
            frame.Y = Math.Clamp(logical.Y - 90, 34, Math.Max(34, (int)(layout.Frame.Height / layout.UiScale) - frame.Height - 25));
        }
        return frame;
    }

    private static Rectangle RecentColorBox(Rectangle frame, int i) => new(frame.X + 8 + i * 15, frame.Y + 169, 13, 14);

    public void RememberColor(Color value)
    {
        if (preferences == null) return;
        var list = preferences.RecentDecalColors ??= [];
        string hex = $"{value.R:X2}{value.G:X2}{value.B:X2}{value.A:X2}";
        if (list.FirstOrDefault() == hex) return;
        list.Remove(hex);
        list.Insert(0, hex);
        if (list.Count > 10) list.RemoveRange(10, list.Count - 10);
        persistPreferences?.Invoke();
    }

    private bool ClickRecentColor(Rectangle frame, Point point, DecalEditor editor, IEditorPalette palette)
    {
        if (preferences?.RecentDecalColors is not { } colors) return false;
        for (int i = 0; i < Math.Min(10, colors.Count); i++)
            if (RecentColorBox(frame, i).Contains(point))
            {
                if (ReferenceEquals(palette, editor)) editor.ApplyRecentColor(Calc.HexToColorWithAlpha(colors[i]));
                else
                {
                    palette.Focus("Color");
                    editor.ReplaceTextValue(palette.SupportsAlpha ? colors[i] : colors[i][..6]);
                    RememberColor(palette.Swatch);
                }
                return true;
            }
        return false;
    }

    private static Rectangle PaletteClose(Rectangle p) => new(p.Right - 22, p.Y + 5, 16, 16);
    private static Rectangle PaletteScenePick(Rectangle p) => new(p.Right - 43, p.Y + 5, 18, 16);
    private static Rectangle PaletteField(Rectangle p, int index) => index switch
    {
        0 => new(p.X + 8, p.Y + 145, 64, 17),
        1 => new(p.X + 75, p.Y + 145, 55, 17),
        _ => new(p.X + 132, p.Y + 145, 28, 17)
    };

    private static Rectangle PaletteControl(Rectangle p, ColorDrag control) => control == ColorDrag.Alpha
        ? new(p.X + 133, p.Y + 27, 15, 107) : new(p.X + 8, p.Y + 25, 110, 110);

    private void RenderPalette(Rectangle frame, IEditorPalette palette)
    {
        UiSurface(frame);
        Text(Trim(palette.PaletteTitle, 101, EditorTheme.Group), frame.X + 8, frame.Y + 9, Accent, EditorTheme.Group);
        WindowClose(PaletteClose(frame), L("Close color picker · Esc"));
        IconButton(PaletteScenePick(frame), EditorIcon.Pick, L("Sample color from the rendered scene"));
        Color swatch = palette.Swatch;
        DrawSwatch(new Rectangle(frame.Right - 48, frame.Y + 123, 12, 12), swatch);
        if (palette.SupportsAlpha)
        {
            Rectangle alpha = PaletteControl(frame, ColorDrag.Alpha);
            Checker(alpha);
            Color opaque = new(swatch.R, swatch.G, swatch.B);
            for (int y = 0; y < alpha.Height; y++)
                Draw.Rect(alpha.X, alpha.Y + y, alpha.Width, 1, opaque * (1 - Fraction(y, alpha.Height)));
            int marker = alpha.Bottom - 1 - (int)MathF.Round(swatch.A / 255f * (alpha.Height - 1));
            Draw.Rect(alpha.X - 2, marker - 1, alpha.Width + 4, 3, Color.Black);
            Draw.Rect(alpha.X - 2, marker, alpha.Width + 4, 1, Color.White);
        }
        PaletteNumber(PaletteField(frame, 0), "Color", palette);
        PaletteNumber(PaletteField(frame, 1), "RGB", palette);
        if (palette.SupportsAlpha) PaletteNumber(PaletteField(frame, 2), "Alpha", palette);
        if (preferences?.RecentDecalColors is { Count: > 0 } colors)
        {
            for (int i = 0; i < Math.Min(10, colors.Count); i++)
            {
                Rectangle box = RecentColorBox(frame, i);
                HoverControl(box);
                DrawSwatch(box, Calc.HexToColorWithAlpha(colors[i]));
            }
        }
    }

    private void PaletteNumber(Rectangle box, string field, IEditorPalette palette)
    {
        bool editing = palette.EditingField(field);
        string value = editing ? palette.FieldCaption(field) : palette.Field(field);
        if (!editing && field == "Alpha" && value != "Mixed") value += "%";
        if (!editing && value == "Mixed") value = L("Mixed");
        FieldBox(box, "", editing);
        float measured = UiTypography.Measure(value).X;
        float font = Math.Max(.11f, Math.Min(EditorTheme.Body, (box.Width - 7) / Math.Max(1, measured)));
        Text(Trim(value, box.Width - 6, font), box.X + 3, box.Y + 4, editing ? Accent : EditorTheme.Text, font);
    }

    private static void Checker(Rectangle rect)
    {
        Draw.Rect(rect, new Color(92, 102, 111));
        for (int y = 0; y < rect.Height; y += 4)
            for (int x = (y / 4 % 2) * 4; x < rect.Width; x += 8)
                Draw.Rect(rect.X + x, rect.Y + y, Math.Min(4, rect.Width - x), Math.Min(4, rect.Height - y),
                    new Color(158, 170, 177));
    }

    private static void DrawSwatch(Rectangle rect, Color color)
    {
        Checker(rect);
        Draw.Rect(rect, new Color(color.R, color.G, color.B) * (color.A / 255f));
        Draw.HollowRect(rect, Muted);
    }
}
