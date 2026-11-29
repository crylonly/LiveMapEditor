using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Monocle;

namespace Celeste.Mod.LiveMapEditor;

internal sealed partial class EditorOverlay
{
    private readonly RuntimeVariables variables = new();
    private readonly string[] variableSearch = ["", ""];
    private readonly int[] variableScroll = new int[2];
    private string[] variableNames = [];
    private bool runtimeOpen, channelTab, refreshVariables;
    private bool runtimePinned;
    private Session? runtimeSession;
    private Point runtimePosition = new(12, 49);
    private Point? runtimeDragOffset;
    private (int Mouse, int Width)? runtimeResize;
    private string displayedVariable = "";
    private int variableDetailOffset;
    private float variableRefresh;
    private string watchName = "", runtimeStatus = "";
    private int VariableTab => channelTab ? 1 : 0;
    private const int VariableRowHeight = 19;
    public bool RuntimeOpen => runtimeOpen && runtimeSession != null;
    public void ReleaseRuntimePointer() { runtimeDragOffset = null; runtimeResize = null; }

    private static Rectangle RuntimeButton(float width) => RightToolbarButton(width, 5);
    private Rectangle RuntimeFrame(EditorLayout layout)
    {
        int width = (int)(layout.Frame.Width / layout.UiScale);
        int height = (int)(layout.Frame.Height / layout.UiScale);
        int panelWidth = Math.Min(width, Math.Clamp(preferences?.VariablesWidth ?? 168, 148, 275));
        int panelHeight = Math.Min(height, 229);
        return new(Math.Clamp(runtimePosition.X, 0, width - panelWidth), Math.Clamp(runtimePosition.Y, 0, height - panelHeight), panelWidth, panelHeight);
    }

    public bool RuntimeContains(EditorLayout layout, Vector2 pixel) => RuntimeOpen && layout.UiScale > 0 &&
        EditorLayout.Contains(layout.Frame, pixel) && RuntimeFrame(layout).Contains(Local(layout, layout.Frame, WindowInput(layout, WindowMotion.Variables, pixel)));

    private void OpenRuntime(DecalEditor decals)
    {
        if (decals.ActiveSession is not { } session) return;
        decals.AcceptText();
        tiles.Finish();
        objects.Finish();
        styles.FinalizeEdit();
        runtimeOpen = true;
        SyncRuntime(session, decals);
        runtimeStatus = "";
    }

    public void CloseRuntime(DecalEditor decals)
    {
        if (!runtimeOpen) return;
        capturedScroll = null;
        ClearTooltip();
        SyncRuntime(null, decals);
        runtimeOpen = false;
        runtimePinned = false;
    }

    public void LeaveRuntimeEditor(DecalEditor decals)
    {
        if (!runtimePinned) CloseRuntime(decals);
        else if (decals.TypingIn("Runtime/")) decals.CancelText();
        runtimeDragOffset = null;
        runtimeResize = null;
    }

    public void SyncRuntime(Session? session, DecalEditor decals)
    {
        if (!runtimeOpen || ReferenceEquals(runtimeSession, session)) return;
        if (decals.TypingIn("Runtime/")) decals.CancelText();
        runtimeSession = session;
        if (session == null) variables.Unbind(); else variables.Bind(session);
        runtimeDragOffset = null;
        runtimeResize = null;
        variableNames = [];
        refreshVariables = true;
    }

