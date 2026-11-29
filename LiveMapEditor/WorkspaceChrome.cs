using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Monocle;

namespace Celeste.Mod.LiveMapEditor;

internal sealed partial class EditorOverlay
{
    private readonly record struct TooltipHint(string Description, string? WithShortcut = null)
    {
        public string Caption => WithShortcut ?? Description;
        public static implicit operator TooltipHint(string description) => new(description);
    }

    private readonly record struct Command(EditorIcon Icon, TooltipHint Hint, Action Run, bool Active = false, bool Enabled = true);
    private (Rectangle Anchor, TooltipHint Hint)? tooltip;
    private EditorInput? chromeInput;
    private (Rectangle Anchor, TooltipHint Hint)? tooltipTarget, visibleTooltip;
    private double tooltipSince;
    private readonly record struct ToolbarVisual(EditorIcon Icon, bool Active, bool Enabled);
    private readonly List<ToolbarVisual> toolbarVisuals = [];
    private int toolbarCategory = -1;
    private float toolbarAlpha = 1;
    private UiTrack noticeMotion;
    private string previousNotice = "";
    private const int CommonToolCount = 6;
    private bool CategoryToolsActive(int category) => category == toolbarCategory && toolbarAlpha > .15f;

    private const int ToolbarButtonSize = 22, ToolbarPitch = ToolbarButtonSize + 2;

    private static Rectangle ToolbarButton(int x) =>
        new(x, (EditorTheme.Toolbar - ToolbarButtonSize) / 2, ToolbarButtonSize, ToolbarButtonSize);

    private static Rectangle ChromeButton(int slot) =>
        ToolbarButton(5 + ToolbarPitch * slot + (slot >= 3 ? 6 : 0) + (slot >= 6 ? 6 : 0));

    private static Rectangle RightToolbarButton(float width, int slot) =>
        ToolbarButton((int)width - 4 - ToolbarButtonSize - ToolbarPitch * slot -
            (slot >= 1 ? 6 : 0) - (slot >= 5 ? 6 : 0) - (slot >= 9 ? 6 : 0));

    private static Rectangle MoreButton(float width) => RightToolbarButton(width, 9);
    private static int VisibleToolbarSlots(float width)
    {
        int count = 0;
        while (ChromeButton(count).Right + 5 <= MoreButton(width).X) count++;
        return count;
    }
    private Command[] toolbarOverflow = [];

    private void OpenToolbarOverflow(DecalEditor editor, Command[] commands)
    {
        editor.AcceptText();
        ClosePopups(editor);
        toolbarOverflow = commands;
    }

    private Rectangle OverflowFrame(float width) =>
        new(MoreButton(width).X - 136, EditorTheme.Toolbar + 4, 158, toolbarOverflow.Length * 20 + 8);
    private static Rectangle OverflowRow(Rectangle box, int index) => new(box.X + 4, box.Y + 4 + index * 20, box.Width - 8, 19);

    private void DrawOverflow(float width)
    {
        Rectangle box = OverflowFrame(width);
        UiSurface(box);
        for (int i = 0; i < toolbarOverflow.Length; i++)
        {
            Command command = toolbarOverflow[i];
            Rectangle row = OverflowRow(box, i);
            Button(row, command.Hint.Caption, command.Active, command.Enabled, alignment: UiTextAlignment.Left,
                leadingIcon: command.Icon, font: EditorTheme.Small, hint: command.Hint);
        }
    }

