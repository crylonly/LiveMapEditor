using System.Runtime.CompilerServices;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Monocle;

namespace Celeste.Mod.LiveMapEditor;

public sealed class LiveMapEditorModule : EverestModule
{
    public override Type SettingsType => typeof(LiveMapEditorSettings);
    private LiveMapEditorSettings Settings => (LiveMapEditorSettings)_Settings;

    private readonly EditorInput input = new();
    private readonly EditorWorkspace workspace = new();
    private readonly EditorCamera camera = new();
    private readonly EditorPresentation presentation;
    private readonly EditorOverlay overlay;
    private readonly MapInspection map = new();
    private readonly ChapterNavigator chapter = new();
    private readonly DecalEditor decals = new();
    private readonly TileEditor tiles;
    private readonly StyleEditor styles;
    private readonly ObjectEditor objects;
    private Level? editing;
    private Level? overlayLevel;
    private bool closingWorkspace;
    private bool closingPaused;
    private bool reversingWorkspaceExit;
    private string? room;
    private bool freezeWorld;
    private bool grid = true;
    private bool? gridPreference;
    private bool neutralBindings;
    private bool panelsHidden;
    private Keys? chapterShiftTap;
    private Vector2? middleStart;
    private bool middleMoved;
    private bool middleCanvas;
    private readonly RecoveryStore recovery;
    private sealed record PendingRecovery(Level Source, MapDocument Document, Action Rollback)
    {
        public Scene Transition { get; } = new();
        public LevelLoader? Loader { get; set; }
    }
    private PendingRecovery? pendingRecovery;
    private ViewCoordinates? displayedView;
    private EditorLayout displayedLayout;

    public LiveMapEditorModule()
    {
        presentation = new EditorPresentation(camera);
        tiles = new TileEditor(decals, map);
        styles = new StyleEditor(decals);
        objects = new ObjectEditor(decals);
        objects.ReloadRoom = current => NavigateRoom(current, current.Session.Level);
        overlay = new EditorOverlay(tiles, styles, objects);
        decals.ColorCommitted = overlay.RememberColor;
        recovery = new(Path.Combine(Everest.PathSettings, "LiveMapEditor Recovery"));
        overlay.Recovery = recovery;
        overlay.RestoreRecovery = RestoreMap;
        decals.Saved = recovery.MarkSaved;
    }

    public override void Load()
    {
        try
        {
            presentation.Load();
        }
        catch
        {
            presentation.Unload();
            throw;
        }

        On.Celeste.Celeste.Update += UpdateGame;
        On.Monocle.Engine.RenderCore += RenderEngine;
        On.Celeste.GameplayRenderer.Render += RenderPlacement;
        On.Monocle.MInput.UpdateVirtualInputs += UpdateBindings;
        On.Monocle.Scene.BeforeUpdate += BeforeSceneUpdate;
        On.Monocle.Scene.AfterUpdate += AfterSceneUpdate;
        On.Celeste.Level.Update += UpdateLevel;
        On.Celeste.Level.FreezeFrameUpdate += FreezeFrameUpdate;
        On.Celeste.Level.End += EndLevel;
        On.Celeste.Level.LoadLevel += LoadRoom;
        On.Celeste.LevelLoader.LoadingThread += LoadChapter;
        decals.Load();
        overlay.Environment.Load();
    }

    public override void Unload()
    {
        chapter.Dispose();
        overlay.CloseRuntime(decals);
        StopEditing(true);
        decals.Unload();
        overlay.Environment.Unload();
        overlay.DisposePopups();
        EditorIcons.Dispose();
        EditorTheme.Dispose();
        presentation.Unload();
        On.Celeste.Celeste.Update -= UpdateGame;
        On.Monocle.Engine.RenderCore -= RenderEngine;
        On.Celeste.GameplayRenderer.Render -= RenderPlacement;
        On.Monocle.MInput.UpdateVirtualInputs -= UpdateBindings;
        On.Monocle.Scene.BeforeUpdate -= BeforeSceneUpdate;
        On.Monocle.Scene.AfterUpdate -= AfterSceneUpdate;
        On.Celeste.Level.Update -= UpdateLevel;
        On.Celeste.Level.FreezeFrameUpdate -= FreezeFrameUpdate;
        On.Celeste.Level.End -= EndLevel;
        On.Celeste.Level.LoadLevel -= LoadRoom;
        On.Celeste.LevelLoader.LoadingThread -= LoadChapter;
    }

