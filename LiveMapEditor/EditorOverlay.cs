using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Monocle;

namespace Celeste.Mod.LiveMapEditor;

internal sealed partial class EditorOverlay(TileEditor tiles, StyleEditor styles, ObjectEditor objects)
{
    private static Color Panel => EditorTheme.Panel;
    private static Color Control => EditorTheme.Input;
    private static Color Accent => EditorTheme.Accent;
    private static Color Muted => EditorTheme.Muted;
    private Rectangle surfaceFrame;

    private void UiSurface(Rectangle box, bool dock = false, float opacity = 1)
    {
        if (box.Width <= 0 || box.Height <= 0) return;
        int radius = dock ? 0 : Math.Clamp(EditorTheme.Settings?.CornerRadius ?? 4, 0, Math.Min(box.Width, box.Height) / 2);
        float alpha = EditorTheme.Fraction(EditorTheme.Settings?.PanelOpacity ?? 100);
        EditorTheme.Surface(box, Panel * (opacity * alpha), radius);
        Rectangle backgroundPanel = hoverPanel;
        backgroundPanel.Offset(-captureShift.X, -captureShift.Y);
        UiBackground.Paint(box, backgroundPanel, surfaceFrame, hoverScale, radius, opacity);
    }
    private float progress;
    private const int CategoryTop = 21, CategoryStride = 17, CategoryEnd = CategoryTop + 7 * CategoryStride;

    public bool Visible => progress > 0;
    public float WorkspaceAmount => MathHelper.SmoothStep(0, 1, progress);
    private UiTrack leftPanelMotion, rightPanelMotion, shelfMotion;

    private float leftReveal, rightReveal, shelfReveal;

    public EditorLayout Layout(Rectangle frame, EditorWorkspace workspace, LiveMapEditorSettings settings)
    {
        leftReveal = Step(ref leftPanelMotion, settings.LeftPanelOpen ? 1 : 0, settings.LeftPanelOpen ? .20f : .14f);
        rightReveal = Step(ref rightPanelMotion, settings.RightPanelOpen ? 1 : 0, settings.RightPanelOpen ? .20f : .14f);
        shelfReveal = Step(ref shelfMotion, settings.ShelfOpen ? 1 : 0, settings.ShelfOpen ? .20f : .14f);
        return workspace.Layout(frame, progress, settings, leftReveal, rightReveal, shelfReveal);
    }

    private static Rectangle TimeButton(float width) => new((int)width - 25, 1, 23, EditorTheme.Footer - 2);

    public void Animate(bool active, float rawDelta)
    {
        AdvanceMotion(rawDelta);
        progress = Step(ref workspaceMotion, active ? 1 : 0, .20f, UiEase.Linear, 0);
        AnimateMaterialLibrary();
        uiClock += rawDelta;
        variableRefresh -= rawDelta;
        hoverDelta = rawDelta;
    }

    public void Clear()
    {
        progress = 0;
        workspaceMotion = default;
        ClearWorkspaceHover();
        foreach (var layer in new[] { topSurface, leftSurface, rightSurface, shelfSurface, bottomSurface })
            layer.Dispose();
        foreach (var kind in windowLayers.Keys.Where(kind => kind != WindowMotion.Variables).ToArray())
        {
            windowLayers[kind].Dispose();
            windowLayers.Remove(kind);
        }
        windowMotion = WindowMotion.None;
        wheelReveal = 0;
        wheelTrack = default;
        wheelWasOpen = false;
        closingWheelWorld = null;
    }

    public void ClearWorkspaceHover()
    {
        ClearTooltip();
        hoveredControl = null;
        collectHover = false;
    }

