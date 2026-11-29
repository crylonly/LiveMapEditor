using Microsoft.Xna.Framework.Input;

namespace Celeste.Mod.LiveMapEditor;

public sealed class LiveMapEditorSettings : EverestModuleSettings
{
    [SettingIgnore]
    public string Language { get; set; } = "en";

    [DefaultButtonBinding(new Buttons[] { }, new[] { Keys.F8 })]
    public ButtonBinding ToggleEditor { get; set; } = new() { Keys = [Keys.F8] };

    [DefaultButtonBinding(new Buttons[] { }, new[] { Keys.Tab })]
    public ButtonBinding TogglePanels { get; set; } = new() { Keys = [Keys.Tab] };

    [DefaultButtonBinding(new Buttons[] { }, new[] { Keys.M })]
    public ButtonBinding FocusChapter { get; set; } = new() { Keys = [Keys.M] };

    [DefaultButtonBinding(new Buttons[] { }, new[] { Keys.S })]
    [SettingIgnore]
    public ButtonBinding MapSaveKey { get; set; } = new() { Keys = [Keys.S] };

    public bool ShowMinimap { get; set; } = true;
    [SettingRange(12, 40)]
    public int MinimapSize { get; set; } = 23;
    [SettingRange(15, 100)]
    public int MinimapOpacity { get; set; } = 72;
    [SettingRange(0, 3)]
    public int MinimapCorner { get; set; } = 1;

    public bool AutoSave { get; set; } = true;
    [SettingRange(1, 120)] public int AutoSaveMinutes { get; set; } = 5;
    [SettingRange(1, 20)] public int RecoveryPointCount { get; set; } = 5;

    public bool LeftPanelOpen { get; set; }
    public bool RightPanelOpen { get; set; }
    public bool LeftPanelPinned { get; set; }
    public bool RightPanelPinned { get; set; }
    public bool PreferRightPanelInCompact { get; set; }
    public bool OverlayWorkspace { get; set; }
    public bool FitWorkspace { get; set; }
    public bool UiAnimations { get; set; } = true;
    [SettingRange(25, 300)] public int UiAnimationSpeed { get; set; } = 100;
    public Dictionary<int, int> MaterialPresentations { get; set; } = [];
    public Dictionary<int, int> MaterialSizes { get; set; } = [];
    public int DefaultMaterialPresentation { get; set; }
    public int DefaultMaterialSize { get; set; } = 52;
    public bool GridOnEnter { get; set; } = true;
    public bool CanvasTheme { get; set; }
    public string UiAccent { get; set; } = "74E0D5";
    public int FontScale { get; set; } = 100;
    public int UiScale { get; set; } = 100;
    public int CornerRadius { get; set; } = 4;
    public int PanelOpacity { get; set; } = 100;
    public int CardOpacity { get; set; } = 35;
    public int ControlOpacity { get; set; } = 70;
    public bool ShowShortcutHints { get; set; } = true;
    public int FontWeight { get; set; } = 1;
    public bool BackgroundEnabled { get; set; }
    public string BackgroundPath { get; set; } = "";
    public int BackgroundOpacity { get; set; } = 60;
    public int BackgroundDim { get; set; } = 55;
    public int BackgroundFit { get; set; }
    public int BackgroundAlignment { get; set; } = 4;
    public bool ShelfOpen { get; set; }
    public bool ShelfPinned { get; set; }
    public bool ShelfDocked { get; set; }
    public bool ShelfRecent { get; set; }
    [SettingRange(148, 275)]
    public int VariablesWidth { get; set; } = 168;

    [DefaultButtonBinding(new Buttons[] { }, new[] { Keys.F6 })]
    public ButtonBinding DecalRadial { get; set; } = new() { Keys = [Keys.F6] };
    public bool DecalRadialMiddleClick { get; set; } = true;

    [DefaultButtonBinding(new Buttons[] { }, new[] { Keys.F10 })]
    public ButtonBinding OverlapPicker { get; set; } = new() { Keys = [Keys.F10] };
    public List<string> RecentDecalColors { get; set; } = [];
    public List<PropertyGizmoSetting> PropertyGizmos { get; set; } = [];
}

public sealed class PropertyGizmoSetting
{
    public string ObjectType { get; set; } = "";
    public string Shape { get; set; } = "";
    public string First { get; set; } = "";
    public string Second { get; set; } = "";
    public float Units { get; set; } = 1;
    public int? ColorSlot { get; set; }
    public bool Hidden { get; set; }
    public bool Reverse { get; set; }
}