    private void UpdateGame(On.Celeste.Celeste.orig_Update orig, global::Celeste.Celeste game, GameTime time)
    {
        overlay.Configure(Settings, SaveSettings);
        if (gridPreference != Settings.GridOnEnter)
        {
            gridPreference = Settings.GridOnEnter;
            grid = gridPreference.Value;
        }
        Level? level = Engine.Scene as Level;
        CheckWorkspaceLevel(level);

        UpdateRecovery(level);

        input.Sample(game.IsActive && !Engine.Commands.Open);
        if (input.LostFocus && !closingWorkspace)
            EndWorkspaceInteraction(cancel: true);
        overlay.SyncRuntime(level?.Session, decals);
        chapter.Bind(level?.Session.MapData, level == null ? null : decals.Find(level));
        bool typingAtStart = decals.Typing || overlay.CapturingSettingsKey;
        bool saveShortcut = editing != null && !chapter.Capturing && !typingAtStart &&
            overlay.CanUseSaveShortcut(decals) && input.Control && Settings.MapSaveKey.Keys.Any(input.Pressed);
        bool toggle = input.TogglePressed(Settings.ToggleEditor) && !typingAtStart && !saveShortcut;
        bool togglePanels = input.TogglePressed(Settings.TogglePanels) && !typingAtStart && !saveShortcut;
        bool focus = ChapterFocusPressed(typingAtStart || saveShortcut || overlay.PopupOpen(decals) || overlay.PanelGestureActive);
        if (focus && !toggle && !closingWorkspace && level != null && !level.Transitioning)
        {
            if (!chapter.Focused)
            {
                EndWorkspaceInteraction(cancel: false);
            }
            chapter.SetFocus(!chapter.Focused);
        }
        if (toggle)
        {
            chapter.SetFocus(false);
            if (editing != null)
                ExitEditing();
            else if (closingWorkspace && level != null)
            {
                editing = level;
                freezeWorld = closingPaused;
                reversingWorkspaceExit = true;
                closingWorkspace = closingPaused = false;
            }
            else if (level != null && !level.Transitioning && level.Tracker.GetEntity<Player>()?.Dead != true)
                StartEditing(level);
        }

        float delta = Math.Clamp((float)time.ElapsedGameTime.TotalSeconds, 0, 0.05f);
        bool chapterInput = chapter.Capturing;
        if (saveShortcut) overlay.SaveMap(decals, asCopy: input.Shift);
        float uiDelta = Math.Clamp((float)time.ElapsedGameTime.TotalSeconds, 0, .25f);
        chapter.Tick(delta, uiDelta, Settings.UiAnimations ? Math.Clamp(Settings.UiAnimationSpeed, 25, 300) / 100f : 0);
        decals.Tick(level, delta);
        styles.Poll();
        objects.Poll();
        if (togglePanels && editing != null && !toggle)
        {
            EndWorkspaceInteraction(cancel: false);
            chapter.SetFocus(false);
            panelsHidden = !panelsHidden;
        }
        if (editing != null && !toggle && !chapterInput && !typingAtStart)
        {
            if (input.Pressed(Keys.P)) SetWorldPaused(!freezeWorld);
            if (input.Pressed(Keys.G)) grid = !grid;
        }

        Vector2 mouse = EditorInput.ScreenMouse();
        bool radial = input.TogglePressed(Settings.DecalRadial, ignoreMiddle: true), overlaps = input.TogglePressed(Settings.OverlapPicker);
        overlay.SetContextView(displayedView, map);
        bool canOpenTools = editing != null && !panelsHidden && !toggle && !togglePanels && !saveShortcut &&
            !chapterInput && !decals.Typing && input.Focused;
        bool canMiddle = editing != null && !toggle && !togglePanels && !chapterInput && !decals.Typing && input.Focused;
        bool validCanvas = displayedLayout.Frame == Engine.Viewport.Bounds &&
            displayedView is { } middleView && middleView.TryPick(mouse, out _) && displayedLayout.ContainsWorld(mouse);
        if (input.MiddlePressed && canMiddle && validCanvas && workspace.Captured == EditorPointerOwner.None &&
            (!overlay.RuntimeOpen || panelsHidden || !overlay.RuntimeContains(displayedLayout, mouse)) &&
            (!overlay.PopupOpen(decals) || overlay.RadialActive))
        {
            middleStart = mouse;
            middleMoved = false;
            middleCanvas = !overlay.PopupOpen(decals);
        }
        if (middleStart is { } start)
        {
            float threshold = Math.Max(4, 3 * displayedLayout.UiScale);
            middleMoved |= Vector2.DistanceSquared(mouse, start) >= threshold * threshold;
            if (!input.MiddleHeld || !canMiddle)
            {
                radial |= canOpenTools && !middleMoved && (Settings.DecalRadialMiddleClick ||
                    Settings.DecalRadial.MouseButtons.Contains(MInput.MouseData.MouseButtons.Middle));
                middleStart = null;
                if (!freezeWorld) camera.Reset();
                middleCanvas = false;
            }
        }
        if (canOpenTools && !input.PointerHeld)
            overlay.BeginContext(radial, overlaps, map, decals, displayedLayout, displayedView, mouse);
        bool currentLayout = displayedLayout.Frame == Engine.Viewport.Bounds;
        bool runtimeVisible = !closingWorkspace && overlay.RuntimeOpen && (editing == null || !panelsHidden);
        bool popup = editing != null && (!panelsHidden || overlay.SavePopupOpen) && overlay.PopupOpen(decals);
        EditorPointerOwner previousCapture = workspace.Captured;
        if (chapterInput) workspace.Focus(EditorPointerOwner.Chapter);
        else if (popup) workspace.Focus(EditorPointerOwner.Popup);
        EditorPointerOwner owner = workspace.Route(displayedLayout, mouse, chapterInput, popup,
            runtimeVisible && currentLayout && overlay.RuntimeContains(displayedLayout, mouse));
        if (input.PointerPressed && previousCapture == EditorPointerOwner.None && currentLayout && !toggle && !togglePanels &&
            (editing != null || chapterInput || owner == EditorPointerOwner.Runtime))
            workspace.UpdateCapture(owner);

        bool runtimeInput = false;
        if (!toggle && !togglePanels && !saveShortcut)
        {
            if (owner == EditorPointerOwner.Chapter && level != null)
            {
                if (overlay.InputChapter(displayedLayout, level, chapter, Settings,
                        input, decals, mouse, SaveSettings) is { } destination)
                    NavigateRoom(level, destination);
            }
            else if (owner == EditorPointerOwner.Popup)
            {
                if (popup && currentLayout) overlay.InputPopup(displayedLayout, mouse, input, decals);
            }
            else if (!chapterInput)
            {
                if (runtimeVisible && currentLayout &&
                    (owner == EditorPointerOwner.Runtime || previousCapture == EditorPointerOwner.None))
                    runtimeInput = overlay.RouteRuntime(displayedLayout, mouse, input, decals, editing != null,
                        workspace.KeyboardFocus == EditorPointerOwner.Runtime);
                runtimeInput |= owner == EditorPointerOwner.Runtime;
                if (!runtimeInput && editing is { } current)
                    UpdateWorkspaceInput(current, owner, currentLayout, mouse, delta);
            }
        }

        if (editing != null && map.IsDecal && decals.Placing)
            map.Category = decals.Layer == DecalLayer.Foreground ? MapInspection.ForegroundDecals : MapInspection.BackgroundDecals;
        if (level != null && pendingRecovery?.Source != level && decals.Find(level) is { } environmentMap &&
            overlay.Environment.Synchronize(level, environmentMap, reportRuntimeChanges: editing == level))
            decals.QuietStatus("Room logic controls part of the live environment; chapter defaults are retained.");
        if (!input.PointerHeld) workspace.Release();
        if (workspace.KeyboardFocus == EditorPointerOwner.Chapter && !chapter.Capturing ||
            workspace.KeyboardFocus == EditorPointerOwner.Popup && !overlay.PopupOpen(decals) ||
            workspace.KeyboardFocus == EditorPointerOwner.Runtime && !overlay.RuntimeOpen)
            workspace.RestoreFocus();
        workspace.SetVisible(editing != null && !panelsHidden);
        overlay.Animate(workspace.Visible, uiDelta);
        if (closingWorkspace && !overlay.Visible)
            StopEditing(true);
        if (overlay.WorkspaceAmount >= 1 || panelsHidden)
            reversingWorkspaceExit = false;
        overlay.AnimatePopup(decals, input);
        if (editing != null)
            foreach (Keys key in Settings.TogglePanels.Keys)
                if (input.Held(key)) input.SuppressGameplayKey(key);
        input.RouteGameplay(editing != null, runtimeInput || chapterInput, Settings.MapSaveKey);
        recovery.Tick(level == null ? null : decals.Find(level), Math.Clamp(time.ElapsedGameTime.TotalSeconds, 0, 1),
            !input.PointerHeld && !decals.Typing && !decals.WorkingPreview && !objects.CapturesPointer &&
            !tiles.CapturesPointer && !overlay.PanelGestureActive && !overlay.PropertyDragging &&
            !overlay.PopupOpen(decals),
            editing == level && level != null && !panelsHidden && !input.PointerHeld && !chapter.Capturing && !popup &&
            !decals.Typing && !decals.WorkingPreview && !objects.CapturesPointer && !tiles.CapturesPointer,
            Settings, message =>
            {
                if (message.StartsWith("Recovery point saved", StringComparison.Ordinal)) decals.QuietStatus(message);
                else decals.Report(message);
            });
        input.FinishFrame();

        bool previousDisabled = MInput.Disabled;
        float originalFreezeTimer = Engine.FreezeTimer;
        bool originalDashFreeze = Engine.DashAssistFreeze;
        bool originalDashPress = Engine.DashAssistFreezePress;
        bool paused = level != null && Frozen(level);
        neutralBindings = paused || typingAtStart || decals.Typing || toggle || chapterInput || popup;
        if (paused)
            Engine.DashAssistFreeze = false;

        try
        {
            MInput.Disabled = previousDisabled || neutralBindings;
            orig(game, time);
        }
        finally
        {
            input.RestoreGameplayBindings();
            MInput.Disabled = previousDisabled;
            neutralBindings = false;
            if (paused && ReferenceEquals(level, Engine.Scene))
            {
                Engine.FreezeTimer = originalFreezeTimer;
                Engine.DashAssistFreeze = originalDashFreeze;
                Engine.DashAssistFreezePress = originalDashPress;
            }
        }

        CheckWorkspaceLevel(Engine.Scene as Level);
    }