    public void Click(EditorLayout layout, Vector2 pixel, MapInspection map, DecalEditor decals,
        EditorWorkspace workspace, LiveMapEditorSettings settings, Action saveSettings, ref bool grid, ref bool paused)
    {
        if (!EditorLayout.Contains(layout.Frame, pixel))
            return;
        if (ClickWorkspace(layout, pixel, workspace, settings))
        {
            ClearTooltip();
            saveSettings();
            return;
        }
        if (EditorLayout.Contains(layout.Top, pixel) && RuntimeButton(layout.Top.Width / layout.UiScale).Contains(Local(layout, layout.Top, pixel)))
        {
            if (RuntimeOpen) CloseRuntime(decals);
            else OpenRuntime(decals);
            return;
        }
        if (EditorLayout.Contains(layout.Top, pixel))
        {
            Point p = Local(layout, layout.Top, pixel);
            float width = layout.Top.Width / layout.UiScale;
            if (SettingsButton(width).Contains(p)) { OpenSettings(decals); return; }
            if (MoreButton(width).Contains(p))
            {
                var hidden = Commands(map, decals, grid).Skip(VisibleToolbarSlots(width)).ToArray();
                if (hidden.Length != 0) OpenToolbarOverflow(decals, hidden);
                return;
            }
            if (FitButton(width).Contains(p))
            {
                if (!layout.Overlay) { settings.FitWorkspace = !settings.FitWorkspace; saveSettings(); }
                return;
            }
            if (EnvironmentButton(width).Contains(p)) { OpenEnvironment(decals); return; }
            if (LayerPanelButton(width).Contains(p)) { layerPanel = true; return; }
            int slot = 0;
            foreach (var command in Commands(map, decals, grid))
            {
                int index = slot++;
                if (index >= VisibleToolbarSlots(width) || !ChromeButton(index).Contains(p) || !command.Enabled ||
                    index >= CommonToolCount && !CategoryToolsActive(map.Category)) continue;
                if (index == 3) grid = !grid;
                else command.Run();
                return;
            }
            return;
        }
        if (EditorLayout.Contains(layout.Bottom, pixel))
        {
            Point p = Local(layout, layout.Bottom, pixel);
            int slot = 0;
            foreach (var command in Layers(decals, tiles, styles, map))
                if (FooterButton(slot++).Contains(p)) { command.Run(); return; }
            if (TimeButton(layout.Bottom.Width / layout.UiScale).Contains(p)) paused = !paused;
            else if (coordinateField.Contains(p) && fullCoordinates is { } value)
                CopyStatusCoordinates(value, decals);
            return;
        }
        if (settings.RightPanelOpen && EditorLayout.Contains(layout.Right, pixel) &&
            LocateButton(layout.Right.Width / layout.UiScale).Contains(Local(layout, layout.Right, pixel)) && HasLocate(map, decals))
        { LocateMaterial(map, decals); return; }
        if (map.IsDecal && settings.RightPanelOpen && EditorLayout.Contains(layout.Right, pixel) && ClickDecalInspector(layout, pixel, decals))
        {
            map.Category = decals.Layer == DecalLayer.Foreground ? MapInspection.ForegroundDecals : MapInspection.BackgroundDecals;
            return;
        }

        if (map.Category == 3 && (settings.LeftPanelOpen && EditorLayout.Contains(layout.Left, pixel) ||
            settings.RightPanelOpen && EditorLayout.Contains(layout.Right, pixel)) && ClickStyles(layout, pixel, decals))
            return;
        if (map.IsObject && (settings.LeftPanelOpen && EditorLayout.Contains(layout.Left, pixel) ||
            settings.RightPanelOpen && EditorLayout.Contains(layout.Right, pixel)) && ClickObjects(layout, pixel, decals))
            return;
        if (!EditorLayout.Contains(layout.Left, pixel))
            return;
        if (!settings.LeftPanelOpen) return;
        Point left = Local(layout, layout.Left, pixel);
        for (int row = MapInspection.SidebarOrder.Count - 1; row >= 0; row--)
        {
            if (!CategoryHit(layout.Left.Width / layout.UiScale, row).Contains(left))
                continue;
            int category = MapInspection.SidebarOrder[row];
            if (map.Category == category)
            {
                OpenLibrary(decals, forTiles: tiles.Active, forStyles: category == MapInspection.Stylegrounds, forObjects: map.IsObject);
                break;
            }
            objects.Finish();
            tiles.Finish();
            styles.FinalizeEdit();
            if (category is MapInspection.Entities or MapInspection.Triggers)
            {
                map.Category = category;
                objects.SetLayer(category == MapInspection.Entities ? ObjectLayer.Entities : ObjectLayer.Triggers);
                objects.EnsureCatalog();
            }
            else if (category is MapInspection.ForegroundDecals or MapInspection.BackgroundDecals)
            {
                map.Category = category;
                decals.SetLayer(category == MapInspection.ForegroundDecals ? DecalLayer.Foreground : DecalLayer.Background);
            }
            else if (category == MapInspection.Stylegrounds)
            {
                map.Category = category;
                styles.EnsureCatalog();
            }
            else
            {
                tiles.SetLayer(category == MapInspection.ForegroundTiles ? TileLayer.Foreground : TileLayer.Background);
            }
            break;
        }
    }

