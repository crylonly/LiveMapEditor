using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace Celeste.Mod.LiveMapEditor;

internal sealed partial class EditorOverlay
{
    private enum SettingsTab { General, Appearance, Motion, Shortcuts, Assets, Recovery }
    private static readonly string[] SettingsTabs = Enum.GetNames<SettingsTab>();
    private enum SettingKind { Toggle, Slider, Choice, Text, Key, Action, Note }
    private sealed record SettingRow(string Label, SettingKind Kind, Func<int>? Read = null, Action<int>? Write = null,
        int Min = 0, int Max = 0, string[]? Options = null, Func<string>? Caption = null, Action<string>? Commit = null,
        Action? Run = null, ButtonBinding? Binding = null, string Unit = "");
    private bool settingsOpen;
    public bool CapturingSettingsKey => bindingSetting != null;
    private SettingsTab settingsTab;
    private int settingsOffset;
    private SettingRow[] settingsRows = [];
    private SettingRow? sliderSetting, bindingSetting;
    private float sliderLeft, sliderWidth;
    private string? settingsMessage;
    private static Rectangle SettingsButton(float width) => RightToolbarButton(width, 8);

    private void OpenSettings(DecalEditor editor)
    {
        editor.AcceptText();
        ClosePopups(editor);
        settingsOpen = true;
        RefreshSettingsRows();
    }

    private void EndSettings()
    {
        if (sliderSetting != null) PersistSettings();
        settingsOpen = false;
        sliderSetting = bindingSetting = null;
        settingsMessage = null;
    }

    private Rectangle SettingsFrame(EditorLayout layout)
    {
        int width = (int)(layout.Frame.Width / layout.UiScale);
        int height = (int)(layout.Frame.Height / layout.UiScale);
        int w = Math.Min(width - 20, 355);
        int h = Math.Min(height - 62, 288);
        return new((width - w) / 2, (height - h) / 2, w, h);
    }

    private static Rectangle SettingsHeader(Rectangle box, int i)
    {
        const int gap = 2;
        int start = box.X + 8, width = box.Width - 16 - gap * (SettingsTabs.Length - 1);
        int total = 0, before = 0, through = 0;
        for (int tab = 0; tab < SettingsTabs.Length; tab++)
        {
            int need = (int)MathF.Ceiling(UiTypography.Measure(L(SettingsTabs[tab])).X * EditorTheme.Body) + 12;
            if (tab == i) before = total;
            total += need;
            if (tab == i) through = total;
        }
        int left = before * width / total, right = through * width / total;
        return new(start + left + i * gap, box.Y + 29, right - left, 20);
    }

    private const int SettingsStride = 24;
    private static Rectangle SettingsLine(Rectangle box, int i) => new(box.X + 11, box.Y + 55 + i * SettingsStride, box.Width - 22, 20);
    private string SettingsScrollKey => $"Settings/{settingsTab}";
    private ScrollView SettingsScroll(Rectangle box) =>
        RowScroll(SettingsScrollKey, SettingsLine(box, 0), SettingsStride, SettingsVisible(box), settingsRows.Length, settingsOffset);
    private static int SettingsVisible(Rectangle box) => Math.Max(1, (box.Height - 88) / SettingsStride);
    private static Rectangle SettingsClose(Rectangle box) => new(box.Right - 27, box.Y + 4, 21, 20);
    private static Rectangle SettingsReset(Rectangle box) => new(box.Right - 91, box.Bottom - 27, 81, 20);
    private static Rectangle SettingControl(Rectangle row) => new(row.X + row.Width * 43 / 100, row.Y, row.Width * 57 / 100, 19);
    private static Rectangle SettingSlider(Rectangle control) => new(control.X + 5, control.Y, Math.Max(10, control.Width - 55), control.Height);
    private static string SettingKey(SettingRow row) => "Settings/" + row.Label;

