using System.Text.RegularExpressions;
using Monocle;

namespace Celeste.Mod.LiveMapEditor;

internal sealed record DecalAsset(string Path, string Key, int Frames)
{
    public string Name => Frames > 1 ? Key[(Key.LastIndexOf('/') + 1)..] : Path[(Path.LastIndexOf('/') + 1)..];
    public string Folder => Path.Contains('/') ? Path[..Path.LastIndexOf('/')] : "";
}

internal sealed class DecalCatalog
{
    private readonly Dictionary<string, IReadOnlyList<MTexture>> previews = new(StringComparer.OrdinalIgnoreCase);
    public IReadOnlyList<DecalAsset> Assets { get; private set; } = [];

    public void Refresh()
    {
        previews.Clear();
        Assets = GFX.Game.Textures.Keys.Where(key => key.StartsWith("decals/", StringComparison.OrdinalIgnoreCase))
            .GroupBy(Normalize, StringComparer.OrdinalIgnoreCase)
            .Select(group =>
            {
                string key = group.Key;
                var frames = GFX.Game.GetAtlasSubtextures(key);
                // Lönn displays the actual atlas frame name. Celeste strips
                // its trailing frame number when it constructs the animation.
                string representative = group.OrderBy(frame => frame.Length)
                    .ThenBy(frame => frame, StringComparer.OrdinalIgnoreCase).First();
                return frames.Count > 0 ? new DecalAsset(representative[7..], key, frames.Count) : null;
            })
            .OfType<DecalAsset>().OrderBy(asset => asset.Path, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public MTexture? Thumbnail(DecalAsset asset) => Preview(asset, 0);

    public MTexture? Preview(DecalAsset asset, ulong tick)
    {
        if (!previews.TryGetValue(asset.Key, out var frames))
        {
            frames = GFX.Game.GetAtlasSubtextures(asset.Key);
            previews[asset.Key] = frames;
        }
        return frames.Count == 0 ? null : frames[(int)(tick % (uint)frames.Count)];
    }

    public DecalAsset? Resolve(string path)
    {
        string key = Normalize(path.StartsWith("decals/", StringComparison.OrdinalIgnoreCase) ? path : "decals/" + path);
        return Assets.FirstOrDefault(asset => asset.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
    }

    public static string Normalize(string path) =>
        Regex.Replace(path.Replace('\\', '/').Replace(".png", "", StringComparison.OrdinalIgnoreCase), "[0-9]+$", "");
}