    private float categoryProgress;
    private int categoryNavigationRows = 1;

    private static CompactNavigation CategoryNavigation(float width) => new((int)width, MapInspection.SidebarOrder.Count);
    private Rectangle CategoryHit(float width, int row)
    {
        Rectangle box = CategoryButton(width, row);
        if (categoryProgress is > .12f and < .88f)
            box.Width = Math.Min(box.Width, (int)MathF.Round(MathHelper.Lerp(19, CategoryNavigation(width).Cell(row).Width, categoryProgress)));
        return box;
    }
    private Rectangle CategoryButton(float width, int row)
    {
        var cell = CategoryNavigation(width).Cell(row);
        int Lerp(int a, int b) => (int)MathF.Round(MathHelper.Lerp(a, b, categoryProgress));
        return new(Lerp(7, cell.X), Lerp(CategoryTop + row * CategoryStride, cell.Y),
            Math.Max(1, Lerp((int)width - 14, cell.Width)), Lerp(16, cell.Height));
    }

    private static Rectangle WorkspacePanelButton(float width, WorkspaceSide side) =>
        RightToolbarButton(width, side == WorkspaceSide.Left ? 2 : 1);

    private static Rectangle WorkspacePinButton(float width) => new((int)width - 47, 3, 24, 15);
    private static Rectangle WorkspaceCloseButton(float width) => new((int)width - 20, 3, 16, 15);

    private static bool ClickWorkspace(EditorLayout layout, Vector2 pixel, EditorWorkspace workspace,
        LiveMapEditorSettings settings)
    {
        float width = layout.Top.Width / layout.UiScale;
        if (EditorLayout.Contains(layout.Top, pixel))
        {
            Point point = Local(layout, layout.Top, pixel);
            if (WorkspacePanelButton(width, WorkspaceSide.Left).Contains(point))
                workspace.Toggle(WorkspaceSide.Left, layout, settings);
            else if (WorkspacePanelButton(width, WorkspaceSide.Right).Contains(point))
                workspace.Toggle(WorkspaceSide.Right, layout, settings);
            else if (WorkspaceModeButton(width).Contains(point))
                settings.OverlayWorkspace = !settings.OverlayWorkspace;
            else return false;
            return true;
        }

        if (EditorLayout.Contains(layout.LeftHeader, pixel))
        {
            Point point = Local(layout, layout.LeftHeader, pixel);
            width = layout.LeftHeader.Width / layout.UiScale;
            if (WorkspacePinButton(width).Contains(point)) settings.LeftPanelPinned = !settings.LeftPanelPinned;
            else if (WorkspaceCloseButton(width).Contains(point)) settings.LeftPanelOpen = false;
            else return false;
            return true;
        }
        if (EditorLayout.Contains(layout.RightHeader, pixel))
        {
            Point point = Local(layout, layout.RightHeader, pixel);
            width = layout.RightHeader.Width / layout.UiScale;
            if (WorkspacePinButton(width).Contains(point)) settings.RightPanelPinned = !settings.RightPanelPinned;
            else if (WorkspaceCloseButton(width).Contains(point)) settings.RightPanelOpen = false;
            else return false;
            return true;
        }
        return false;
    }