    private void InputOverflow(EditorLayout layout, Vector2 pixel, EditorInput input)
    {
        if (input.RightPressed || input.Pressed(Keys.Escape)) { toolbarOverflow = []; return; }
        if (!input.LeftPressed) return;
        Rectangle box = OverflowFrame(layout.Frame.Width / layout.UiScale);
        Point point = Local(layout, layout.Frame, pixel);
        var commands = toolbarOverflow;
        toolbarOverflow = [];
        for (int i = 0; i < commands.Length; i++)
            if (OverflowRow(box, i).Contains(point) && commands[i].Enabled) { commands[i].Run(); return; }
    }
    private static Rectangle FooterButton(int slot) => new(19 + 21 * slot + 14 * (slot / 2), 1, 19, EditorTheme.Footer - 2);
    private static Rectangle FitButton(float width) => RightToolbarButton(width, 4);
    private static Rectangle WorkspaceModeButton(float width) => RightToolbarButton(width, 3);

    private IEnumerable<Command> Commands(MapInspection map, DecalEditor editor, bool grid)
    {
        yield return new(EditorIcon.Save, SaveHint("Save map", false), () => saveView = SaveView.Menu,
            editor.Document?.Dirty == true, Enabled: editor.Document != null);
        yield return new(EditorIcon.Undo, L("Undo · Ctrl+Z"), () => { FinishEdits(); editor.Undo(); }, Enabled: editor.Document?.CanUndo == true);
        yield return new(EditorIcon.Redo, L("Redo · Ctrl+Y"), () => { FinishEdits(); editor.Redo(); }, Enabled: editor.Document?.CanRedo == true);
        yield return new(EditorIcon.Grid, L("Grid · G"), () => { }, grid);
        yield return new(EditorIcon.Library, L("Browse current category"), () => OpenLibrary(editor, tiles.Active,
            map.Category == MapInspection.Stylegrounds, map.IsObject, form: LibraryForm.Floating));
        yield return new(EditorIcon.Decal, L("Quick shelf · Favorites and Recent"), ToggleShelf, preferences?.ShelfOpen == true);
        if (map.IsDecal)
        {
            yield return new(EditorIcon.Select, L("Select decals"), () => editor.SetTool(DecalTool.Select), editor.Tool == DecalTool.Select && !editor.Placing);
            yield return new(EditorIcon.Delete, L("Delete tool · Delete removes selection"), () => editor.SetTool(DecalTool.Delete), editor.Tool == DecalTool.Delete);
            yield return new(EditorIcon.Grid, L("Toggle 8-pixel snap"), () => editor.Snap = !editor.Snap, editor.Snap);
            if (editor.HasInspectorDecal)
            {
                yield return new(EditorIcon.FlipX, L("Flip horizontally"), () => editor.Flip(true));
                yield return new(EditorIcon.FlipY, L("Flip vertically"), () => editor.Flip(false));
                yield return new(EditorIcon.Rotate, L("Rotate 90° clockwise"), () => editor.Rotate(90));
                if (!editor.Placing)
                {
                    yield return new(EditorIcon.Copy, L("Copy selection · Ctrl+C"), editor.CopySelection);
                    yield return new(EditorIcon.Replace, L("Replace selected decal textures"), () => OpenReplacement(editor));
                }
                else yield return new(EditorIcon.Reset, L("Reset placement attributes"), editor.ResetPlacement);
            }
            yield return new(EditorIcon.Pick, L("Pick decal and attributes"), () => context = DecalContext.PickDecal);
        }
        else if (map.IsObject)
        {
            yield return new(EditorIcon.Select, L("Select objects"), objects.SelectTool, objects.Asset == null);
            yield return new(EditorIcon.Grid, L("Toggle 8-pixel snap"), () => objects.Snap = !objects.Snap, objects.Snap);
            yield return new(EditorIcon.Reset, L("Reload current room"), objects.ResetRoom);
            if (objects.Selected != null)
                yield return new(EditorIcon.Delete, L("Delete selection · Delete"), objects.Delete);
        }
        else if (map.Category == MapInspection.Stylegrounds)
        {
            if (styles.Selected != null)
            {
                yield return new(EditorIcon.Copy, L("Duplicate styleground"), styles.Duplicate);
                yield return new(EditorIcon.Delete, L("Delete styleground · Delete"), styles.Delete);
                yield return new(EditorIcon.Up, L("Move earlier"), () => styles.Move(-1));
                yield return new(EditorIcon.Down, L("Move later"), () => styles.Move(1));
                yield return new(EditorIcon.Replace, L("Move to other layer"), styles.MoveLayer);
                yield return new(EditorIcon.Visible, L("Toggle styleground visibility"), styles.Hide,
                    styles.Selected is { } key && !editor.Styles.IsHidden(key));
            }
        }
        else
        {
            EditorIcon[] tools = [EditorIcon.Brush, EditorIcon.Erase, EditorIcon.Rectangle,
                EditorIcon.Fill, EditorIcon.Pick, EditorIcon.Select];
            for (int i = 0; i < tools.Length; i++)
            {
                TileTool tool = (TileTool)i;
                yield return new(tools[i], L(TileToolLabels[i]), () => tiles.SetTool(tool), tool == tiles.Tool);
            }
        }
    }