    private bool ChapterFocusPressed(bool typing)
    {
        var binding = Settings.FocusChapter;
        bool pressed = input.TogglePressed(binding);
        if (binding.Keys.Count != 1 || binding.Keys[0] is not (Keys.LeftShift or Keys.RightShift) ||
            binding.Buttons.Count > 0 || binding.MouseButtons.Count > 0 || editing == null)
        {
            chapterShiftTap = null;
            return pressed && !typing && !input.PointerHeld;
        }
        if (pressed && !typing) chapterShiftTap = binding.Keys[0];
        if (typing || !input.Focused || input.PointerHeld || input.WheelSteps != 0)
            chapterShiftTap = null;
        if (chapterShiftTap is not { } shift || input.Held(shift)) return false;
        chapterShiftTap = null;
        return true;
    }

    private void UpdateWorkspaceInput(Level level, EditorPointerOwner owner, bool currentLayout, Vector2 mouse, float delta)
    {
        bool typing = decals.Typing;
        if (currentLayout && owner == EditorPointerOwner.Panel)
        {
            if (input.LeftPressed && EditorOverlay.ClickExit(displayedLayout, mouse))
            { ExitEditing(); return; }
            if (overlay.UpdateInspectorNumber(input, mouse, displayedLayout.UiScale)) return;
            if (!overlay.PanelGestureActive && overlay.InputQuickShelf(displayedLayout, mouse, input, map, decals)) return;
            if (map.Category == MapInspection.Stylegrounds && overlay.UpdateStylePointer(displayedLayout, mouse, input)) return;
            if (Settings.RightPanelOpen && (input.WheelSteps != 0 || input.LeftPressed || input.LeftHeld))
            {
                if (map.IsDecal && overlay.ScrollDecalInspector(displayedLayout, mouse, input, decals)) return;
                if (map.IsObject && overlay.UpdateObjectPointer(displayedLayout, mouse, input)) return;
            }
        }

        bool canUseWorld = currentLayout && owner == EditorPointerOwner.World &&
            (workspace.Captured == EditorPointerOwner.World || displayedLayout.ContainsWorld(mouse));
        ViewCoordinates? view = canUseWorld || camera.Dragging ? displayedView : null;
        bool editingObject = objects.CapturesPointer || overlay.PropertyDragging || decals.CapturesPointer || decals.Transforming || tiles.CapturesPointer;
        if (freezeWorld || middleCanvas)
            camera.Update(input, mouse, typing || editingObject ? null : view, delta,
                middleCanvas && middleMoved ? middleStart : null, Math.Max(4, 3 * displayedLayout.UiScale));

        Vector2? tilePoint = null, objectPoint = null;
        bool panning = (freezeWorld || middleCanvas) && (camera.Dragging || input.MiddleHeld);
        if (!typing && !panning && canUseWorld && view is { } coordinates && coordinates.TryPick(mouse, out Vector2 world))
        {
            tilePoint = world;
            objectPoint = coordinates.WorldAtScreenPixel(mouse);
            if (tiles.Active && !tiles.Hidden(tiles.Layer) && input.LeftPressed) map.SelectedTile = MapInspection.WorldToTile(world);
            if (tiles.Active && input.RightPressed) map.SelectedTile = null;
        }

        if (typing)
        {
            if (input.LeftPressed) decals.AcceptText();
            else decals.UpdateText(input);
        }
        else if (map.IsDecal)
        {
            Vector2? transformPoint = decals.Transforming && view is { } transformView ? transformView.WorldAtScreenPixel(mouse) : objectPoint;
            if (!panning && !decals.InputTransform(input, view, mouse, transformPoint, displayedLayout.UiScale))
                decals.Input(input, mouse, objectPoint);
        }
        else if (map.IsObject)
        {
            if (overlay.InputPropertyGizmo(input, view, mouse, objectPoint, displayedLayout.UiScale)) return;
            objects.Input(input, mouse, objectPoint, level);
        }
        else if (tiles.Active) tiles.Input(input, tilePoint);

        if (currentLayout && owner == EditorPointerOwner.Panel && input.LeftPressed)
        {
            bool paused = freezeWorld;
            overlay.Click(displayedLayout, mouse, map, decals, workspace, Settings, SaveSettings, ref grid, ref paused);
            SetWorldPaused(paused);
        }

        if (typing || map.IsDecal) return;
        if (map.Category == MapInspection.Stylegrounds && input.Pressed(Keys.Delete)) styles.Delete();
        if (!input.Held(Keys.LeftControl) && !input.Held(Keys.RightControl)) return;
        if (input.Pressed(Keys.Z)) { objects.Finish(); tiles.Finish(); styles.FinalizeEdit(); decals.Undo(); }
        if (input.Pressed(Keys.Y)) { objects.Finish(); tiles.Finish(); styles.FinalizeEdit(); decals.Redo(); }
    }