    public void Render(Level level, EditorLayout layout, ViewCoordinates? view, Vector2 mouse, MapInspection map,
        DecalEditor decals, EditorInput input, EditorCamera camera, EditorWorkspace workspace,
        LiveMapEditorSettings settings, bool grid, bool paused, string exitLabel, bool pointerUi, bool showRuntime, bool closing)
    {
        EditorTheme.Configure(settings);
        bool popup = PopupOpen(decals);
        bool overRuntime = showRuntime && RuntimeContains(layout, mouse);
        bool worldBlocked = popup || overRuntime;
        Vector2? world = !closing && !worldBlocked && layout.ContainsWorld(mouse) && view is { } cursorView && cursorView.TryPick(mouse, out Vector2 point) ? point : null;
        Point? hover = world.HasValue ? MapInspection.WorldToTile(world.Value) : null;
        var graphics = Engine.Instance.GraphicsDevice;
        Viewport originalViewport = graphics.Viewport;
        try
        {
            hoverMouse = mouse;
            hoveredControl = null;
            tooltip = null;
            chromeInput = input;
            if (!closing && map.IsObject) PreparePropertyGizmos(layout, view, mouse, !worldBlocked && pointerUi);
            bool cursorVisible = pointerUi && (Visible || SavePopupOpen || view.HasValue || overRuntime) && input.Focused &&
                EditorLayout.Contains(layout.Frame, mouse);
            if (!closing && view is { } coordinates)
            {
                RenderGrid(graphics, coordinates, grid, hover, tiles.Active ? map.SelectedTile : null);
                if (map.IsDecal)
                    RenderWorldDecals(graphics, coordinates, mouse, decals, hidePreview: !world.HasValue, layout.UiScale);
                else if (tiles.Active && !popup)
                    RenderWorldTiles(graphics, coordinates, world);
                else if (map.IsObject)
                    RenderWorldObjects(graphics, coordinates, world.HasValue ? coordinates.WorldAtScreenPixel(mouse) : null, layout.UiScale);
                if (context == DecalContext.Overlap)
                {
                    graphics.Viewport = new Viewport(coordinates.Content);
                    Begin(Matrix.CreateTranslation(-coordinates.Content.X, -coordinates.Content.Y, 0));
                    try { DrawOverlapOutline(coordinates, layout); }
                    finally { Draw.SpriteBatch.End(); }
                }
            }

            if (Visible)
            {
                RenderPanelBackground(graphics, layout);
                collectHover = cursorVisible && workspace.Visible && !worldBlocked && librarySlide <= 0;
                RenderPanels(graphics, layout, world.HasValue && view.HasValue ? view.Value.WorldAtScreenPixel(mouse) : null, view, hover, map, decals, grid, paused,
                    view.HasValue ? camera.Zoom : null, exitLabel, settings);
            }

            if (showRuntime && (RuntimeOpen || runtimeReveal > 0))
            {
                collectHover = cursorVisible && overRuntime && !popup;
                RuntimeAt(graphics, layout, decals);
            }

            if (Visible || SavePopupOpen || Reveal(WindowMotion.Save) > 0)
            {
                collectHover = cursorVisible && popup;
                RenderPopup(graphics, layout, decals);
            }

            bool worldAction = cursorVisible && !camera.Dragging && librarySlide <= 0 && map.IsObject && world.HasValue &&
                view is { } objectView && objects.PointerAction(objectView.WorldAtScreenPixel(mouse));
            if (pointerUi) DrawHoverLights(graphics, layout, cursorVisible && workspace.Captured != EditorPointerOwner.World, worldAction);
            if (cursorVisible && !input.LeftHeld) DrawTooltip(graphics, layout);
            if (cursorVisible)
                RenderCursor(graphics, layout, mouse, Color.White);
        }
        finally
        {
            graphics.Viewport = originalViewport;
        }
    }