    private void FinishEdits()
    {
        tiles.Finish();
        styles.FinalizeEdit();
        objects.Finish();
    }

    private static IEnumerable<Command> Layers(DecalEditor editor, TileEditor tiles, StyleEditor styles, MapInspection map)
    {
        if (map.Category != MapInspection.Stylegrounds) yield break;
        foreach (StyleLayer layer in Enum.GetValues<StyleLayer>())
            yield return new(layer == StyleLayer.Background ? EditorIcon.Down : EditorIcon.Up,
                F($"Browse {L(layer.ToString())} stylegrounds"),
                () => styles.SetLayer(layer), styles.Layer == layer);
    }

    private void IconButton(Rectangle rect, EditorIcon icon, TooltipHint hint, bool active = false, bool enabled = true,
        float size = EditorTheme.IconSize, Color? idleColor = null, string? identity = null, Color? activeColor = null)
    {
        bool over = PointOver(rect);
        if (enabled) HoverControl(rect);
        if (over && hint.Description.Length != 0) TooltipAt(rect, hint);
        float scale = DrawControlSurface(rect, active, enabled, identity: identity ?? icon.ToString(), followsBinding: identity != null);
        var tint = ControlColor(rect, "icon-tint", !enabled ? EditorTheme.Disabled : active ? activeColor ?? Accent :
            over ? Color.White : idleColor ?? EditorTheme.Text, .10f, identity ?? hint.Caption, identity != null);
        EditorIcons.DrawAt(icon, new(rect.X + rect.Width * .5f, rect.Y + rect.Height * .5f),
            tint * chromeOpacity, size: size * scale);
    }

    private float chromeOpacity = 1;

    private void WindowClose(Rectangle box, string? hint = null) => IconButton(box, EditorIcon.Close, hint ?? L("Close"));

    private bool PointOver(Rectangle rect) => collectHover && EditorLayout.Contains(hoverClip, hoverMouse)
        && EditorLayout.Contains(rect, (hoverMouse - hoverPanel.Location.ToVector2()) / hoverScale);

    private void TooltipAt(Rectangle rect, TooltipHint hint) =>
        tooltip = (PhysicalBounds(new EditorLayout { Frame = hoverPanel, UiScale = hoverScale }, rect), hint);