    private void EndWorkspaceInteraction(bool cancel)
    {
        overlay.EndInspectorNumber(cancel);
        decals.FinishTransform(cancel);
        overlay.FinishPropertyGizmo(cancel);
        workspace.Release();
        workspace.ResetFocus();
        camera.CancelDrag();
        middleStart = null;
        middleCanvas = false;
        chapter.ReleasePointer();
        overlay.ReleaseRuntimePointer();
        overlay.ReleaseScrollPointer();
        if (cancel)
        {
            decals.CancelText();
            decals.CancelPointer();
            tiles.CancelPointer();
            objects.CancelPointer();
            styles.CancelGesture();
        }
        else
        {
            decals.FinishPointer();
            tiles.FinishPointer();
            objects.Finish();
        }
        styles.FinalizeEdit();
        overlay.ClosePopups(decals);
    }

    private void UpdateBindings(On.Monocle.MInput.orig_UpdateVirtualInputs orig)
    {
        if (neutralBindings)
            input.UpdateNeutralBindings(() => orig());
        else
        {
            input.FilterGameplayBindings();
            orig();
        }
    }

    private void CheckWorkspaceLevel(Level? level)
    {
        if (editing != null && (level == null || level != editing || room != level.Session.Level || level.Transitioning))
            StopEditing(true);
        else if (closingWorkspace && !CanRenderWorkspaceExit(level))
            StopEditing(true);
    }