    private void RenderPanelBackground(GraphicsDevice graphics, EditorLayout layout)
    {
        var parameters = graphics.PresentationParameters;
        Rectangle window = new(0, 0, parameters.BackBufferWidth, parameters.BackBufferHeight);
        graphics.Viewport = new Viewport(window);
        Color margin = Color.Lerp(Color.Black, Panel, WorkspaceAmount);
        Begin(Matrix.Identity);
        try
        {
            FillSurround(window, layout.Frame, margin);
            FillSurround(layout.Frame, layout.World, Panel);
        }
        finally
        {
            Draw.SpriteBatch.End();
        }
    }

    private static void FillSurround(Rectangle outer, Rectangle inner, Color color)
    {
        Draw.Rect(outer.X, outer.Y, outer.Width, inner.Top - outer.Top, color);
        Draw.Rect(outer.X, inner.Bottom, outer.Width, outer.Bottom - inner.Bottom, color);
        Draw.Rect(outer.X, inner.Top, inner.Left - outer.Left, inner.Height, color);
        Draw.Rect(inner.Right, inner.Top, outer.Right - inner.Right, inner.Height, color);
    }

    private static void RenderCursor(GraphicsDevice graphics, EditorLayout layout, Vector2 mouse, Color color)
    {
        graphics.Viewport = new Viewport(layout.Frame);
        Point center = new((int)mouse.X - layout.Frame.X, (int)mouse.Y - layout.Frame.Y);
        int reach = Math.Max(1, (int)MathF.Round(5 * layout.UiScale));
        int core = (int)MathF.Floor(layout.UiScale / 2);
        Begin(Matrix.Identity);
        try
        {
            Cross(reach, core, color);
        }
        finally { Draw.SpriteBatch.End(); }

        void Cross(int length, int halfWidth, Color ink)
        {
            Draw.Rect(center.X - length, center.Y - halfWidth, 2 * length + 1, 2 * halfWidth + 1, ink);
            Draw.Rect(center.X - halfWidth, center.Y - length, 2 * halfWidth + 1, 2 * length + 1, ink);
        }
    }

