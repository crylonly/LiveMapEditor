using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Monocle;

namespace Celeste.Mod.LiveMapEditor;

internal sealed partial class EditorOverlay
{
    private bool chapterFocusedLastFrame;

    private static Rectangle ChapterFrame(EditorLayout layout, ChapterNavigator chapter, LiveMapEditorSettings config, bool large = true)
    {
        int width = (int)(layout.Frame.Width / layout.UiScale), height = (int)(layout.Frame.Height / layout.UiScale);
        var origin = Local(layout, layout.Frame, layout.World.Location.ToVector2());
        var end = Local(layout, layout.Frame, new Vector2(layout.World.Right, layout.World.Bottom));
        int miniWidth = Math.Min((end.X - origin.X) - 12, width * Math.Clamp(config.MinimapSize, 12, 40) / 100);
        int miniHeight = Math.Min(end.Y - origin.Y - 12, Math.Max(32, miniWidth * 2 / 3));
        Rectangle mini = new((config.MinimapCorner & 1) == 0 ? origin.X + 6 : end.X - 6 - miniWidth,
            config.MinimapCorner < 2 ? origin.Y + 6 : end.Y - 6 - miniHeight, miniWidth, miniHeight);
        return large ? new(17, 19 + (int)MathF.Round(8 * (1 - chapter.Progress)), width - 34, height - 38) : mini;
    }

    private static Rectangle ChapterCanvas(Rectangle box, bool large) => large
        ? new(box.X + 4, box.Y + 26, box.Width - 8, box.Height - 48)
        : new(box.X + 1, box.Y + 1, box.Width - 2, box.Height - 2);

    private static Rectangle ChapterButton(Rectangle box, int index) => new(box.X + 151 + index * 54, box.Y + 5, 51, 16);
    private static Rectangle ChapterSearch(Rectangle box) => new(box.X + 6, box.Y + 5, 141, 16);
    private static Rectangle ChapterClose(Rectangle box) => new(box.Right - 22, box.Y + 5, 16, 16);

    public string? InputChapter(EditorLayout layout, Level level, ChapterNavigator chapter, LiveMapEditorSettings settings,
        EditorInput input, DecalEditor document, Vector2 mouse, Action saveSettings)
    {
        if (!chapter.Focused) return null;
        bool typing = document.TypingIn("Chapter/");
        if (input.Pressed(Keys.Escape))
        {
            if (typing) document.CancelText();
            else chapter.SetFocus(false);
            return null;
        }
        bool find = typing && input.Pressed(Keys.Enter);
        if (typing) document.UpdateText(input);
        if (find) chapter.NextMatch();
        if (layout.UiScale <= 0 || chapter.Progress < .97f) return null;
        Rectangle box = ChapterFrame(layout, chapter, settings);
        Point p = Local(layout, layout.Frame, mouse);
        if (input.LeftPressed)
        {
            if (ChapterSearch(box).Contains(p))
            {
                if (!typing) document.FocusExternal("Chapter/Search", chapter.Search, chapter.Filter, live: true);
                return null;
            }
            if (typing) document.AcceptText();
            if (ChapterClose(box).Contains(p)) { chapter.SetFocus(false); return null; }
            if (ChapterButton(box, 0).Contains(p)) { chapter.NextMatch(); return null; }
            if (ChapterButton(box, 1).Contains(p)) { chapter.Locate(level.Session.Level); return null; }
            if (ChapterButton(box, 2).Contains(p)) { chapter.Overview(); return null; }
            if (ChapterButton(box, 3).Contains(p)) return level.Session.Level;
            if (ChapterButton(box, 4).Contains(p)) { settings.ShowMinimap = !settings.ShowMinimap; saveSettings(); return null; }
            if (ChapterButton(box, 5).Contains(p)) { settings.MinimapCorner = (settings.MinimapCorner + 1) % 4; saveSettings(); return null; }
            if (ChapterButton(box, 6).Contains(p)) { settings.MinimapSize = settings.MinimapSize >= 38 ? 12 : settings.MinimapSize + 4; saveSettings(); return null; }
            if (ChapterButton(box, 7).Contains(p)) { settings.MinimapOpacity = settings.MinimapOpacity >= 95 ? 25 : settings.MinimapOpacity + 15; saveSettings(); return null; }
        }
        return chapter.Interact(input, p, ChapterCanvas(box, large: true));
    }