    private bool CanRenderWorkspaceExit(Level? level) =>
        level != null && level == overlayLevel && Engine.NextScene == level &&
        room == level.Session.Level && !level.Transitioning && !Respawning(level);

    private static bool Respawning(Level level) =>
        level.Tracker.GetEntity<Player>()?.Dead == true || level.Entities.FindFirst<PlayerDeadBody>() != null;

    private void StartEditing(Level level)
    {
        editing = overlayLevel = level;
        room = level.Session.Level;
        freezeWorld = true;
        panelsHidden = false;
        displayedView = null;
        displayedLayout = default;
        camera.Reset();
        map.SelectedTile = null;
        decals.Open(level);
        objects.Open(level);
        presentation.PrepareForegroundPreview();
        decals.Styles.PrepareHiResVisibility();
        if (decals.Room != null)
        {
            try { tiles.Open(level); }
            catch (Exception error) { decals.Report("Tile library unavailable: " + error.Message); }
            try { styles.Open(level); }
            catch (Exception error) { decals.Report("Stylegrounds unavailable: " + error.Message); }
        }
        overlay.ApplyLayerFilters(decals);
        if (decals.Document is { } document)
        {
            try { recovery.Observe(level, document); }
            catch (Exception error) { decals.Report("Recovery unavailable: " + error.Message); }
        }
    }

    private void StopEditing(bool immediate, bool preserveRuntime = false)
    {
        if (editing != null || closingWorkspace)
        {
            if (!preserveRuntime && !closingWorkspace) overlay.LeaveRuntimeEditor(decals);
            if (!preserveRuntime) overlay.LeaveQuickShelf();
            if (!closingWorkspace) EndWorkspaceInteraction(cancel: false);
            overlay.ReleaseLayerFilters(decals);
            styles.Close();
            objects.Close();
            tiles.Close();
            decals.Close();
        }
        editing = null;
        closingWorkspace = closingPaused = reversingWorkspaceExit = false;
        room = null;
        freezeWorld = false;
        ResetCanvasView();
        displayedLayout = default;
        map.SelectedTile = null;
        if (immediate)
        {
            overlayLevel = null;
            overlay.Clear();
        }
    }

    private void ExitEditing()
    {
        if (!Settings.UiAnimations || panelsHidden || !overlay.Visible || !CanRenderWorkspaceExit(editing))
        {
            StopEditing(true);
            return;
        }

        // Input and the world pause end now. Keep the panel models and camera
        // available for rendering until the shared workspace motion reaches zero.
        closingPaused = freezeWorld;
        overlay.LeaveRuntimeEditor(decals);
        EndWorkspaceInteraction(cancel: false);
        decals.AcceptText();
        overlay.ClearWorkspaceHover();
        closingWorkspace = true;
        editing = null;
        freezeWorld = false;
        displayedView = null;
        displayedLayout = default;
    }