    private void RenderPanels(GraphicsDevice graphics, EditorLayout layout, Vector2? world, ViewCoordinates? view, Point? hover,
        MapInspection map, DecalEditor decals, bool grid, bool paused, float? zoom, string exitLabel,
        LiveMapEditorSettings settings)
    {
        bool decalCategory = map.IsDecal;
        bool styleCategory = map.Category == MapInspection.Stylegrounds;
        categoryProgress = Step(ref categoryMotion, styleCategory ? 1 : 0, .24f, UiEase.InOut, 0);
        bool objectCategory = map.IsObject;
        TransientUi(graphics, layout, topSurface, layout.Top, progress,
            () => PanelAt(graphics, layout, layout.Top, width => DrawChrome(width, layout, map, decals, grid, exitLabel, settings)));
        TransientUi(graphics, layout, leftSurface, Rectangle.Union(layout.LeftHeader, layout.Left), progress * leftReveal, DrawLeft);
        TransientUi(graphics, layout, rightSurface, Rectangle.Union(layout.RightHeader, layout.Right), progress * rightReveal, DrawRight);
        TransientUi(graphics, layout, shelfSurface, layout.Shelf, progress * shelfReveal,
            () => DrawQuickShelf(graphics, layout, map, decals));
        TransientUi(graphics, layout, bottomSurface, layout.Bottom, progress,
            () => PanelAt(graphics, layout, layout.Bottom, width => DrawStatus(width, layout, map, decals, world, view, hover, paused, zoom)));

        void DrawLeft()
        {
            bool hoverBefore = collectHover;
            collectHover &= settings.LeftPanelOpen;
            RenderSideHeader(graphics, layout, layout.LeftHeader, L("Resources"), settings.LeftPanelPinned);
            PanelAt(graphics, layout, layout.Left, width =>
            {
                UiSurface(new(0, 0, (int)MathF.Ceiling(width), (int)MathF.Ceiling(layout.Left.Height / layout.UiScale)), dock: true,
                    opacity: layout.Overlay ? EditorTheme.OverlayOpacity : 1);
                var navigation = CategoryNavigation(width);
                categoryNavigationRows = navigation.RowCount;
                int selectedSlot = 0;
                for (int row = 0; row < MapInspection.SidebarOrder.Count; row++)
                {
                    int category = MapInspection.SidebarOrder[row];
                    if (map.Category == category) selectedSlot = row;
                    string name = L(MapInspection.Categories[category]);
                    Rectangle box = CategoryButton(width, row);
                    EditorIcon icon = category switch
                    {
                        MapInspection.Stylegrounds => EditorIcon.Style, MapInspection.Entities => EditorIcon.Entity,
                        MapInspection.Triggers => EditorIcon.Trigger,
                        MapInspection.ForegroundDecals => EditorIcon.ForegroundDecal, MapInspection.BackgroundDecals => EditorIcon.BackgroundDecal,
                        MapInspection.ForegroundTiles => EditorIcon.ForegroundTiles, _ => EditorIcon.BackgroundTiles
                    };
                    var iconBox = categoryProgress <= .12f ? new Rectangle(box.X, box.Y, 19, box.Height) : CategoryHit(width, row);
                    if (categoryProgress <= .12f)
                    {
                        Rectangle hit = CategoryHit(width, row);
                        IconButton(iconBox, icon, "", map.Category == category);
                        HoverControl(hit);
                        if (PointOver(hit) && Fit(name, box.Width - 24, EditorTheme.Body) < name.Length) TooltipAt(hit, name);
                    }
                    else
                        DrawNavigationItem(iconBox, icon, name, map.Category == category,
                            MathHelper.Lerp(EditorTheme.IconSize, navigation.IconSize(navigation.Cell(row)), categoryProgress),
                            categoryProgress, category);
                    if (categoryProgress < .62f)
                        Text(Trim(name, box.Width - 24, EditorTheme.Body), box.X + 24, box.Y + 3,
                            (map.Category == category ? Accent : Muted) * (1 - categoryProgress / .62f), EditorTheme.Body);
                }
                DrawNavigationIndicator(navigation, selectedSlot, categoryProgress);
                if (decalCategory) DecalBrowser(width, decals);
                else if (styleCategory) StyleList(width, layout.Left.Height / layout.UiScale, decals);
                else if (objectCategory) ObjectSidebar(width);
                else TileBrowser(width);
            });
            collectHover = hoverBefore;
        }

        void DrawRight()
        {
            bool hoverBefore = collectHover;
            collectHover &= settings.RightPanelOpen;
            RenderSideHeader(graphics, layout, layout.RightHeader, L("Inspector"), settings.RightPanelPinned);
            PanelAt(graphics, layout, layout.Right, width =>
            {
                UiSurface(new(0, 0, (int)MathF.Ceiling(width), (int)MathF.Ceiling(layout.Right.Height / layout.UiScale)), dock: true,
                    opacity: layout.Overlay ? EditorTheme.OverlayOpacity : 1);
                if (decalCategory) DrawDecalInspector(width, layout.Right.Height / layout.UiScale, decals);
                else if (styleCategory) StyleProperties(width, layout.Right.Height / layout.UiScale, decals);
                else if (objectCategory) ObjectProperties(width, layout.Right.Height / layout.UiScale, decals);
                else TileProperties(width, hover);
                DrawLocate(width, map, decals);
            });
            collectHover = hoverBefore;
        }
    }

