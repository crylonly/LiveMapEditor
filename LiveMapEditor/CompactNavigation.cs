using Microsoft.Xna.Framework;
using Monocle;

namespace Celeste.Mod.LiveMapEditor;

internal readonly record struct CompactNavigation(int Width, int Count, int Top = 4)
{
    private const int Padding = 4, Height = 21;
    public int RowCount => Width - 2 * Padding >= Count * 12 ? 1 : 2;

    public Rectangle Cell(int index)
    {
        int split = (Count + 1) / 2;
        bool lower = RowCount > 1 && index >= split;
        int inRow = lower ? index - split : index;
        int count = RowCount == 1 ? Count : lower ? Count - split : split;
        int usable = Math.Max(1, Width - Padding * 2);
        int left = Padding + inRow * usable / count, right = Padding + (inRow + 1) * usable / count;
        return new(left, Top + (lower ? Height : 0), Math.Max(1, right - left), Height);
    }

    public float IconSize(Rectangle target) => Math.Clamp(target.Width - 4f, 6, 16);
}

internal sealed partial class EditorOverlay
{
    private UiTrack navigationIndicator;

    private void DrawNavigationItem(Rectangle box, EditorIcon icon, string label, bool selected, float size, float amount, int category)
    {
        bool hovered = PointOver(box);
        if (hovered) TooltipAt(box, label);
        string identity = $"Category/{category}";
        float scale = DrawControlSurface(box, selected, identity: identity, followsBinding: true, reveal: amount);
        Color ink = ControlColor(Rectangle.Empty, "navigation-ink",
            selected ? Accent : hovered ? Color.White : EditorTheme.Muted, .12f, identity);
        EditorIcons.DrawAt(icon, ControlPosition(box, new(box.Center.X, box.Center.Y - amount), scale), ink, size: size * scale);
    }

    private void DrawNavigationIndicator(CompactNavigation navigation, int selected, float amount)
    {
        float index = Step(ref navigationIndicator, selected, .17f, UiEase.Out);
        if (amount <= .1f) return;
        int a = Math.Clamp((int)MathF.Floor(index), 0, navigation.Count - 1);
        int b = Math.Min(navigation.Count - 1, a + 1);
        var left = navigation.Cell(a);
        var right = navigation.Cell(b);
        float t = Math.Clamp(index - a, 0, 1);
        float x = MathHelper.Lerp(left.Center.X, right.Center.X, t);
        float y = MathHelper.Lerp(left.Bottom - 2, right.Bottom - 2, t);
        int half = Math.Max(2, (int)MathF.Round(MathHelper.Lerp(left.Width, right.Width, t) * .24f));
        int center = (int)MathF.Round(x);
        Draw.Rect(new Rectangle(center - half, (int)MathF.Round(y), 2 * half, 1), Accent * Math.Clamp((amount - .1f) / .75f, 0, 1));
    }
}