    private bool Frozen(Scene scene) => scene == pendingRecovery?.Source || editing == scene && freezeWorld;

    private void SetWorldPaused(bool paused)
    {
        if (freezeWorld == paused || paused && editing is { } level && Respawning(level))
            return;
        freezeWorld = paused;
        ResetCanvasView();
    }

    private void ResetCanvasView()
    {
        camera.Reset();
        displayedView = null;
        middleStart = null;
        middleCanvas = false;
    }

    private void RestoreMap(RecoveryStore.Point point)
    {
        if (pendingRecovery != null || editing is not { } level || decals.Document is not { } document ||
            Engine.Scene != level || Engine.NextScene != level) return;
        Action? rollback = null;
        try
        {
            rollback = recovery.Restore(document, point, level.Session.MapData.Levels.Select(room => room.Name));
            StopEditing(true, preserveRuntime: true);
            var restored = new PendingRecovery(level, document, rollback);
            pendingRecovery = restored;
            // Engine switches scenes after updating the current one. LevelLoader starts its
            // worker in the constructor, so wait for the old Level.End before constructing it.
            Engine.Scene = restored.Transition;
        }
        catch (Exception error)
        {
            if (rollback != null)
            {
                pendingRecovery = null;
                rollback();
                recovery.RetryRestore(document);
                StartEditing(level);
            }
            Logger.LogDetailed(error, "LiveMapEditor");
            decals.Report("Recovery failed: " + error.Message);
        }
    }

    private void UpdateRecovery(Level? level)
    {
        if (pendingRecovery is not { } restored) return;
        Scene current = Engine.Scene;
        if (current == restored.Transition && Engine.NextScene == current)
        {
            Session session = restored.Source.Session;
            try
            {
                var loader = new LevelLoader(session, session.RespawnPoint);
                restored.Loader = loader;
                Engine.Scene = loader;
            }
            catch (Exception error)
            {
                RejectRecovery(restored, error.Message);
                Logger.LogDetailed(error, "LiveMapEditor");
                LevelEnter.ErrorMessage = Dialog.Get("postcard_levelloadfailed");
                LevelEnter.Go(session, false);
            }
        }
        else if (current == restored.Transition ||
            current == restored.Source && Engine.NextScene == restored.Transition ||
            restored.Loader != null && current == restored.Loader)
        {
            return;
        }
        else if (level == null || level != restored.Loader?.Level)
        {
            RejectRecovery(restored, L("the chapter could not be loaded."));
        }
        else if (level.Tracker.GetEntity<Player>() is { Dead: false } && !level.Transitioning)
        {
            pendingRecovery = null;
            recovery.CompleteRestore(restored.Document);
            StartEditing(level);
            decals.QuietStatus("Chapter recovered · Save your edits");
        }
    }

    private void RejectRecovery(PendingRecovery restored, string reason)
    {
        pendingRecovery = null;
        restored.Rollback();
        recovery.RetryRestore(restored.Document);
        decals.Report("Recovery failed: " + reason);
    }