    private void RenderSideHeader(GraphicsDevice graphics, EditorLayout layout, Rectangle panel,
        string title, bool pinned)
    {
        PanelAt(graphics, layout, panel, width =>
        {
            UiSurface(new(0, 0, (int)MathF.Ceiling(width), (int)MathF.Ceiling(panel.Height / layout.UiScale)), dock: true,
                opacity: layout.Overlay ? EditorTheme.OverlayOpacity : 1);
            Draw.Rect(0, EditorTheme.Header - 1, width, 1, EditorTheme.Border);
            int titleWidth = WorkspacePinButton(width).X - 8;
            Text(Trim(title, titleWidth, EditorTheme.Group), 6, 5, EditorTheme.Text, EditorTheme.Group);
            var titleHit = new Rectangle(6, 0, titleWidth, EditorTheme.Header);
            if (PointOver(titleHit) && Fit(title, titleWidth, EditorTheme.Group) < title.Length) TooltipAt(titleHit, title);
            IconButton(WorkspacePinButton(width), EditorIcon.Pin, pinned ? L("Unpin panel") : L("Pin panel"), pinned);
            WindowClose(WorkspaceCloseButton(width), L("Hide panel"));
        });
    }

    private void PanelAt(GraphicsDevice graphics, EditorLayout layout, Rectangle panel, Action<float> render, SamplerState? sampler = null, Rectangle? clipTo = null)
    {
        Rectangle clip = Rectangle.Intersect(captureBounds ?? layout.Frame, panel);
        if (clipTo is { } mask) clip = Rectangle.Intersect(clip, mask);
        if (clip.Width <= 0 || clip.Height <= 0)
            return;

        Rectangle viewport = clip;
        if (captureBounds is { } capture) viewport.Offset(-capture.X, -capture.Y);
        graphics.Viewport = new Viewport(viewport);
        surfaceFrame = layout.Frame;
        hoverPanel = panel;
        hoverClip = clip;
        hoverPanel.Offset(captureShift);
        hoverClip.Offset(captureShift);
        hoverClip = Rectangle.Intersect(layout.Frame, hoverClip);
        hoverScale = layout.UiScale;
        Vector2 offset = (panel.Location - clip.Location).ToVector2();
        panelTransform = Matrix.CreateScale(layout.UiScale) * Matrix.CreateTranslation(new Vector3(offset, 0));
        panelSampler = sampler;
        Begin(panelTransform, sampler);
        try
        {
            float width = panel.Width / layout.UiScale;
            render(width);
        }
        finally
        {
            Draw.SpriteBatch.End();
        }
    }

    private static void RenderGrid(GraphicsDevice graphics, ViewCoordinates view, bool grid, Point? hover, Point? selected)
    {
        Rectangle clip = view.Content;
        if (clip.Width <= 0 || clip.Height <= 0)
            return;
        Vector2 a = view.WorldAtBuffer(view.BufferAt(new Vector2(clip.Left, clip.Top)));
        Vector2 b = view.WorldAtBuffer(view.BufferAt(new Vector2(clip.Right, clip.Bottom)));
        Vector2 c = view.WorldAtBuffer(view.BufferAt(new Vector2(clip.Left, clip.Bottom)));
        Vector2 d = view.WorldAtBuffer(view.BufferAt(new Vector2(clip.Right, clip.Top)));
        Point min = MapInspection.WorldToTile(Vector2.Min(Vector2.Min(a, b), Vector2.Min(c, d)));
        Point max = MapInspection.WorldToTile(Vector2.Max(Vector2.Max(a, b), Vector2.Max(c, d)));

        graphics.Viewport = new Viewport(clip);
        Begin(Matrix.CreateTranslation(-clip.X, -clip.Y, 0));
        try
        {
            if (grid)
            {
                Color line = Color.White * 0.20f;
                for (int x = min.X; x <= max.X; x++)
                    Edge(view, new Point(x, min.Y), new Point(x, max.Y + 1), line);
                for (int y = min.Y; y <= max.Y; y++)
                    Edge(view, new Point(min.X, y), new Point(max.X + 1, y), line);
            }
            if (selected is { } pinned)
                Outline(view, pinned, new Color(255, 207, 113));
            if (hover is { } current)
                Outline(view, current, Accent);
        }
        finally
        {
            Draw.SpriteBatch.End();
        }
    }

