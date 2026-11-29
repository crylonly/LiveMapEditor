using System.Globalization;
using Microsoft.Xna.Framework;
using Monocle;

namespace Celeste.Mod.LiveMapEditor;

internal enum ColorDrag { None, SaturationValue, Hue, Alpha }

internal sealed partial class DecalEditor
{
    public bool SupportsAlpha => true;
    public string PaletteTitle => L("Decal color");
    public bool PaletteOpen { get; private set; }
    public ColorDrag Picking { get; private set; }
    public float Hue { get; private set; }
    public float Saturation { get; private set; }
    public float Brightness { get; private set; }
    public Color Swatch => InspectorDecals.FirstOrDefault() is { } entry ? ReadColor(entry) : Color.White;
    public Action<Color>? ColorCommitted { get; set; }

    public void ApplyRecentColor(Color color)
    {
        AcceptText();
        PreviewSelection(entry => entry with { Color = Hex(color.R, color.G, color.B, color.A, color.A != 255) });
        FinishPreview();
        SyncPalette();
    }

    public void OpenPalette()
    {
        if (!HasInspectorDecal)
            return;
        AcceptText();
        PaletteOpen = true;
        SyncPalette();
    }

    public void ClosePalette()
    {
        if (!PaletteOpen)
            return;
        AcceptText();
        EndColorDrag();
        PaletteOpen = false;
    }

    public void StartColorDrag(ColorDrag control)
    {
        AcceptText();
        Picking = control;
    }

    public void PickColor(Vector2 fraction)
    {
        switch (Picking)
        {
            case ColorDrag.SaturationValue:
                Saturation = Math.Clamp(fraction.X, 0, 1);
                Brightness = 1 - Math.Clamp(fraction.Y, 0, 1);
                break;
            case ColorDrag.Hue:
                Hue = Math.Clamp(fraction.X, 0, 1);
                break;
            case ColorDrag.Alpha:
                byte alpha = (byte)MathF.Round(Math.Clamp(fraction.X, 0, 1) * 255);
                PreviewSelection(entry => entry with { Color = WithAlpha(entry, alpha) });
                return;
            default:
                return;
        }
        Color rgb = FromHsv(Hue, Saturation, Brightness);
        PreviewSelection(entry => entry with { Color = WithRgb(entry, rgb) });
    }

    public void CancelColorDrag()
    {
        Picking = ColorDrag.None;
        RevertPreview(syncPalette: true);
    }

    public void EndColorDrag()
    {
        Picking = ColorDrag.None;
        FinishPreview();
    }

    private void PreviewSelection(Func<DecalEntry, DecalEntry> edit)
    {
        if (Placing && PresetDecal is { } draft)
        {
            placementColorBefore ??= draft;
            SetPlacement(edit(draft));
            return;
        }
        if (Room == null)
            return;
        DecalEntry[] next = Room.Decals.Select(entry => selected.Contains(entry.Id) && Editable(entry.Layer)
            ? edit(entry) : entry).ToArray();
        if (next.SequenceEqual(Room.Decals))
            return;
        DecalEntry[] before = Room.Decals;
        if (Apply(next))
            previewStart ??= before;
    }

    private void RevertPreview(bool syncPalette)
    {
        if (Placing && placementColorBefore is { } draft)
        {
            placementColorBefore = null;
            SetPlacement(draft);
            if (syncPalette) SyncPalette();
            return;
        }
        if (previewStart is not { } before)
            return;
        if (!Apply(before))
        {
            FinishPreview();
            return;
        }
        previewStart = null;
        if (syncPalette)
            SyncPalette();
    }

    private void FinishPreview()
    {
        if (placementColorBefore is { } draft)
        {
            placementColorBefore = null;
            if (Placing && PresetDecal is { } current && ReadColor(draft) != ReadColor(current))
                ColorCommitted?.Invoke(ReadColor(current));
        }
        if (previewStart is { } before && Room is { } room && Document?.Commit(room, before, room.Decals) == true)
        {
            Status = "Unsaved changes";
            DecalEntry? edited = Selected.FirstOrDefault(entry => before.Any(original => original.Id == entry.Id &&
                ReadColor(original) != ReadColor(entry)));
            if (edited != null) ColorCommitted?.Invoke(ReadColor(edited));
        }
        previewStart = null;
    }

    public void RefreshPalette(Color previous)
    {
        Color current = Swatch;
        if (previous.R != current.R || previous.G != current.G || previous.B != current.B)
            SyncPalette();
    }

    private void SyncPalette()
    {
        if (!PaletteOpen)
            return;
        Color c = Swatch;
        float r = c.R, g = c.G, b = c.B;
        float max = Math.Max(r, Math.Max(g, b));
        float delta = max - Math.Min(r, Math.Min(g, b));
        Brightness = max / 255f;
        Saturation = max == 0 ? 0 : delta / max;
        if (delta == 0)
            return;
        float sector = max == r ? (g - b) / delta : max == g ? 2 + (b - r) / delta : 4 + (r - g) / delta;
        Hue = (sector < 0 ? sector + 6 : sector) / 6;
    }

    public static Color FromHsv(float hue, float saturation, float brightness) =>
        FromHsv(HueRgb(hue), saturation, brightness);

    public static Vector3 HueRgb(float hue)
    {
        float h = (hue % 1) * 6;
        float middle = 1 - MathF.Abs(h % 2 - 1);
        return (int)h switch
        {
            0 => new(1, middle, 0), 1 => new(middle, 1, 0), 2 => new(0, 1, middle),
            3 => new(0, middle, 1), 4 => new(middle, 0, 1), _ => new(1, 0, middle)
        };
    }

    public static Color FromHsv(Vector3 hueRgb, float saturation, float brightness)
    {
        float chroma = brightness * saturation;
        float dark = brightness - chroma;
        Vector3 rgb = hueRgb * chroma + new Vector3(dark);
        return new Color(ToByte(rgb.X), ToByte(rgb.Y), ToByte(rgb.Z));
    }

    private static byte ToByte(float value) => (byte)MathF.Round(value * 255);
    private static Color ReadColor(DecalEntry entry) => Calc.HexToColorWithAlpha(entry.Color);
    private static string RgbText(Color c) => $"{c.R}, {c.G}, {c.B}";
    private static string Hex(byte r, byte g, byte b, byte a, bool includeAlpha) =>
        includeAlpha || a != 255 ? $"{r:X2}{g:X2}{b:X2}{a:X2}" : $"{r:X2}{g:X2}{b:X2}";

    private static string WithRgb(DecalEntry entry, Color rgb) =>
        Hex(rgb.R, rgb.G, rgb.B, ReadColor(entry).A, entry.Color.Length == 8);

    private static string WithAlpha(DecalEntry entry, byte alpha)
    {
        Color rgb = ReadColor(entry);
        return Hex(rgb.R, rgb.G, rgb.B, alpha, includeAlpha: true);
    }

    internal static bool TryRgb(string text, out Color color)
    {
        string[] parts = text.Split([',', ' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 3 && byte.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out byte r) &&
            byte.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out byte g) &&
            byte.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out byte b))
        {
            color = new Color(r, g, b);
            return true;
        }
        color = default;
        return false;
    }
}

