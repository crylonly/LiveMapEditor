using Microsoft.Xna.Framework;

namespace Celeste.Mod.LiveMapEditor;

internal enum EditorPointerOwner { None, Chapter, Popup, Runtime, Panel, World }

internal sealed class EditorWorkspace
{
    private EditorPointerOwner captured;
    private EditorPointerOwner returnFocus = EditorPointerOwner.World;
    public bool Visible { get; private set; }
    public EditorPointerOwner Captured => captured;
    public EditorPointerOwner KeyboardFocus { get; private set; } = EditorPointerOwner.World;

    public void SetVisible(bool visible) => Visible = visible;

    public EditorLayout Layout(Rectangle frame, float progress, LiveMapEditorSettings settings, float left, float right, float shelf) =>
        EditorLayout.Create(frame, progress, settings,
            settings.PreferRightPanelInCompact ? WorkspaceSide.Right : WorkspaceSide.Left, left, right, shelf);

    public void Toggle(WorkspaceSide side, EditorLayout layout, LiveMapEditorSettings settings)
    {
        if (side == WorkspaceSide.Left)
        {
            settings.LeftPanelOpen = !settings.LeftPanelOpen || layout.Left.IsEmpty;
            settings.PreferRightPanelInCompact = !settings.LeftPanelOpen;
        }
        else
        {
            settings.RightPanelOpen = !settings.RightPanelOpen || layout.Right.IsEmpty;
            settings.PreferRightPanelInCompact = settings.RightPanelOpen;
        }
    }

    public EditorPointerOwner Route(EditorLayout layout, Vector2 pixel, bool chapter, bool popup, bool runtime)
    {
        if (captured != EditorPointerOwner.None) return captured;
        if (chapter) return EditorPointerOwner.Chapter;
        if (popup) return EditorPointerOwner.Popup;
        if (runtime) return EditorPointerOwner.Runtime;
        if (layout.ContainsPanel(pixel)) return EditorPointerOwner.Panel;
        return EditorPointerOwner.World;
    }

    public void UpdateCapture(EditorPointerOwner owner)
    {
        captured = owner;
        Focus(owner);
    }

    public void Focus(EditorPointerOwner owner)
    {
        if ((owner is EditorPointerOwner.Chapter or EditorPointerOwner.Popup or EditorPointerOwner.Runtime)
            && (KeyboardFocus is EditorPointerOwner.World or EditorPointerOwner.Panel))
            returnFocus = KeyboardFocus;
        KeyboardFocus = owner;
    }
    public void Release() => captured = EditorPointerOwner.None;

    public void RestoreFocus()
    {
        KeyboardFocus = returnFocus;
        returnFocus = EditorPointerOwner.World;
    }

    public void ResetFocus() => KeyboardFocus = returnFocus = EditorPointerOwner.World;
}