    private static void Outline(ViewCoordinates view, Point tile, Color color)
    {
        Point right = tile + new Point(1, 0);
        Point bottom = tile + new Point(0, 1);
        Point corner = tile + new Point(1, 1);
        Edge(view, tile, right, color);
        Edge(view, tile, bottom, color);
        Edge(view, right, corner, color);
        Edge(view, bottom, corner, color);
    }

    private static void Edge(ViewCoordinates view, Point a, Point b, Color color)
    {
        Vector2 start = view.GridVertex(MapInspection.TileToWorld(a));
        Vector2 end = view.GridVertex(MapInspection.TileToWorld(b));
        Draw.Line(start, end, color, 1);
    }

    private static void Begin(Matrix matrix, SamplerState? sampler = null, RasterizerState? rasterizer = null) => Draw.SpriteBatch.Begin(SpriteSortMode.Deferred,
        BlendState.AlphaBlend, sampler ?? SamplerState.LinearClamp, DepthStencilState.None,
        rasterizer ?? RasterizerState.CullNone, null, matrix);

    private void Button(Rectangle rect, string label, bool active, bool enabled = true, string? identity = null,
        UiTextAlignment alignment = UiTextAlignment.Center, EditorIcon? trailingIcon = null,
        EditorIcon? leadingIcon = null, Color? leadingInk = null, float font = EditorTheme.Body, TooltipHint? hint = null)
    {
        if (enabled) HoverControl(rect);
        bool over = PointOver(rect);
        float scale = DrawControlSurface(rect, active, enabled, identity: identity ?? label, followsBinding: identity != null);
        Color ink = ControlColor(rect, "button-ink", active ? Accent : enabled ? EditorTheme.Text : EditorTheme.Disabled,
            .12f, identity ?? label, identity != null);
        Rectangle content = rect;
        content.Inflate(-Math.Min(4, rect.Width / 6), 0);
        if (leadingIcon is { } startIcon)
        {
            const int iconSlot = 17;
            EditorIcons.DrawAt(startIcon, ControlPosition(rect, new(content.X + iconSlot * .5f, content.Y + content.Height * .5f), scale),
                (enabled ? leadingInk ?? Accent : EditorTheme.Disabled) * chromeOpacity, size: EditorTheme.IconSize * scale);
            content.X += iconSlot;
            content.Width -= iconSlot;
        }
        if (trailingIcon is { } icon)
        {
            const int iconSlot = 13;
            EditorIcons.DrawAt(icon, ControlPosition(rect, new(content.Right - iconSlot * .5f, content.Y + content.Height * .5f), scale),
                (enabled ? Muted : EditorTheme.Disabled) * chromeOpacity, size: 9 * scale);
            content.Width -= iconSlot;
        }
        string caption = DrawControlLabel(content, label, ink * chromeOpacity, font, alignment, rect, scale);
        if (over && caption != label) TooltipAt(rect, hint ?? new TooltipHint(label));
    }

    private static string DrawControlLabel(Rectangle content, string value, Color ink, float font,
        UiTextAlignment alignment = UiTextAlignment.Center, Rectangle control = default, float scale = 1)
    {
        if (value.Length == 0 || content.Width <= 0) return "";
        string caption = Trim(value, content.Width, font);
        if (Fit(caption, content.Width, font) < caption.Length) return "";
        Vector2 origin = ControlPosition(control, UiTypography.AlignedOrigin(caption, content, font, alignment), scale);
        Text(caption, origin.X, origin.Y, ink, font * scale);
        return caption;
    }

    private static void Text(string value, float x, float y, Color color, float scale = 0.21f) =>
        UiTypography.Write(value, x, y, color, scale);

    private static Point Local(EditorLayout layout, Rectangle panel, Vector2 pixel) => layout.Local(panel, pixel);
}