    private void DrawSettings(EditorLayout layout, DecalEditor editor)
    {
        Rectangle box = SettingsFrame(layout);
        UiSurface(box);
        Text(L("Settings"), box.X + 11, box.Y + 8, EditorTheme.Text, EditorTheme.Title);
        WindowClose(SettingsClose(box), L("Close settings"));
        for (int i = 0; i < SettingsTabs.Length; i++)
            Button(SettingsHeader(box, i), L(SettingsTabs[i]), i == (int)settingsTab, identity: $"SettingsTab/{i}");
        var scroll = SettingsScroll(box);
        ClipUi(scroll.Content, () =>
        {
            for (int i = 0; i < scroll.Visible && scroll.First + i < settingsRows.Length; i++)
                DrawSetting(ScrollRow(scroll, SettingsLine(box, i)), settingsRows[scroll.First + i], editor);
        });
        DrawScroll(SettingsScrollKey, scroll);
        Button(SettingsReset(box), L("Reset category"), false);
        string? message = settingsMessage ?? (settingsTab == SettingsTab.Appearance ? UiBackground.Error : null);
        if (message != null)
            DrawReservedLabel(new(box.X + 11, box.Bottom - 23, box.Width - 110, 17), Message(message),
                EditorTheme.Warning, EditorTheme.Small);
    }

    private void DrawSetting(Rectangle line, SettingRow row, DecalEditor editor)
    {
        Rectangle control = SettingControl(line);
        Text(Trim(L(row.Label), control.Left - line.Left - 5, EditorTheme.Body), line.X, line.Y + 4, Muted * chromeOpacity, EditorTheme.Body);
        switch (row.Kind)
        {
            case SettingKind.Toggle:
                ToggleValue(control, row.Read!() != 0, SettingKey(row));
                break;
            case SettingKind.Slider:
                DrawSlider(SettingSlider(control), row.Read!(), row.Min, row.Max);
                Text(row.Read() + L(row.Unit), control.Right - 43, control.Y + 4, EditorTheme.Text * chromeOpacity, EditorTheme.Body);
                break;
            case SettingKind.Choice:
                Button(control, L(row.Options![Math.Clamp(row.Read!(), 0, row.Options.Length - 1)]), false,
                    identity: SettingKey(row), trailingIcon: EditorIcon.Chevron);
                break;
            case SettingKind.Text:
                string key = SettingKey(row);
                bool typing = editor.EditingField(key);
                string value = typing ? editor.FieldCaption(key) : row.Caption!();
                FieldBox(control, !typing && value.Length == 0 ? L("Paste a local PNG or JPG path") : value, typing);
                break;
            case SettingKind.Key:
                Button(control, bindingSetting == row ? L("Press a new key") : Binding(row.Binding!), bindingSetting == row,
                    identity: SettingKey(row));
                break;
            case SettingKind.Action:
                Button(control, L(row.Caption!()), false, identity: SettingKey(row));
                break;
            case SettingKind.Note:
                Text(Trim(L(row.Caption!()), control.Width, EditorTheme.Small), control.X, control.Y + 4, Muted * chromeOpacity, EditorTheme.Small);
                break;
        }
    }