    public void RenderChapter(EditorLayout layout, Level level, ChapterNavigator chapter, LiveMapEditorSettings settings,
        EditorInput input, DecalEditor document, Vector2 mouse)
    {
        if (layout.UiScale <= 0 || chapter.Rooms.Count == 0 || (!settings.ShowMinimap && !chapter.Capturing)) return;
        var device = Engine.Instance.GraphicsDevice;
        var original = device.Viewport;
        chapter.Refresh(device, level.Session.Level);
        bool cursorVisible = chapter.Capturing && input.Focused && EditorLayout.Contains(layout.Frame, mouse);
        if (chapterFocusedLastFrame && !chapter.Focused) ClearTooltip();
        chapterFocusedLastFrame = chapter.Focused;
        try
        {
            collectHover = false;
            if (settings.ShowMinimap && chapter.Progress < 1)
                DrawMap(large: false, Math.Clamp(settings.MinimapOpacity, 15, 100) / 100f * (1 - chapter.Progress));

            if (chapter.Progress > 0)
            {
                PanelAt(device, layout, layout.Frame, width =>
                    Draw.Rect(0, 0, width, layout.Frame.Height / layout.UiScale, Color.Black * (.58f * chapter.Progress)));
                hoverMouse = mouse;
                hoveredControl = null;
                collectHover = chapter.Focused && chapter.Progress >= .97f && cursorVisible;
                var frame = ChapterFrame(layout, chapter, settings);
                TransientUi(device, layout, chapterSurface, PhysicalBounds(layout, frame), chapter.Progress, () => DrawMap(large: true, 1));
                DrawHoverLights(device, layout, cursorVisible, worldAction: false);
            }
            else chapterSurface.Dispose();

            if (cursorVisible) RenderCursor(device, layout, mouse, Color.White);
        }
        finally { device.Viewport = original; }

        void DrawMap(bool large, float opacity)
        {
            Rectangle box = ChapterFrame(layout, chapter, settings, large);
            Rectangle canvas = ChapterCanvas(box, large);
            if (canvas.Width <= 0 || canvas.Height <= 0) return;
            var view = chapter.GetView(canvas, large);
            Point cursor = Local(layout, layout.Frame, mouse);
            string? hovered = collectHover && canvas.Contains(cursor) ? chapter.Hit(view, cursor) : null;
            PanelAt(device, layout, layout.Frame, width =>
            {
                UiSurface(box, opacity: opacity);
                if (!large) return;
                bool typing = document.EditingField("Chapter/Search");
                FieldBox(ChapterSearch(box), typing ? document.FieldCaption("Chapter/Search") :
                    chapter.Search.Length == 0 ? L("Search rooms") : chapter.Search, typing);
                string[] labels = [L("Next"), L("Locate"), L("Overview"), L("Reload"), settings.ShowMinimap ? L("Hide mini") : L("Show mini"),
                    L("Corner"), F($"Size {settings.MinimapSize}"), F($"Alpha {settings.MinimapOpacity}")];
                for (int i = 0; i < labels.Length; i++)
                    Button(ChapterButton(box, i), labels[i], false, i != 0 || chapter.Search.Length != 0);
                WindowClose(ChapterClose(box), L("Close chapter map"));
                string status = chapter.Status.Length > 0 ? Message(chapter.Status) : hovered ?? chapter.Selected ??
                    L("Double-click a room   ·   Middle/right drag   ·   Scroll to zoom");
                Text(Trim(status, box.Width - 12, .18f), box.X + 7, box.Bottom - 15, Muted, .18f);
            });
            PanelAt(device, layout, PhysicalBounds(layout, canvas), _ =>
            {
                foreach (var room in chapter.Rooms)
                {
                    Rectangle worldBox = view.Project(room.Data.Bounds);
                    if (!canvas.Intersects(worldBox)) continue;
                    var rect = new Rectangle(worldBox.X - canvas.X, worldBox.Y - canvas.Y, worldBox.Width, worldBox.Height);
                    bool current = room.Data.Name == level.Session.Level;
                    bool active = room.Data.Name == hovered || room.Data.Name == chapter.Selected;
                    if (chapter.Capturing && room.Data.Name == hovered) HoverControl(rect);
                    float roomAlpha = opacity * (large && !chapter.Matches(room.Data.Name) && !current ? .27f : 1);
                    if (room.Texture is { } texture) Draw.SpriteBatch.Draw(texture, rect, Color.White * roomAlpha);
                    else Draw.Rect(rect, Control * roomAlpha);
                    Draw.HollowRect(rect, (current ? Accent : active ? Color.Gold : Muted) * roomAlpha);
                    if (large && rect.Width >= 18 && rect.Height >= 9)
                        Text(Trim(room.Data.Name, rect.Width - 3, .14f), rect.X + 2, rect.Y + 1, Color.White * roomAlpha, .14f);
                }
                if (level.Tracker.GetEntity<Player>() is { Dead: false } player)
                {
                    Vector2 p = view.Project(player.Center) - canvas.Location.ToVector2();
                    Draw.Rect(p.X - 2, p.Y - 2, 5, 5, Color.Black * opacity);
                    Draw.Rect(p.X - 1, p.Y - 1, 3, 3, new Color(255, 223, 118) * opacity);
                }
            });
        }
    }
}