    private void NavigateRoom(Level level, string name)
    {
        LevelData? target = level.Session.MapData.Levels.FirstOrDefault(item => item.Name == name);
        RoomDocument? edits = decals.Find(level)?.ExistingRoom(name);
        var player = level.Tracker.GetEntity<Player>();
        if (level != Engine.Scene || level.Transitioning || level.Completed || level.InCutscene || player == null || player.Dead ||
            target == null || target.Dummy)
        {
            Notice("Cannot enter this room from the current game state.");
            return;
        }
        if (name == level.Session.Level && decals.Objects.RequiresChapterReload(level))
        {
            Notice("A pending global entity needs the chapter reopened to apply.");
            return;
        }

        Vector2 origin = target.Bounds.Location.ToVector2();
        var solids = edits?.Tiles(TileLayer.Foreground);
        string[] original = RoomTileLayer.Split(target.Solids ?? "");
        var spawns = edits != null && !edits.Objects.SequenceEqual(edits.OriginalObjects)
            ? edits.RebuildObjectData().Spawns : target.Spawns;
        Vector2? spawn = spawns.Where(IsClear).OrderBy(position => Vector2.DistanceSquared(position,
            (name == level.Session.Level ? level.Session.RespawnPoint : target.DefaultSpawn) ?? origin))
            .Select(position => (Vector2?)position).FirstOrDefault();
        if (spawn == null)
        {
            Notice(F($"Room {name} has no clear player spawn."));
            return;
        }
        bool wasEditing = editing == level, wasPaused = freezeWorld, wasHidden = panelsHidden;
        decals.AcceptText();
        if (wasEditing) StopEditing(false, preserveRuntime: true);
        try
        {
            // The native same-chapter operation preserves Session and the player's followers.
            // Use the native spawn list during TeleportTo's nearest-spawn lookup as well as LoadLevel.
            var previous = target.Spawns;
            try
            {
                target.Spawns = [spawn.Value];
                // The respawn intro makes some helpers restore their death checkpoint state.
                // Ordinary navigation keeps the live player and helper state.
                player.Speed = Vector2.Zero;
                if (!player.StateMachine.Locked) player.StateMachine.State = Player.StNormal;
                level.TeleportTo(player, name, Player.IntroTypes.None, spawn.Value - origin);
            }
            finally { target.Spawns = previous; }
            chapter.SetFocus(false);
            chapter.Overview();
            Notice(F($"Room {name} loaded."));
        }
        catch (Exception error)
        {
            Notice("Room load failed: " + error.GetBaseException().Message);
        }
        finally
        {
            if (wasEditing && Engine.Scene == level && level.Tracker.GetEntity<Player>() is { Dead: false })
            {
                StartEditing(level);
                freezeWorld = wasPaused;
                panelsHidden = wasHidden;
            }
        }

        void Notice(string message)
        {
            chapter.Status = message;
            decals.Report(message);
        }

        bool IsClear(Vector2 position)
        {
            if (!float.IsFinite(position.X) || !float.IsFinite(position.Y)) return false;
            if (position.X < target.Bounds.Left || position.X >= target.Bounds.Right ||
                position.Y <= target.Bounds.Top || position.Y > target.Bounds.Bottom) return false;
            var first = MapInspection.WorldToTile(position - origin - new Vector2(4, 11));
            var last = MapInspection.WorldToTile(position - origin + new Vector2(3, -1));
            for (int y = Math.Max(0, first.Y); y <= last.Y; y++)
            for (int x = Math.Max(0, first.X); x <= last.X; x++)
            {
                char value = solids != null && solids.Bounds.Contains(x, y) ? solids.At(new Point(x, y))
                    : y < original.Length && x < original[y].Length ? original[y][x] : '0';
                if (value is not ('0' or ' ')) return false;
            }
            return true;
        }
    }

    private void BeforeSceneUpdate(On.Monocle.Scene.orig_BeforeUpdate orig, Scene scene)
    {
        if (!Frozen(scene))
            orig(scene);
    }

    private void AfterSceneUpdate(On.Monocle.Scene.orig_AfterUpdate orig, Scene scene)
    {
        if (!Frozen(scene))
            orig(scene);
    }

    private void UpdateLevel(On.Celeste.Level.orig_Update orig, Level level)
    {
        if (!Frozen(level))
            orig(level);
    }

    private void FreezeFrameUpdate(On.Celeste.Level.orig_FreezeFrameUpdate orig, Level level)
    {
        if (!Frozen(level))
            orig(level);
    }