    private void InputSettings(EditorLayout layout, Vector2 pixel, EditorInput input, DecalEditor editor)
    {
        if (input.Pressed(Keys.Escape))
        {
            if (bindingSetting != null) bindingSetting = null;
            else if (editor.Typing) editor.CancelText();
            else EndSettings();
            return;
        }
        if (bindingSetting?.Binding is { } binding)
        {
            foreach (Keys key in input.KeysNow.GetPressedKeys())
            {
                if (!input.Pressed(key) || key is Keys.None or Keys.LeftAlt or Keys.RightAlt or Keys.LeftControl or Keys.RightControl or Keys.LeftShift or Keys.RightShift)
                    continue;
                var prefs = preferences!;
                ButtonBinding[] peers = [prefs.ToggleEditor, prefs.TogglePanels, prefs.FocusChapter, prefs.DecalRadial,
                    prefs.OverlapPicker, prefs.MapSaveKey];
                if (key is Keys.P or Keys.G or Keys.Delete ||
                    binding == prefs.MapSaveKey && key is Keys.A or Keys.C or Keys.V or Keys.X or Keys.Y or Keys.Z or Keys.R ||
                    peers.Any(peer => peer != binding && peer.Keys.Contains(key)))
                {
                    settingsMessage = F($"{key} is already assigned.");
                    break;
                }
                binding.Keys.Clear();
                binding.Keys.Add(key);
                bindingSetting = null;
                settingsMessage = null;
                PersistSettings();
                break;
            }
        }
        if (editor.Typing) editor.UpdateText(input);
        Rectangle box = SettingsFrame(layout);
        Point point = Local(layout, layout.Frame, pixel);
        if (sliderSetting is { } slider)
        {
            if (input.LeftHeld)
                slider.Write!((int)MathF.Round(MathHelper.Lerp(slider.Min, slider.Max, Math.Clamp((pixel.X - sliderLeft) / sliderWidth, 0, 1))));
            else { sliderSetting = null; PersistSettings(); }
            return;
        }
        var scroll = SettingsScroll(box);
        if (InputScroll(SettingsScrollKey, scroll, point, input, settingsOffset, out settingsOffset, wheel: 2)) return;
        if (!input.LeftPressed && !input.RightPressed) return;
        if (!box.Contains(point) || SettingsClose(box).Contains(point))
        {
            editor.AcceptText();
            EndSettings();
            return;
        }
        for (int i = 0; i < SettingsTabs.Length; i++)
        {
            if (!SettingsHeader(box, i).Contains(point)) continue;
            editor.AcceptText();
            settingsTab = (SettingsTab)i;
            settingsOffset = 0;
            ResetScroll(SettingsScrollKey);
            bindingSetting = null;
            settingsMessage = null;
            RefreshSettingsRows();
            return;
        }
        if (input.LeftPressed && SettingsReset(box).Contains(point))
        {
            editor.CancelText();
            ResetSettings();
            return;
        }
        if (!scroll.Content.Contains(point)) return;
        int visible = Math.Min(settingsRows.Length - scroll.First, scroll.Visible);
        for (int i = 0; i < visible; i++)
        {
            SettingRow row = settingsRows[i + scroll.First];
            Rectangle control = SettingControl(ScrollRow(scroll, SettingsLine(box, i)));
            if (!control.Contains(point)) continue;
            editor.AcceptText();
            bindingSetting = null;
            settingsMessage = null;
            switch (row.Kind)
            {
                case SettingKind.Toggle when input.LeftPressed:
                    row.Write!(row.Read!() == 0 ? 1 : 0);
                    break;
                case SettingKind.Slider when input.LeftPressed && SettingSlider(control).Contains(point):
                    sliderSetting = row;
                    Rectangle track = SettingSlider(control);
                    sliderLeft = layout.Frame.X + track.X * layout.UiScale;
                    sliderWidth = Math.Max(1, track.Width * layout.UiScale);
                    row.Write!(SliderValue(track, point.X, row.Min, row.Max));
                    return;
                case SettingKind.Choice:
                    row.Write!((Math.Clamp(row.Read!(), 0, row.Options!.Length - 1) + (input.RightPressed ? row.Options.Length - 1 : 1)) % row.Options.Length);
                    break;
                case SettingKind.Text when input.LeftPressed:
                    editor.FocusExternal(SettingKey(row), row.Caption!(), value =>
                    {
                        row.Commit!(value);
                        PersistSettings();
                    });
                    return;
                case SettingKind.Key when input.LeftPressed:
                    bindingSetting = row;
                    return;
                case SettingKind.Action when input.LeftPressed:
                    row.Run!();
                    break;
                default:
                    return;
            }
            PersistSettings();
            return;
        }
    }

    private void PersistSettings()
    {
        if (preferences is { } p) EditorTheme.Configure(p);
        persistPreferences?.Invoke();
    }

