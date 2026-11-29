using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace Celeste.Mod.LiveMapEditor;

internal sealed partial class EditorOverlay
{
    public RecoveryStore? Recovery { get; set; }
    public Action<RecoveryStore.Point>? RestoreRecovery { get; set; }
    private static Rectangle RecoveryBox(float width, float height) => new((int)(width - 236) / 2, (int)(height - 180) / 2, 236, 180);
    private static Rectangle RecoveryAction(Rectangle box, int slot) => new(box.X + 8 + 56 * slot, box.Bottom - 28, 53, 20);
    private static Rectangle RecoveryRow(Rectangle box, int row) => new(box.X + 8, box.Y + 60 + 20 * row, box.Width - 16, 18);

    private void DrawRecovery(EditorLayout layout)
    {
        if (Recovery is not { Open: true } recovery) return;
        Rectangle box = RecoveryBox(layout.Frame.Width / layout.UiScale, layout.Frame.Height / layout.UiScale);
        UiSurface(box);
        Text(L("Unsaved chapter edits"), box.X + 8, box.Y + 10, Accent, EditorTheme.Title);
        Text(L("Recover edits after an unexpected exit."), box.X + 8, box.Y + 30, Muted, EditorTheme.Small);
        Text(L("Ignore keeps recovery points for next time."), box.X + 8, box.Y + 43, Muted, EditorTheme.Small);
        if (recovery.Points.Length == 0)
            Text(L("No recovery points for this chapter."), box.X + 8, box.Y + 66, Muted, EditorTheme.Body);
        var scroll = RecoveryScroll(box, recovery);
        ClipUi(scroll.Content, () =>
        {
            for (int i = 0; i < scroll.Visible && scroll.First + i < recovery.Points.Length; i++)
            {
                var point = recovery.Points[scroll.First + i];
                bool compatible = point.Info.Source == recovery.Source;
                Button(ScrollRow(scroll, RecoveryRow(box, i)),
                    point.Info.Created.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss") + (compatible ? "" : L(" · Source changed")),
                    false, alignment: UiTextAlignment.Left);
            }
        });
        DrawScroll("Recovery points", scroll);
        Button(RecoveryAction(box, 0), L("Restore"), false, recovery.Points.Length != 0);
        Button(RecoveryAction(box, 1), recovery.Expanded ? L("Collapse") : L("View points"), recovery.Expanded, recovery.Points.Length != 0);
        Button(RecoveryAction(box, 2), L("Ignore"), false);
        Button(RecoveryAction(box, 3), recovery.ConfirmDiscard ? L("Confirm") : L("Discard"), recovery.ConfirmDiscard, recovery.Points.Length != 0);
        if (recovery.ConfirmDiscard)
            Text(L("Confirm discards these recovery points."), box.X + 8, box.Bottom - 41, EditorTheme.Warning, EditorTheme.Small);
    }

    private ScrollView RecoveryScroll(Rectangle box, RecoveryStore recovery) =>
        RowScroll("Recovery points", RecoveryRow(box, 0), 20, recovery.Expanded ? 4 : 1,
            recovery.Expanded ? recovery.Points.Length : 1, recovery.Offset);

    private void InputRecovery(EditorLayout layout, Vector2 pixel, EditorInput input, DecalEditor editor)
    {
        if (Recovery is not { Open: true } recovery) return;
        if (input.Pressed(Keys.Escape)) { recovery.Close(); return; }
        Rectangle box = RecoveryBox(layout.Frame.Width / layout.UiScale, layout.Frame.Height / layout.UiScale);
        Point local = Local(layout, layout.Frame, pixel);
        var scroll = RecoveryScroll(box, recovery);
        if (InputScroll("Recovery points", scroll, local, input, recovery.Offset, out int next, wheel: 1)) { recovery.Offset = next; return; }
        if (!input.LeftPressed) return;
        if (RecoveryAction(box, 2).Contains(local)) recovery.Close();
        else if (recovery.Points.Length == 0) return;
        else if (RecoveryAction(box, 0).Contains(local))
        {
            var latest = recovery.Points.FirstOrDefault(point => point.Info.Source == recovery.Source);
            if (latest == null) editor.Report("The source chapter changed; recovery was not applied.");
            else RestoreRecovery?.Invoke(latest);
        }
        else if (RecoveryAction(box, 1).Contains(local)) { recovery.Expanded = !recovery.Expanded; recovery.Offset = 0; }
        else if (RecoveryAction(box, 3).Contains(local))
        {
            if (!recovery.ConfirmDiscard) recovery.ConfirmDiscard = true;
            else
            {
                try { recovery.Discard(); }
                catch (IOException error) { editor.Report("Could not discard recovery: " + error.Message); }
                catch (UnauthorizedAccessException error) { editor.Report("Could not discard recovery: " + error.Message); }
            }
        }
        else if (recovery.Expanded)
        {
            for (int row = 0; scroll.Content.Contains(local) && row < scroll.Visible && scroll.First + row < recovery.Points.Length; row++)
                if (ScrollRow(scroll, RecoveryRow(box, row)).Contains(local))
                {
                    var point = recovery.Points[scroll.First + row];
                    if (point.Info.Source == recovery.Source) RestoreRecovery?.Invoke(point);
                    else editor.Report("This point belongs to an earlier version of the source chapter.");
                    break;
                }
        }
    }
}