    private void DrawTooltip(GraphicsDevice graphics, EditorLayout layout)
    {
        if (tooltip != tooltipTarget)
        {
            tooltipTarget = tooltip;
            tooltipSince = motionClock;
        }
        bool ready = tooltipTarget.HasValue && motionClock - tooltipSince >= .28;
        if (ready) visibleTooltip = tooltipTarget;
        float opacity = Step(ref tooltipMotion, ready ? 1 : 0, ready ? .12f : .08f, initial: 0);
        if (visibleTooltip is not { } hint || layout.UiScale <= 0 || opacity <= 0) return;
        PanelAt(graphics, layout, layout.Frame, width =>
        {
            const int row = 13;
            float limit = Math.Min(width - 22, 210);
            if (limit <= 10) return;
            string[] lines = WrapTooltip(TooltipText(hint.Hint), limit);
            int boxWidth = (int)MathF.Ceiling(lines.Max(value => UiTypography.Measure(value).X * EditorTheme.Body)) + 12;
            int height = lines.Length * row + 6;
            float center = (hint.Anchor.X + hint.Anchor.Width * .5f - layout.Frame.X) / layout.UiScale;
            int top = (int)MathF.Floor((hint.Anchor.Top - layout.Frame.Y) / layout.UiScale);
            int bottom = (int)MathF.Ceiling((hint.Anchor.Bottom - layout.Frame.Y) / layout.UiScale);
            int frameHeight = (int)(layout.Frame.Height / layout.UiScale);
            int x = Math.Clamp((int)MathF.Round(center - boxWidth * .5f), 2, Math.Max(2, (int)width - boxWidth - 2));
            int y = bottom + height + 7 > frameHeight ? top - height - 3 : bottom + 3;
            y = Math.Clamp(y + (int)MathF.Round(4 * (1 - opacity)), 2, Math.Max(2, frameHeight - height - 2));
            var box = new Rectangle(x, y, boxWidth, height);
            EditorTheme.Surface(box, EditorTheme.Border * opacity);
            EditorTheme.Surface(new(x + 1, y + 1, boxWidth - 2, height - 2), EditorTheme.Canvas * opacity);
            if (lines.Length == 1)
            {
                Vector2 origin = UiTypography.AlignedOrigin(lines[0], box, EditorTheme.Body, UiTextAlignment.Center);
                Text(lines[0], origin.X, origin.Y, EditorTheme.Text * opacity, EditorTheme.Body);
            }
            else
            {
                for (int i = 0; i < lines.Length; i++)
                    Text(lines[i], x + 6, y + 3 + i * row, EditorTheme.Text * opacity, EditorTheme.Body);
            }
        });
    }

    private string TooltipText(TooltipHint hint) =>
        preferences?.ShowShortcutHints == false ? hint.Description : hint.Caption;

    private static string[] WrapTooltip(string message, float width, int maxLines = 5, float font = EditorTheme.Body)
    {
        List<string> lines = [];
        foreach (string line in message.Replace("\r", "").Split('\n'))
        {
            string rest = line.Trim();
            while (rest.Length > 0 && lines.Count < maxLines)
            {
                int take = Math.Max(1, Fit(rest, width, font));
                if (take < rest.Length && rest.LastIndexOf(' ', take - 1) is int space && space > 0) take = space;
                lines.Add(rest[..take].TrimEnd());
                rest = rest[take..].TrimStart();
            }
            if (rest.Length > 0) { lines[^1] = Trim(lines[^1] + "…", width, font); break; }
        }
        return lines.Count > 0 ? lines.ToArray() : [""];
    }

    private static string Binding(ButtonBinding binding) => string.Join(" / ", binding.Keys.Select(key => key.ToString())
        .Concat(binding.Buttons.Select(button => button.ToString())).Concat(binding.MouseButtons.Select(button => button.ToString())));

