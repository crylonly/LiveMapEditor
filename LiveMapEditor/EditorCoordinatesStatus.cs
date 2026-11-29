using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.Xna.Framework;
using Monocle;

namespace Celeste.Mod.LiveMapEditor;

internal sealed partial class EditorOverlay
{
    private enum CoordinateSource { Pointer, Object, Group }
    private readonly record struct StatusPoint(Vector2 World, Vector2 Screen, Point Tile, CoordinateSource Source);
    private Rectangle coordinateField;
    private string? fullCoordinates, lastCanvasCoordinates;
    private MapDocument? statusDocument;

    private StatusPoint? ReadStatusCoordinates(MapInspection map, DecalEditor decals, Vector2? pointer, Point? hover,
        ViewCoordinates? view)
    {
        if (statusDocument != decals.Document)
        {
            statusDocument = decals.Document;
            lastCanvasCoordinates = null;
        }
        if (view is not { } transform) return null;
        Vector2? world = pointer;
        var source = CoordinateSource.Pointer;
        if (map.IsDecal && !decals.Placing && decals.Selection.Count != 0)
        {
            source = decals.Selection.Count == 1 ? CoordinateSource.Object : CoordinateSource.Group;
            world = source == CoordinateSource.Object
                ? decals.ToWorld(decals.Selected.First().Position) : decals.TransformBounds()?.Center;
        }
        else if (map.IsObject && objects.Asset == null && objects.Selected is { } item)
        {
            source = objects.Selection.Count == 1 ? CoordinateSource.Object : CoordinateSource.Group;
            if (source == CoordinateSource.Object)
                world = objects.Origin + item.Position;
            else
            {
                Rectangle bounds = objects.Bounds(item);
                foreach (var other in objects.Items)
                    if (other.Key != item.Key && objects.Selection.Contains(other.Key))
                        bounds = Rectangle.Union(bounds, objects.Bounds(other));
                world = objects.Origin + new Vector2(bounds.Left + bounds.Width * .5f, bounds.Top + bounds.Height * .5f);
            }
        }
        return world is { } point
            ? new(point, Vector2.Transform(point, transform.WorldToBuffer),
                source == CoordinateSource.Pointer && hover is { } tile ? tile : MapInspection.WorldToTile(point), source)
            : null;
    }

    private void DrawCoordinateStatus(int x, float width, StatusPoint? point, float? zoom)
    {
        var icon = point?.Source switch
        {
            CoordinateSource.Object => EditorIcon.Entity,
            CoordinateSource.Group => EditorIcon.Rectangle,
            _ => EditorIcon.Select
        };
        string Pair(Vector2 value, string format) => $"{value.X.ToString(format, CultureInfo.InvariantCulture)}, {value.Y.ToString(format, CultureInfo.InvariantCulture)}";
        string coordinate = L("World —  |  Screen —");
        fullCoordinates = null;
        if (point is { } value)
        {
            var tile = value.Tile;
            string from = value.Source switch
            {
                CoordinateSource.Object => L("Object anchor"),
                CoordinateSource.Group => L("Selection center"),
                _ => L("Pointer")
            };
            coordinate = F($"World {Pair(value.World, "0.##")}  |  Screen {Pair(value.Screen, "0.##")}  |  Tile {tile.X}, {tile.Y}");
            fullCoordinates = F($"{from} · World {Pair(value.World, "R")} | Screen {Pair(value.Screen, "R")} | Tile {tile.X}, {tile.Y}");
            if (value.Source == CoordinateSource.Pointer) lastCanvasCoordinates = fullCoordinates;
        }
        coordinate = $"{zoom ?? 1:0.00}×  |  {coordinate}";
        int coordWidth = Math.Max(0, (int)width);
        coordinateField = new(x, 0, coordWidth, EditorTheme.Footer);
        if (coordWidth > 15)
        {
            EditorIcons.DrawAt(icon, new(x + 6, 10), Muted, size: 10);
            Text(Trim(coordinate, coordWidth - 15, EditorTheme.Small), x + 14, 6, Muted, EditorTheme.Small);
            if (PointOver(coordinateField))
            {
                fullCoordinates ??= lastCanvasCoordinates == null ? null : L("Last canvas position · ") + lastCanvasCoordinates;
                if (fullCoordinates is { } readout) TooltipAt(coordinateField, readout + L(" · Click to copy"));
            }
        }

    }

    [DllImport("SDL2", CallingConvention = CallingConvention.Cdecl)]
    private static extern int SDL_SetClipboardText([MarshalAs(UnmanagedType.LPUTF8Str)] string text);

    private static void CopyStatusCoordinates(string text, DecalEditor decals)
    {
        try
        {
            if (SDL_SetClipboardText(text) == 0) decals.QuietStatus("Coordinates copied");
            else decals.Report("Could not copy coordinates");
        }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException)
        {
            decals.Report("Clipboard unavailable in this FNA environment");
        }
    }
}