    private static Rectangle RuntimeTitle(Rectangle box) => new(box.X, box.Y, box.Width, 26);
    private static Rectangle RuntimeTab(Rectangle box, int tab) => new(box.X + 7 + (box.Width - 10) * tab / 2, box.Y + 30, (box.Width - 20) / 2, 18);
    private static Rectangle RuntimeClose(Rectangle box) => new(box.Right - 22, box.Y + 5, 17, 16);
    private static Rectangle RuntimeKeep(Rectangle box) => new(box.Right - 65, box.Y + 5, 39, 16);
    private static Rectangle RuntimeSearch(Rectangle box) => new(box.X + 9, box.Y + 54, box.Width - 18, 18);
    private static Rectangle RuntimeName(Rectangle box) => new(box.X + 8, box.Bottom - 52, box.Width - 61, 17);
    private static Rectangle RuntimeWatch(Rectangle box) => new(box.Right - 49, box.Bottom - 52, 41, 17);
    private static int RuntimeRows(Rectangle box) => Math.Max(0, (box.Height - 126) / VariableRowHeight);
    private static Rectangle RuntimeRow(Rectangle box, int row) => new(box.X + 8, box.Y + 75 + VariableRowHeight * row, box.Width - 16, 17);
    private string RuntimeScrollKey => $"Variables/{VariableTab}";
    private ScrollView RuntimeScroll(Rectangle box) => RowScroll(RuntimeScrollKey, RuntimeRow(box, 0),
        VariableRowHeight, RuntimeRows(box), variableNames.Length, variableScroll[VariableTab]);
    private static Rectangle RuntimePin(Rectangle row) => new(row.Right - 17, row.Y, 17, row.Height);
    private Rectangle RuntimeValue(Rectangle row) => new(row.Right - (channelTab ? 76 : 53), row.Y, channelTab ? 57 : 34, row.Height);
    private static Rectangle RuntimeResize(Rectangle box) => new(box.Right - 5, box.Y + 24, 5, box.Height - 24);
    private static Rectangle RuntimeDetails(Rectangle box) => new(box.X + 8, box.Bottom - 31, box.Width - 16, 28);

    private void UpdateRuntimeNames(DecalEditor decals, bool force = false)
    {
        if (!force && (decals.Typing || !refreshVariables && variableRefresh > 0)) return;
        variableNames = variables.Names(channelTab, variableSearch[VariableTab]);
        refreshVariables = false;
        variableRefresh = .15f;
    }

    private void RenderRuntime(EditorLayout layout, DecalEditor decals)
    {
        var box = RuntimeFrame(layout);
        UiSurface(box);
        EditorTheme.Surface(new(box.X + 3, box.Y + 3, box.Width - 6, 22), Control);
        HoverControl(RuntimeTitle(box));
        Text(L("Variables"), box.X + 8, box.Y + 8, Accent);
        IconButton(RuntimeKeep(box), EditorIcon.Pin, L("Keep Variables open outside the editor"), runtimePinned);
        WindowClose(RuntimeClose(box));
        Button(RuntimeTab(box, 0), L("Session Flags"), !channelTab);
        Button(RuntimeTab(box, 1), L("AUSP Channels"), channelTab);
        if (channelTab && !variables.ChannelAvailable)
        {
            Text(L("AUSP Channels unavailable"), box.X + 10, box.Y + 64, Muted, .17f);
            return;
        }
        UpdateRuntimeNames(decals);
        FieldBox(RuntimeSearch(box), RuntimeCaption(decals, "Runtime/Search", variableSearch[VariableTab], L("Search names")), decals.EditingField("Runtime/Search"));
        var scroll = RuntimeScroll(box);
        int first = scroll.First;
        string? hoveredName = null;
        ClipUi(scroll.Content, () =>
        {
            for (int i = 0; i < scroll.Visible && first + i < variableNames.Length; i++)
            {
                var rect = ScrollRow(scroll, RuntimeRow(box, i));
                var row = variables.Read(channelTab, variableNames[first + i]);
                var label = new Rectangle(rect.X, rect.Y, RuntimeValue(rect).X - rect.X - 3, rect.Height);
                if (PointOver(label)) hoveredName = row.Name;
                Draw.Rect(rect, EditorTheme.Canvas);
                float font = Math.Clamp(label.Width / Math.Max(1, UiTypography.Measure(row.Name).X), .12f, EditorTheme.Body);
                Text(Trim(row.Name, label.Width - 3, font), rect.X + 2, rect.Y + 4, EditorTheme.Text, font);
                if (channelTab && row.Writable)
                    FieldBox(RuntimeValue(rect), RuntimeCaption(decals, "Runtime/Value/" + row.Name, row.Value, ""), decals.EditingField("Runtime/Value/" + row.Name));
                else
                    Button(RuntimeValue(rect), L(row.Value) + (row.Writable ? "" : "  RO"), row.Value == "True",
                        row.Writable, $"Flag/{row.Name}");
                IconButton(RuntimePin(rect), EditorIcon.Pin, row.Pinned ? L("Unpin variable") : L("Pin variable"), row.Pinned,
                    identity: $"VariablePin/{VariableTab}/{row.Name}");
            }
        });
        DrawScroll(RuntimeScrollKey, scroll);
        if (variableNames.Length == 0) Text(L("No matching variables"), box.X + 12, box.Y + 83, Muted, .16f);
        FieldBox(RuntimeName(box), RuntimeCaption(decals, "Runtime/Name", watchName, L("Enter a name")), decals.EditingField("Runtime/Name"));
        Button(RuntimeWatch(box), L("Watch"), false);
        if (hoveredName != null && hoveredName != displayedVariable)
        {
            displayedVariable = hoveredName;
            variableDetailOffset = 0;
        }
        Rectangle details = RuntimeDetails(box);
        Draw.Rect(details.X, details.Y, details.Width, 1, EditorTheme.Border);
        var detailScroll = RuntimeDetailScroll(details);
        var lines = VariableLines(RuntimeDetailText, detailScroll.Content.Width).ToArray();
        ClipUi(detailScroll.Content, () =>
        {
            for (int i = 0; i < detailScroll.Visible && i + detailScroll.First < lines.Length; i++)
                Text(lines[i + detailScroll.First], details.X, detailScroll.Area.Y + i * 8 - detailScroll.Remainder, Muted, .125f);
        });
        DrawScroll("Variable details", detailScroll);
        if (PointOver(RuntimeResize(box))) TooltipAt(RuntimeResize(box), L("Drag to resize Variables"));
        Draw.Rect(box.Right - 2, box.Bottom - 14, 1, 10, EditorTheme.Border);
    }