    private void DrawChrome(float width, EditorLayout layout, MapInspection map, DecalEditor editor, bool grid,
        string exitLabel, LiveMapEditorSettings settings)
    {
        UiSurface(new(0, 0, (int)MathF.Ceiling(width), EditorTheme.Toolbar), dock: true, opacity: layout.Overlay ? EditorTheme.OverlayOpacity : 1);
        int slot = 0;
        if (toolbarCategory < 0) toolbarCategory = map.Category;
        toolbarAlpha = Step(ref toolbarMotion, toolbarCategory == map.Category ? 1 : 0, .10f, UiEase.Out, 1);
        if (toolbarAlpha <= 0 && toolbarCategory != map.Category)
        {
            toolbarCategory = map.Category;
            toolbarVisuals.Clear();
            toolbarAlpha = Step(ref toolbarMotion, 1, .10f);
        }

        bool current = toolbarCategory == map.Category;
        if (current) toolbarVisuals.Clear();
        bool hover = collectHover;
        int slots = VisibleToolbarSlots(width);
        bool overflow = false;
        foreach (var command in Commands(map, editor, grid))
        {
            if (slot >= CommonToolCount)
            {
                if (current) toolbarVisuals.Add(new(command.Icon, command.Active, command.Enabled));
                if (!CategoryToolsActive(map.Category)) continue;
                chromeOpacity = toolbarAlpha;
            }
            Rectangle box = ChromeButton(slot++);
            if (slot > slots) { overflow = true; continue; }
            IconButton(box, command.Icon, command.Hint, command.Active && command.Icon != EditorIcon.Save, command.Enabled);
            if (command.Icon == EditorIcon.Save && command.Active) Draw.Rect(box.Right - 5, box.Y + 3, 4, 4, EditorTheme.Warning);
            if (command.Icon == EditorIcon.Rotate) Text("90°", box.Right - 10, box.Bottom - 9, EditorTheme.Text * chromeOpacity, .10f);
        }
        if (!CategoryToolsActive(map.Category))
        {
            collectHover = false;
            chromeOpacity = toolbarAlpha;
            foreach (var tool in toolbarVisuals)
                if (slot < slots) IconButton(ChromeButton(slot++), tool.Icon, "", tool.Active, tool.Enabled);
        }
        collectHover = hover;
        chromeOpacity = 1;
        int captionX = ChromeButton(Math.Min(slot, slots)).X + 3;
        int captionWidth = MoreButton(width).X - captionX - 2;
        if (captionWidth >= 45)
            Text(Trim(L(MapInspection.Categories[toolbarCategory]), captionWidth, EditorTheme.Body),
                captionX, 10, Muted * toolbarAlpha, EditorTheme.Body);
        if (overflow) IconButton(MoreButton(width), EditorIcon.More, L("More category tools"));
        IconButton(SettingsButton(width), EditorIcon.Settings, L("Settings"), settingsOpen);
        IconButton(RuntimeButton(width), EditorIcon.Variables, L("Runtime variables"), RuntimeOpen);
        IconButton(EnvironmentButton(width), EditorIcon.Lighting, L("Environment"), Environment.Open);
        IconButton(LayerPanelButton(width), EditorIcon.Style, L("Hide or solo editor layers"), layerPanel);
        IconButton(FitButton(width), settings.FitWorkspace ? EditorIcon.Rectangle : EditorIcon.Grid,
            settings.FitWorkspace ? L("Fit · show complete scene (click for Crop)") : L("Crop · fixed pixel scale (click for Fit)"),
            settings.FitWorkspace && !layout.Overlay, !layout.Overlay);
        IconButton(WorkspaceModeButton(width), EditorIcon.Overlay,
            layout.Overlay ? L("Switch to docked workspace") : L("Switch to overlay workspace"), layout.Overlay);
        string hideShortcut = Binding(settings.TogglePanels);
        IconButton(WorkspacePanelButton(width, WorkspaceSide.Left), EditorIcon.Left,
            new(L("Resources"), hideShortcut.Length == 0 ? null : L("Resources · hide all: ") + hideShortcut), !layout.Left.IsEmpty);
        IconButton(WorkspacePanelButton(width, WorkspaceSide.Right), EditorIcon.Right,
            new(L("Inspector"), hideShortcut.Length == 0 ? null : L("Inspector · hide all: ") + hideShortcut), !layout.Right.IsEmpty);
        IconButton(ExitButton(width), EditorIcon.Close,
            new(L("Exit editor"), exitLabel.Length == 0 ? null : L("Exit editor · ") + exitLabel));
    }

    private static Rectangle ExitButton(float width) => RightToolbarButton(width, 0);

