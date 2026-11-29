using Microsoft.Xna.Framework;

namespace Celeste.Mod.LiveMapEditor;

internal enum WorkspaceSide { Left, Right }

internal readonly record struct EditorLayout(Rectangle Frame, Rectangle World, float WorldScale, float UiScale,
    Rectangle Top, Rectangle Bottom, Rectangle Left, Rectangle Right, Rectangle LeftHeader, Rectangle RightHeader,
    bool LeftDocked, bool RightDocked, bool Overlay, Rectangle Shelf)
{
    public Rectangle ConstrainPopup(Rectangle proposed)
    {
        if (UiScale <= 0) return Rectangle.Empty;
        int width = (int)(Frame.Width / UiScale), height = (int)(Frame.Height / UiScale);
        proposed.Width = Math.Min(proposed.Width, width - 2);
        proposed.Height = Math.Min(proposed.Height, height - 2);
        proposed.X = Math.Clamp(proposed.X, 1, width - proposed.Width - 1);
        proposed.Y = Math.Clamp(proposed.Y, 1, height - proposed.Height - 1);
        return proposed;
    }

    public static EditorLayout Create(Rectangle frame, float progress, LiveMapEditorSettings? settings = null,
        WorkspaceSide front = WorkspaceSide.Left, float? leftMotion = null, float? rightMotion = null, float? shelfMotion = null)
    {
        if (frame.Width <= 0 || frame.Height <= 0)
            return default;

        float ui = Math.Min(frame.Width / 458f, frame.Height / 360f * Math.Clamp(settings?.UiScale ?? 100, 75, 135) / 100f);
        int Pixels(float units) => (int)MathF.Round(units * ui);
        float eased = progress * progress * (3 - 2 * progress);
        int topHeight = Math.Max(1, Pixels(EditorTheme.Toolbar));
        int bottomHeight = Math.Max(1, Pixels(EditorTheme.Footer));
        int headerHeight = Math.Max(1, Pixels(EditorTheme.Header));
        int leftWidth = Pixels(EditorTheme.LeftWidth), rightWidth = Pixels(EditorTheme.RightWidth);
        bool overlay = settings?.OverlayWorkspace == true;
        bool compact = frame.Width < 880 || frame.Height < 450;
        float leftVisible = leftMotion ?? (settings?.LeftPanelOpen == true ? 1 : 0);
        float rightVisible = rightMotion ?? (settings?.RightPanelOpen == true ? 1 : 0);
        float shelfVisible = shelfMotion ?? (settings?.ShelfOpen == true ? 1 : 0);
        bool leftRequested = leftVisible > 0;
        bool rightRequested = rightVisible > 0;
        bool showLeft = leftRequested && (!compact || !rightRequested || front == WorkspaceSide.Left);
        bool showRight = rightRequested && (!compact || !leftRequested || front == WorkspaceSide.Right);
        bool leftDock = showLeft && !overlay && !compact && settings?.LeftPanelPinned == true;
        bool rightDock = showRight && !overlay && !compact && settings?.RightPanelPinned == true;
        int topInset = (int)MathF.Round(topHeight * eased);
        int bottomInset = (int)MathF.Round(bottomHeight * eased);
        int leftInset = leftDock ? (int)MathF.Round(leftWidth * eased * leftVisible) : 0;
        int rightInset = rightDock ? (int)MathF.Round(rightWidth * eased * rightVisible) : 0;
        int shelfHeight = Math.Max(1, Pixels(EditorTheme.Shelf));
        int shelfExtent = (int)MathF.Round(shelfHeight * eased * shelfVisible);
        int shelfInset = settings?.ShelfDocked == true ? shelfExtent : 0;
        Rectangle available = new(frame.X + leftInset, frame.Y + topInset,
            frame.Width - leftInset - rightInset, frame.Height - topInset - bottomInset);
        Rectangle area = overlay ? new(frame.X, frame.Y, frame.Width, frame.Height - (shelfInset > 0 ? shelfInset + bottomInset : 0)) : available;
        if (!overlay) area.Height -= shelfInset;
        // Panels clip the native-size blit. The same source texel has the same
        // screen extent across workspace modes and shelf/pin changes.
        Rectangle world = area;

        Rectangle top = progress > 0 ? new(frame.X, frame.Y + topInset - topHeight, frame.Width, topHeight) : Rectangle.Empty;
        Rectangle bottom = progress > 0 ? new(frame.X, frame.Bottom - bottomInset, frame.Width, bottomHeight) : Rectangle.Empty;
        Rectangle shelf = shelfExtent > 0
            ? new(frame.X, bottom.Top - shelfExtent, frame.Width, shelfHeight) : Rectangle.Empty;
        Rectangle leftHeader = Rectangle.Empty, rightHeader = Rectangle.Empty;
        Rectangle left = Rectangle.Empty, right = Rectangle.Empty;
        if (progress > 0 && available.Height > headerHeight)
        {
            int gap = Pixels(4);
            if (showLeft)
            {
                int x = leftDock ? frame.X + leftInset - leftWidth :
                    frame.X + gap - Pixels(14 * (1 - eased * leftVisible));
                leftHeader = new(x, available.Y, leftWidth, headerHeight);
                left = new(x, leftHeader.Bottom, leftWidth, available.Height - headerHeight - shelfInset);
            }
            if (showRight)
            {
                int x = rightDock ? frame.Right - rightInset :
                    frame.Right - rightWidth - gap + Pixels(14 * (1 - eased * rightVisible));
                rightHeader = new(x, available.Y, rightWidth, headerHeight);
                right = new(x, rightHeader.Bottom, rightWidth, available.Height - headerHeight - shelfInset);
            }
        }
        float worldScale = !overlay && settings?.FitWorkspace == true && world.Width > 0 && world.Height > 0
            ? Math.Min((float)world.Width / frame.Width, (float)world.Height / frame.Height) : 1f;
        return new(frame, world, worldScale, ui, top, bottom, left, right, leftHeader, rightHeader, leftDock, rightDock, overlay, shelf);
    }

    public Point Local(Rectangle panel, Vector2 pixel)
    {
        Vector2 point = (pixel - panel.Location.ToVector2()) / UiScale;
        return new((int)MathF.Floor(point.X), (int)MathF.Floor(point.Y));
    }

    public static bool Contains(Rectangle bounds, Vector2 pixel) =>
        pixel.X >= bounds.Left && pixel.X < bounds.Right && pixel.Y >= bounds.Top && pixel.Y < bounds.Bottom;

    public bool ContainsPanel(Vector2 pixel) => Contains(Top, pixel) || Contains(Bottom, pixel) || Contains(Shelf, pixel)
        || Contains(Left, pixel) || Contains(Right, pixel) || Contains(LeftHeader, pixel) || Contains(RightHeader, pixel);

    public bool ContainsWorld(Vector2 pixel) => Contains(World, pixel) && !ContainsPanel(pixel);
}