    private string RuntimeDetailText => displayedVariable.Length > 0 ? displayedVariable :
        runtimeStatus.Length > 0 ? Message(runtimeStatus) : channelTab ? L("RO = read-only") : L("Watch keeps false flags visible");

    private ScrollView RuntimeDetailScroll(Rectangle details) => RowScroll("Variable details",
        new(details.X, details.Y + 3, details.Width, 8), 8, 3,
        VariableLines(RuntimeDetailText, details.Width - ScrollGutter).Count(), variableDetailOffset);

    private static IEnumerable<string> VariableLines(string text, int width)
    {
        while (text.Length > 0)
        {
            int length = Math.Max(1, Fit(text, width, .125f));
            yield return text[..length];
            text = text[length..];
        }
    }

    private static string RuntimeCaption(DecalEditor decals, string key, string value, string placeholder) =>
        decals.EditingField(key) ? decals.FieldCaption(key) : value.Length == 0 ? placeholder : value;

    public void RenderStandaloneRuntime(EditorLayout layout, Vector2 mouse, EditorInput input, DecalEditor decals, bool pointerUi)
    {
        if (!RuntimeOpen && runtimeReveal <= 0) return;
        var graphics = Engine.Instance.GraphicsDevice;
        var viewport = graphics.Viewport;
        bool cursor = pointerUi && input.Focused && RuntimeContains(layout, mouse);
        hoverMouse = mouse;
        hoveredControl = null;
        collectHover = cursor;
        try
        {
            RuntimeAt(graphics, layout, decals);
            if (pointerUi) DrawHoverLights(graphics, layout, cursor, worldAction: false);
            if (cursor) RenderCursor(graphics, layout, mouse, Color.White);
        }
        finally { graphics.Viewport = viewport; }
    }