    private static void GizmoLine(Vector2 a, Vector2 b, bool enabled = true)
    {
        Draw.Line(a, b, EditorTheme.GizmoUnderlay, EditorTheme.GizmoStroke + 2);
        Draw.Line(a, b, enabled ? EditorTheme.GizmoEdge : EditorTheme.Disabled, EditorTheme.GizmoStroke);
    }

    private static void GizmoHandle(Vector2 point, float size, bool enabled = true)
    {
        Vector2 position = point - new Vector2(size * .5f);
        Draw.Rect(position - Vector2.One, size + 2, size + 2, EditorTheme.GizmoUnderlay);
        Draw.Rect(position, size, size, enabled ? EditorTheme.GizmoEdge : EditorTheme.Disabled);
    }

    public static bool ClickExit(EditorLayout layout, Vector2 mouse) => EditorLayout.Contains(layout.Top, mouse)
        && ExitButton(layout.Top.Width / layout.UiScale).Contains(layout.Local(layout.Top, mouse));

    private void DrawStatus(float width, EditorLayout layout, MapInspection map, DecalEditor editor, Vector2? world,
        ViewCoordinates? view, Point? hover, bool paused, float? zoom)
    {
        UiSurface(new(0, 0, (int)MathF.Ceiling(width), EditorTheme.Footer), dock: true, opacity: layout.Overlay ? EditorTheme.OverlayOpacity : 1);
        int slot = 0;
        foreach (var command in Layers(editor, tiles, styles, map))
            IconButton(FooterButton(slot++), command.Icon, command.Hint, command.Active);
        IconButton(TimeButton(width), paused ? EditorIcon.Play : EditorIcon.Pause, paused ? L("Resume · P") : L("Pause · P"), paused);
        var coordinates = ReadStatusCoordinates(map, editor, world, hover, view);
        int x = 8 + 21 * slot + (slot == 0 ? 0 : slot == 4 ? 28 : 14);
        int reload = editor.Objects.Count(ObjectApplyState.NeedsReload), waiting = editor.Objects.Count(ObjectApplyState.WaitingForPlayer);
        int failed = editor.Objects.Count(ObjectApplyState.Failed);
        bool recoveryError = editor.Status.StartsWith("Auto save failed", StringComparison.Ordinal) ||
            editor.Status.StartsWith("Recovery failed", StringComparison.Ordinal);
        string notice = recoveryError || reload + waiting + failed == 0 ? Message(editor.Status) :
            string.Join(" · ", new[] { reload > 0 ? F($"Reload {reload}") : "", waiting > 0 ? F($"Waiting {waiting}") : "",
                failed > 0 ? F($"Failed {failed}") : "" }.Where(value => value.Length > 0));
        if (notice.Length > 0) previousNotice = notice;
        float noticeOpacity = Step(ref noticeMotion, notice.Length > 0 ? 1 : 0, .18f, initial: 0);
        if (noticeOpacity > 0) notice = previousNotice;
        float available = width - x - 35;
        float labelWidth = notice.Length > 0 ? Math.Min(available * .39f, UiTypography.Measure(notice).X * EditorTheme.Small + 8) : 0;
        DrawCoordinateStatus(x, available - labelWidth, coordinates, zoom);
        if (labelWidth > 0)
        {
            if (PointOver(new((int)(width - 28 - labelWidth), 0, (int)labelWidth, EditorTheme.Footer)))
                TooltipAt(new((int)(width - 28 - labelWidth), 0, (int)labelWidth, EditorTheme.Footer), notice +
                    (reload > 0 ? L(" · edits recorded, reload the room to apply.") : ""));
            Text(Trim(notice, labelWidth - 3, EditorTheme.Small), width - 28 - labelWidth, 6,
                (recoveryError || reload + waiting + failed > 0 ? EditorTheme.Warning : Muted) * noticeOpacity, EditorTheme.Small);
        }
    }
}
