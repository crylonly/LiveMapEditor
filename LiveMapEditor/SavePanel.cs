using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace Celeste.Mod.LiveMapEditor;

internal sealed partial class EditorOverlay
{
    private enum SaveView { Closed, Menu, Path, Confirm }
    private const string SaveField = "Save/Path";
    private SaveView saveView;
    private string savePath = "", saveError = "";
    private string? overwriteHash;
    public bool SavePopupOpen => saveView != SaveView.Closed;
    public bool CanUseSaveShortcut(DecalEditor editor) =>
        !ContextOpen && ActiveWindow(editor) is WindowMotion.None or WindowMotion.Environment or WindowMotion.Library;

    private static string SaveBinding(LiveMapEditorSettings settings, bool asCopy) =>
        string.Join(" / ", settings.MapSaveKey.Keys.Select(key => (asCopy ? "Ctrl+Shift+" : "Ctrl+") + key));

    public void SaveMap(DecalEditor editor, bool asCopy)
    {
        if (editor.Document is not { } document) return;
        EndInspectorNumber(cancel: false);
        FinishPropertyGizmo(cancel: false);
        FinishEdits();
        editor.FinishSaveEdits();
        string? failure = asCopy ? "" : editor.Save();
        if (failure != null) OpenSaveAs(editor, document.SuggestedSavePath(), failure);
    }

    private void OpenSaveAs(DecalEditor editor, string path, string reason)
    {
        ClosePopups(editor);
        savePath = path;
        saveError = reason;
        saveView = SaveView.Path;
        FocusSavePath(editor);
    }

    private void FocusSavePath(DecalEditor editor) =>
        editor.FocusExternal(SaveField, savePath, value => savePath = value, live: true);

    private void CloseSavePopup(DecalEditor editor)
    {
        if (editor.EditingField(SaveField)) editor.CancelText();
        saveView = SaveView.Closed;
        overwriteHash = null;
    }

    private Rectangle SaveBox(EditorLayout layout)
    {
        int width = (int)(layout.Frame.Width / layout.UiScale);
        int height = (int)(layout.Frame.Height / layout.UiScale);
        int panel = Math.Min(330, Math.Max(1, width - 12));
        int boxHeight = saveView == SaveView.Menu ? 60 : 116;
        return new((width - panel) / 2, Math.Max(2, (height - boxHeight) / 2), panel, boxHeight);
    }

    private static Rectangle SaveAction(Rectangle box, bool right) => new(
        right ? box.Center.X + 3 : box.X + 8, box.Bottom - 28, Math.Max(1, (box.Width - 22) / 2), 20);
    private static Rectangle SavePathBox(Rectangle box) => new(box.X + 8, box.Y + 43, box.Width - 16, 20);

    private void DrawSavePopup(EditorLayout layout, DecalEditor editor)
    {
        Rectangle box = SaveBox(layout);
        UiSurface(box);
        if (saveView == SaveView.Menu)
        {
            Text(L("Save map"), box.X + 8, box.Y + 12, Accent, EditorTheme.Title);
            TooltipHint save = SaveHint("Save", false), saveAs = SaveHint("Save As", true);
            Button(SaveAction(box, false), save.Caption, false, hint: save);
            Button(SaveAction(box, true), saveAs.Caption, false, hint: saveAs);
            return;
        }
        bool confirming = saveView == SaveView.Confirm;
        Text(L(confirming ? "Replace existing file?" : "Save As"), box.X + 8, box.Y + 9, Accent, EditorTheme.Title);
        Text(L(confirming ? "Confirm the destination below." : "Path and file name (.bin)"), box.X + 8, box.Y + 28, Muted, EditorTheme.Small);
        Rectangle pathBox = SavePathBox(box);
        bool typing = editor.EditingField(SaveField);
        string caption = typing ? editor.FieldCaption(SaveField) : savePath;
        if (Fit(caption, pathBox.Width - 10, EditorTheme.Body) < caption.Length)
        {
            string reversed = new(caption.Reverse().ToArray());
            int count = Fit(reversed, pathBox.Width - 18, EditorTheme.Body);
            caption = "…" + caption[^count..];
            if (PointOver(pathBox)) TooltipAt(pathBox, savePath);
        }
        FieldBox(pathBox, caption, typing);
        if (saveError.Length > 0)
        {
            var message = new Rectangle(box.X + 8, box.Y + 64, box.Width - 16, 23);
            int y = message.Y;
            foreach (string line in WrapTooltip(saveError, message.Width, 2, EditorTheme.Small))
            { Text(line, message.X, y, EditorTheme.Warning, EditorTheme.Small); y += 10; }
            if (PointOver(message)) TooltipAt(message, saveError);
        }
        Button(SaveAction(box, false), L(confirming ? "Back" : "Cancel"), false);
        Button(SaveAction(box, true), L(confirming ? "Overwrite" : "Save"), false);
    }

    private TooltipHint SaveHint(string label, bool asCopy)
    {
        string shortcut = preferences == null ? "" : SaveBinding(preferences, asCopy);
        string description = L(label);
        return new(description, shortcut.Length == 0 ? null : F($"{description} · {shortcut}"));
    }

    private void InputSavePopup(EditorLayout layout, Vector2 pixel, EditorInput input, DecalEditor editor)
    {
        if (editor.Document is not { } document) { CloseSavePopup(editor); return; }
        Rectangle box = SaveBox(layout);
        Point point = Local(layout, layout.Frame, pixel);
        bool left = input.LeftPressed && SaveAction(box, false).Contains(point);
        bool right = input.LeftPressed && SaveAction(box, true).Contains(point);
        if (saveView == SaveView.Menu)
        {
            if (left || right)
            {
                CloseSavePopup(editor);
                SaveMap(editor, asCopy: right);
            }
            else if (input.Pressed(Keys.Escape) || input.RightPressed || input.LeftPressed && !box.Contains(point))
                CloseSavePopup(editor);
            return;
        }
        bool confirm = saveView == SaveView.Confirm;
        if (left || input.Pressed(Keys.Escape))
        {
            if (confirm)
            {
                saveView = SaveView.Path;
                overwriteHash = null;
                FocusSavePath(editor);
            }
            else CloseSavePopup(editor);
            return;
        }
        bool enter = input.Pressed(Keys.Enter);
        if (!confirm)
        {
            if (input.LeftPressed && SavePathBox(box).Contains(point)) FocusSavePath(editor);
            if (editor.EditingField(SaveField)) editor.UpdateText(input);
        }
        if (!right && !enter) return;
        editor.AcceptText();
        try
        {
            savePath = document.SaveAsPath(savePath);
            if (!confirm && (overwriteHash = MapSave.CurrentHash(savePath)) != null)
            {
                saveError = "";
                saveView = SaveView.Confirm;
                return;
            }
            if (editor.Save(savePath, overwriteHash) is not { } failure)
            {
                CloseSavePopup(editor);
                return;
            }
            saveError = failure;
        }
        catch (Exception error)
        {
            editor.Report("Save failed: " + error.Message);
            saveError = L(error.Message);
        }
        saveView = SaveView.Path;
        overwriteHash = null;
        FocusSavePath(editor);
    }
}