    public bool RouteRuntime(EditorLayout layout, Vector2 pixel, EditorInput input, DecalEditor decals,
        bool editing, bool keyboardFocus)
    {
        if (!RuntimeOpen || layout.UiScale <= 0) return false;
        Point p = Local(layout, layout.Frame, WindowInput(layout, WindowMotion.Variables, pixel));
        Rectangle box = RuntimeFrame(layout);
        bool over = box.Contains(p);
        bool typing = decals.TypingIn("Runtime/");
        if (decals.Typing && !typing && !input.LeftPressed) return false;
        if (input.Pressed(Keys.Escape) && (typing || over || keyboardFocus || !runtimePinned))
        {
            input.SuppressGameplayKey(Keys.Escape);
            if (typing) decals.CancelText(); else CloseRuntime(decals);
            return true;
        }
        if (runtimeDragOffset is { } offset)
        {
            if (input.Focused) runtimePosition = p - offset;
            runtimePosition = RuntimeFrame(layout).Location;
            if (!input.LeftHeld) runtimeDragOffset = null;
            return true;
        }
        if (runtimeResize is { } resize)
        {
            if (input.LeftHeld && preferences != null)
                preferences.VariablesWidth = Math.Clamp(resize.Width + p.X - resize.Mouse, 148, 275);
            else { runtimeResize = null; persistPreferences?.Invoke(); }
            return true;
        }
        if (typing) decals.UpdateText(input);
        if (!over && capturedScroll != RuntimeScrollKey && capturedScroll != "Variable details")
        {
            if (input.LeftPressed)
            {
                if (typing) decals.AcceptText();
                bool dismissed = !runtimePinned;
                if (dismissed) CloseRuntime(decals);
                return typing || dismissed;
            }
            return typing || decals.TypingIn("Runtime/");
        }
        if (editing && !decals.Typing && (input.Held(Keys.LeftControl) || input.Held(Keys.RightControl)))
        {
            if (input.Pressed(Keys.Z)) decals.Undo();
            if (input.Pressed(Keys.Y)) decals.Redo();
        }
        InputRuntime(box, p, input, decals);
        return true;
    }

    private void InputRuntime(Rectangle box, Point p, EditorInput input, DecalEditor decals)
    {
        int tab = VariableTab;
        var scroll = RuntimeScroll(box);
        if (InputScroll(RuntimeScrollKey, scroll, p, input, variableScroll[tab], out variableScroll[tab])) return;
        Rectangle details = RuntimeDetails(box);
        var detailScroll = RuntimeDetailScroll(details);
        if (InputScroll("Variable details", detailScroll, p, input, variableDetailOffset, out variableDetailOffset, wheel: 1)) return;
        if (!input.LeftPressed) return;
        if (RuntimeResize(box).Contains(p)) { decals.AcceptText(); runtimeResize = (p.X, box.Width); return; }
        if (RuntimeClose(box).Contains(p)) { CloseRuntime(decals); return; }
        if (RuntimeKeep(box).Contains(p)) { decals.AcceptText(); runtimePinned = !runtimePinned; return; }
        if (RuntimeTitle(box).Contains(p)) { decals.AcceptText(); runtimeDragOffset = p - box.Location; return; }
        if (RuntimeTab(box, 0).Contains(p) || RuntimeTab(box, 1).Contains(p))
        {
            decals.AcceptText();
            channelTab = RuntimeTab(box, 1).Contains(p);
            watchName = runtimeStatus = "";
            UpdateRuntimeNames(decals, force: true);
            return;
        }
        if (channelTab && !variables.ChannelAvailable) return;
        if (RuntimeSearch(box).Contains(p))
        {
            decals.FocusExternal("Runtime/Search", variableSearch[tab], text =>
            {
                variableSearch[tab] = text;
                variableScroll[tab] = 0;
                UpdateRuntimeNames(decals, force: true);
            }, live: true);
            return;
        }
        if (RuntimeName(box).Contains(p))
        {
            decals.FocusExternal("Runtime/Name", watchName, text => watchName = text);
            return;
        }
        decals.AcceptText();
        if (RuntimeWatch(box).Contains(p))
        {
            runtimeStatus = variables.Watch(channelTab, watchName) ?? "";
            if (runtimeStatus.Length == 0)
            {
                runtimeStatus = "Watching " + watchName.Trim();
                watchName = "";
                refreshVariables = true;
            }
            return;
        }
        if (!scroll.Content.Contains(p)) return;
        int first = scroll.First;
        for (int i = 0; i < scroll.Visible && first + i < variableNames.Length; i++)
        {
            Rectangle row = ScrollRow(scroll, RuntimeRow(box, i));
            if (!row.Contains(p)) continue;
            var variable = variables.Read(channelTab, variableNames[first + i]);
            if (RuntimePin(row).Contains(p))
            {
                variables.Pin(channelTab, variable.Name);
                refreshVariables = true;
            }
            else if (variable.Writable && RuntimeValue(row).Contains(p))
            {
                if (!channelTab) variables.ToggleFlag(variable.Name);
                else decals.FocusExternal("Runtime/Value/" + variable.Name, variable.Value == "—" ? "0" : variable.Value,
                    text => runtimeStatus = variables.SetChannel(variable.Name, text) ?? "");
            }
            return;
        }
    }
}