    private void RefreshSettingsRows()
    {
        if (preferences is not { } s) return;
        static SettingRow Toggle(string label, Func<bool> read, Action<bool> write) =>
            new(label, SettingKind.Toggle, () => read() ? 1 : 0, value => write(value != 0));
        static SettingRow Slider(string label, Func<int> read, Action<int> write, int min, int max, string unit = "") =>
            new(label, SettingKind.Slider, read, write, min, max, Unit: unit);
        static SettingRow Choice(string label, Func<int> read, Action<int> write, params string[] choices) =>
            new(label, SettingKind.Choice, read, write, Options: choices);
        static SettingRow Key(string label, ButtonBinding binding) => new(label, SettingKind.Key, Binding: binding);
        static SettingRow Note(string label, string value) => new(label, SettingKind.Note, Caption: () => value);
        settingsRows = settingsTab switch
        {
            SettingsTab.General => [
                Choice("Language", () => s.Language == "zh-CN" ? 1 : 0,
                    value => s.Language = value == 1 ? "zh-CN" : "en", "English", "简体中文"),
                Toggle("Overlay workspace", () => s.OverlayWorkspace, value => s.OverlayWorkspace = value),
                Toggle("Fit scene", () => s.FitWorkspace, value => s.FitWorkspace = value),
                Toggle("Default grid", () => s.GridOnEnter, value => s.GridOnEnter = value),
                Toggle("Pin Resources", () => s.LeftPanelPinned, value => s.LeftPanelPinned = value),
                Toggle("Pin Inspector", () => s.RightPanelPinned, value => s.RightPanelPinned = value),
                Toggle("Show minimap", () => s.ShowMinimap, value => s.ShowMinimap = value),
                Slider("Minimap size", () => s.MinimapSize, value => s.MinimapSize = value, 12, 40, "%"),
                Slider("Minimap opacity", () => s.MinimapOpacity, value => s.MinimapOpacity = value, 15, 100, "%"),
                Choice("Minimap corner", () => s.MinimapCorner, value => s.MinimapCorner = value, "Top left", "Top right", "Bottom left", "Bottom right"),
                Note("World pause", "P · Free camera while paused")
            ],
            SettingsTab.Appearance => [
                Choice("Theme", () => s.CanvasTheme ? 1 : 0, value => s.CanvasTheme = value == 1, "Dark", "Canvas"),
                new("Accent HEX", SettingKind.Text, Caption: () => s.UiAccent, Commit: value =>
                {
                    if (EditorTheme.TryAccent(value, out Color color)) s.UiAccent = $"{color.R:X2}{color.G:X2}{color.B:X2}";
                    else settingsMessage = "Enter a six-digit HEX color.";
                }),
                Slider("UI scale", () => s.UiScale, value => s.UiScale = value, 75, 135, "%"),
                Slider("Text size", () => s.FontScale, value => s.FontScale = value, 85, 120, "%"),
                Choice("Font weight", () => s.FontWeight, value => s.FontWeight = value, "Regular", "Medium", "Semibold", "Bold"),
                Slider("Corner radius", () => s.CornerRadius, value => s.CornerRadius = value, 0, 8),
                Slider("Panel opacity", () => s.PanelOpacity, value => s.PanelOpacity = value, 45, 100, "%"),
                Slider("Canvas card opacity", () => s.CardOpacity, value => s.CardOpacity = value, 0, 100, "%"),
                Slider("Control opacity", () => s.ControlOpacity, value => s.ControlOpacity = value, 0, 100, "%"),
                Toggle("Show shortcut hints", () => s.ShowShortcutHints, value => s.ShowShortcutHints = value),
                Toggle("Canvas background", () => s.BackgroundEnabled, value => s.BackgroundEnabled = value),
                new("Local image path", SettingKind.Text, Caption: () => s.BackgroundPath, Commit: value =>
                {
                    s.BackgroundPath = value.Trim().Trim('"');
                    UiBackground.Invalidate();
                }),
                Slider("Image opacity", () => s.BackgroundOpacity, value => s.BackgroundOpacity = value, 0, 100, "%"),
                Slider("Image dim", () => s.BackgroundDim, value => s.BackgroundDim = value, 0, 95, "%"),
                Choice("Image fit", () => s.BackgroundFit, value => s.BackgroundFit = value, "Cover", "Contain", "Actual size"),
                Choice("Image alignment", () => s.BackgroundAlignment, value => s.BackgroundAlignment = value,
                    "Top left", "Top center", "Top right", "Center left", "Center", "Center right", "Bottom left", "Bottom center", "Bottom right"),
                new("Background image", SettingKind.Action, Caption: () => "Restore default", Run: () =>
                {
                    s.BackgroundPath = "";
                    s.BackgroundEnabled = false;
                    s.BackgroundOpacity = 60;
                    s.BackgroundDim = 55;
                    s.BackgroundFit = 0;
                    s.BackgroundAlignment = 4;
                    UiBackground.Invalidate();
                })
            ],
            SettingsTab.Motion => [
                Toggle("Animations", () => s.UiAnimations, value => s.UiAnimations = value),
                Slider("Animation speed", () => s.UiAnimationSpeed, value => s.UiAnimationSpeed = value, 25, 300, "%")
            ],
            SettingsTab.Shortcuts => [
                Key("Toggle editor", s.ToggleEditor), Key("Hide workspace", s.TogglePanels),
                Key("Focus chapter map", s.FocusChapter), Key("Decal transform menu", s.DecalRadial), Key("Overlap picker", s.OverlapPicker),
                Toggle("Middle-click transform", () => s.DecalRadialMiddleClick, value => s.DecalRadialMiddleClick = value),
                Key("Save key (Ctrl / Ctrl+Shift)", s.MapSaveKey),
                Note("Undo / redo", "Ctrl+Z / Ctrl+Y"), Note("Pause / grid / delete", "P / G / Delete")
            ],
            SettingsTab.Assets => [
                Choice("Default layout", () => s.DefaultMaterialPresentation, value => s.DefaultMaterialPresentation = value,
                    "Per category", "Grid", "Compact cards", "List"),
                Slider("Default size", () => s.DefaultMaterialSize, value => s.DefaultMaterialSize = value, 36, 100),
                new("Library layout & size", SettingKind.Action, Caption: () => "Clear overrides", Run: () =>
                { s.MaterialSizes.Clear(); s.MaterialPresentations.Clear(); })
            ],
            _ => [
                Toggle("Auto save", () => s.AutoSave, value => s.AutoSave = value),
                Slider("Save interval", () => s.AutoSaveMinutes, value => s.AutoSaveMinutes = value, 1, 120, " min"),
                Slider("Recovery point limit", () => s.RecoveryPointCount, value => s.RecoveryPointCount = value, 1, 20),
                new("Chapter recovery", SettingKind.Action, Caption: () => "View recovery points", Run: () =>
                {
                    if (Recovery?.RequestList() == true) EndSettings();
                    else settingsMessage = "No chapter is available for recovery.";
                })
            ]
        };
    }