    private void LoadChapter(On.Celeste.LevelLoader.orig_LoadingThread orig, LevelLoader loader) =>
        decals.LoadChapter(LoaderSession(loader).MapData, () => orig(loader), () => loader.Level);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "session")]
    private static extern ref Session LoaderSession(LevelLoader loader);

    private void LoadRoom(On.Celeste.Level.orig_LoadLevel orig, Level level, Player.IntroTypes intro, bool fromLoader)
    {
        if (closingWorkspace && overlayLevel == level)
            StopEditing(true);
        bool respawn = editing == level && !fromLoader && intro == Player.IntroTypes.Respawn &&
            room == level.Session.Level;
        if (respawn)
        {
            EndWorkspaceInteraction(cancel: false);
            ResetCanvasView();
            displayedLayout = default;
        }
        else if (editing == level)
            StopEditing(true);
        decals.LoadRoom(level, () => orig(level, intro, fromLoader));
        if (respawn)
        {
            decals.RebindRoom(level);
            overlay.ApplyLayerFilters(decals);
        }
    }

    private void EndLevel(On.Celeste.Level.orig_End orig, Level level)
    {
        if (overlayLevel == level)
            StopEditing(true);
        overlay.Environment.Forget(level);
        decals.End(level);
        orig(level);
    }

    private void RenderEngine(On.Monocle.Engine.orig_RenderCore orig, Engine engine)
    {
        if (closingWorkspace && !CanRenderWorkspaceExit(Engine.Scene as Level))
            StopEditing(true);
        if (Engine.Scene is not Level level || level != editing && !closingWorkspace)
        {
            orig(engine);
            if (decals.WarningTime > 0)
                overlay.RenderSaveWarning();
            if (Engine.Scene is Level activeLevel)
            {
                displayedLayout = EditorLayout.Create(Engine.Viewport.Bounds, 0);
                if (!chapter.Capturing) overlay.RenderChapter(displayedLayout, activeLevel, chapter, Settings, input, decals, EditorInput.ScreenMouse());
                overlay.RenderStandaloneRuntime(displayedLayout, EditorInput.ScreenMouse(), input, decals, !chapter.Capturing);
                if (chapter.Capturing) overlay.RenderChapter(displayedLayout, activeLevel, chapter, Settings, input, decals, EditorInput.ScreenMouse());
            }
            return;
        }

        EditorLayout layout = overlay.Layout(Engine.Viewport.Bounds, workspace, Settings);
        if (layout.Frame.Width < 1 || layout.Frame.Height < 1)
        {
            displayedView = null;
            orig(engine);
            return;
        }

        Vector2 mouse = EditorInput.ScreenMouse();
        placementGhost = !closingWorkspace && map.IsDecal && !chapter.Capturing
            ? overlay.FixedDecalPreview(decals) ?? (!overlay.PopupOpen(decals)
                && !overlay.RuntimeContains(layout, mouse) && layout.ContainsWorld(mouse) && displayedView is { } previous
                && previous.TryPick(mouse, out _) ? previous.WorldAtScreenPixel(mouse) : null)
            : null;
        ViewCoordinates? view;
        try
        {
            bool freeCamera = closingWorkspace ? closingPaused : freezeWorld || middleCanvas;
            float cameraBlend = freeCamera ? (closingWorkspace || reversingWorkspaceExit ? overlay.WorkspaceAmount : 1) : 0;
            view = presentation.Render(level, layout, cameraBlend,
                map.Category == MapInspection.Stylegrounds, () => overlay.Environment.Render(level, true,
                    () => overlay.RenderObjectVisibility(decals, () => orig(engine))));
        }
        finally { placementGhost = null; }
        if (!closingWorkspace)
        {
            displayedLayout = layout;
            displayedView = view;
            overlay.SampleScene(engine.GraphicsDevice, view, decals);
        }
        ButtonBinding binding = Settings.ToggleEditor;
        string exitLabel = binding.Keys.Count > 0 ? binding.Keys[0].ToString()
            : binding.Buttons.Count > 0 ? binding.Buttons[0].ToString() : "";
        if (!chapter.Capturing && !panelsHidden) overlay.RenderChapter(layout, level, chapter, Settings, input, decals, EditorInput.ScreenMouse());
        overlay.Render(level, layout, view, EditorInput.ScreenMouse(), map, decals, input, camera, workspace, Settings,
            grid, closingWorkspace ? closingPaused : freezeWorld, exitLabel,
            !closingWorkspace && !chapter.Capturing, !panelsHidden, closingWorkspace);
        if (chapter.Capturing && !panelsHidden) overlay.RenderChapter(layout, level, chapter, Settings, input, decals, EditorInput.ScreenMouse());
    }

    private Vector2? placementGhost;
    private readonly PlacementSprite placementSprite = new();

    private void RenderPlacement(On.Celeste.GameplayRenderer.orig_Render orig, GameplayRenderer renderer, Scene scene)
    {
        if (scene != editing || placementGhost is not { } cursor || !decals.Placing ||
            decals.PresetDecal is not { } draft || !decals.Editable(draft.Layer) || decals.Asset is not { } asset ||
            decals.Catalog.Preview(asset, Engine.FrameCounter / 5) is not { } frame ||
            Engine.Instance.GraphicsDevice.GetRenderTargets() is not { Length: 1 } targets ||
            !ReferenceEquals(targets[0].RenderTarget, (Microsoft.Xna.Framework.Graphics.RenderTarget2D)GameplayBuffers.Gameplay))
        {
            orig(renderer, scene);
            return;
        }

        var drawList = GameplayEntities(scene.Entities);
        int depth = decals.DraftDepth(draft);
        int slot = drawList.FindIndex(entity => entity.Depth < depth);
        Color tint = Calc.HexToColorWithAlpha(draft.Color);
        placementSprite.Texture = frame;
        placementSprite.Position = decals.ToWorld(decals.PlacementAt(cursor));
        placementSprite.Tint = Color.FromNonPremultiplied(tint.R, tint.G, tint.B, tint.A);
        placementSprite.Size = draft.Scale;
        placementSprite.Angle = MathHelper.ToRadians(draft.Rotation);
        // Insert only around the native gameplay draw. No scene lifecycle, tracking or serialization.
        drawList.Insert(slot < 0 ? drawList.Count : slot, placementSprite);
        try { orig(renderer, scene); }
        finally { drawList.Remove(placementSprite); placementSprite.Texture = null; }
    }

    private sealed class PlacementSprite : Entity
    {
        public MTexture? Texture;
        public Color Tint;
        public Vector2 Size;
        public float Angle;
        public override void Render() => Texture?.DrawCentered(Position, Tint, Size, Angle);
    }

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "entities")]
    private static extern ref List<Entity> GameplayEntities(EntityList list);
}
