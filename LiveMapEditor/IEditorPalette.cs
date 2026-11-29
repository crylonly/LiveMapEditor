using Microsoft.Xna.Framework;

namespace Celeste.Mod.LiveMapEditor;

internal interface IEditorPalette
{
    bool PaletteOpen { get; }
    bool SupportsAlpha { get; }
    string PaletteTitle { get; }
    ColorDrag Picking { get; }
    Color Swatch { get; }
    float Hue { get; }
    float Saturation { get; }
    float Brightness { get; }
    void ClosePalette();
    void StartColorDrag(ColorDrag control);
    void PickColor(Vector2 fraction);
    void EndColorDrag();
    void CancelColorDrag();
    void RefreshPalette(Color previous);
    void Focus(string name);
    string Field(string name);
    string FieldCaption(string name, string placeholder = "");
    bool EditingField(string name);
}