    private void ResetSettings()
    {
        if (preferences is not { } p) return;
        var defaults = new LiveMapEditorSettings();
        static void ResetKeys(ButtonBinding binding, ButtonBinding defaults)
        {
            binding.Keys.Clear();
            binding.Keys.AddRange(defaults.Keys);
        }
        switch (settingsTab)
        {
            case SettingsTab.General:
                p.Language = defaults.Language;
                p.OverlayWorkspace = defaults.OverlayWorkspace; p.FitWorkspace = defaults.FitWorkspace;
                p.GridOnEnter = defaults.GridOnEnter; p.LeftPanelPinned = defaults.LeftPanelPinned; p.RightPanelPinned = defaults.RightPanelPinned;
                p.ShowMinimap = defaults.ShowMinimap; p.MinimapSize = defaults.MinimapSize; p.MinimapOpacity = defaults.MinimapOpacity; p.MinimapCorner = defaults.MinimapCorner;
                break;
            case SettingsTab.Appearance:
                p.CanvasTheme = defaults.CanvasTheme; p.UiAccent = defaults.UiAccent; p.UiScale = defaults.UiScale; p.FontScale = defaults.FontScale;
                p.CornerRadius = defaults.CornerRadius; p.PanelOpacity = defaults.PanelOpacity; p.CardOpacity = defaults.CardOpacity;
                p.ControlOpacity = defaults.ControlOpacity; p.FontWeight = defaults.FontWeight;
                p.ShowShortcutHints = defaults.ShowShortcutHints;
                p.BackgroundEnabled = defaults.BackgroundEnabled; p.BackgroundPath = defaults.BackgroundPath; p.BackgroundFit = defaults.BackgroundFit;
                p.BackgroundAlignment = defaults.BackgroundAlignment; p.BackgroundOpacity = defaults.BackgroundOpacity; p.BackgroundDim = defaults.BackgroundDim;
                UiBackground.Invalidate();
                break;
            case SettingsTab.Motion:
                p.UiAnimations = defaults.UiAnimations; p.UiAnimationSpeed = defaults.UiAnimationSpeed;
                break;
            case SettingsTab.Shortcuts:
                ResetKeys(p.ToggleEditor, defaults.ToggleEditor); ResetKeys(p.TogglePanels, defaults.TogglePanels);
                ResetKeys(p.FocusChapter, defaults.FocusChapter); ResetKeys(p.DecalRadial, defaults.DecalRadial); ResetKeys(p.OverlapPicker, defaults.OverlapPicker);
                ResetKeys(p.MapSaveKey, defaults.MapSaveKey);
                p.DecalRadialMiddleClick = defaults.DecalRadialMiddleClick;
                break;
            case SettingsTab.Assets:
                p.DefaultMaterialPresentation = defaults.DefaultMaterialPresentation; p.DefaultMaterialSize = defaults.DefaultMaterialSize;
                p.MaterialSizes.Clear(); p.MaterialPresentations.Clear();
                break;
            case SettingsTab.Recovery:
                p.AutoSave = defaults.AutoSave; p.AutoSaveMinutes = defaults.AutoSaveMinutes; p.RecoveryPointCount = defaults.RecoveryPointCount;
                break;
        }
        settingsMessage = "Category reset.";
        PersistSettings();
    }
}
