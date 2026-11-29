using Microsoft.Xna.Framework;

namespace Celeste.Mod.LiveMapEditor;

// Catalog and inspection state live here so a future definition provider can
// populate the browser without depending on the input, camera or overlay.
internal sealed class MapInspection
{
    public const int TileSize = 8;
    public const int ForegroundTiles = 0, ForegroundDecals = 1, BackgroundTiles = 2, Stylegrounds = 3,
        Entities = 4, Triggers = 5, BackgroundDecals = 6;
    public static IReadOnlyList<string> Categories { get; } =
        Array.AsReadOnly(new[] { "FG Tiles", "FG Decals", "BG Tiles", "Stylegrounds", "Entities", "Triggers", "BG Decals" });
    public static IReadOnlyList<int> SidebarOrder { get; } =
        Array.AsReadOnly(new[] { ForegroundTiles, BackgroundTiles, ForegroundDecals, BackgroundDecals, Stylegrounds, Entities, Triggers });

    public int Category { get; set; }
    public bool IsDecal => Category is ForegroundDecals or BackgroundDecals;
    public bool IsObject => Category is Entities or Triggers;
    public Point? SelectedTile { get; set; }

    public static Point WorldToTile(Vector2 world) => new(
        (int)MathF.Floor(world.X / TileSize),
        (int)MathF.Floor(world.Y / TileSize));

    public static Vector2 TileToWorld(Point tile) =>
        new(tile.X * (float)TileSize, tile.Y * (float)TileSize);
}
