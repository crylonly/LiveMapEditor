using System.IO.Compression;
using System.Text;

namespace Celeste.Mod.LiveMapEditor;

internal enum LoennKind { Styleground, Entity, Trigger }
internal sealed record LoennSource(string Owner, string Path, string Text)
{
    private string? normalized;
    public string Normalized => normalized ??= LoennSyntax.Normalize(Text);
}
internal sealed record LoennPlugin(LoennKind Kind, LoennSource Source);

internal sealed class LoennResources
{
    private const int ModuleLimit = 512 * 1024;
    private readonly Dictionary<(string Owner, string Path), LoennSource> own = new();
    private readonly Dictionary<string, List<LoennSource>> paths = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<(string Owner, string Locale, string Key), string> localization = new();
    private readonly string locale = (Settings.Instance.Language ?? "english").ToLowerInvariant() switch
    {
        "english" => "en_gb", "schinese" or "simplified_chinese" => "zh_cn", "japanese" => "ja_jp",
        "french" => "fr_fr", "german" => "de_de", "russian" => "ru_ru", "italian" => "it_it",
        "korean" => "ko_kr", "brazilianportuguese" => "pt_br", "spanish" => "es_es",
        string name => name
    };

    public string? Language(string owner, string key) =>
        localization.GetValueOrDefault((owner, locale, key)) ??
        localization.GetValueOrDefault((owner, "en_gb", key)) ??
        localization.GetValueOrDefault(("Celeste", locale, key)) ??
        localization.GetValueOrDefault(("Celeste", "en_gb", key));

    public List<LoennPlugin> Plugins { get; } = [];
    public List<string> Diagnostics { get; } = [];
    private readonly HashSet<string> names = new(StringComparer.OrdinalIgnoreCase) { "Celeste", "Everest" };
    private readonly Dictionary<string, string> canonical = new(StringComparer.OrdinalIgnoreCase) { ["Celeste"] = "Celeste" };
    public bool HasMod(string name) => names.Contains(name);

    public static (string Name, string? Archive, string? Folder)[] Installed() =>
        Everest.Modules.Select(module => module.Metadata)
            .Concat(Everest.Content.Mods.Select(content => content.Mod).OfType<EverestModuleMetadata>())
            .Where(meta => meta.PathArchive != null || meta.PathDirectory != null)
            .Select(meta => (meta.Name, (string?)meta.PathArchive, (string?)meta.PathDirectory))
            .Distinct()
            .ToArray();

    public LoennResources(IEnumerable<(string Name, string? Archive, string? Folder)> mods)
    {
        var assembly = typeof(LoennResources).Assembly;
        foreach (string resource in assembly.GetManifestResourceNames())
        {
            string key = resource.Replace('\\', '/');
            if (!key.StartsWith("Loenn/", StringComparison.Ordinal) || key.EndsWith("bootstrap.lua", StringComparison.Ordinal))
                continue;
            using Stream stream = assembly.GetManifestResourceStream(resource)!;
            if (IsLanguage(key)) ReadLanguage("Celeste", key, stream);
            else Read("Celeste", key, stream);
        }
        Plugins.Add(new LoennPlugin(LoennKind.Styleground, own[("Celeste", "parallax.lua")]));
        var seen = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, archive, folder) in mods)
        {
            names.Add(name);
            if ((archive ?? folder) is not string containerPath) continue;
            if (seen.TryGetValue(containerPath, out var existing))
            {
                canonical[name] = existing;
                continue;
            }
            seen[containerPath] = canonical[name] = name;
            try
            {
                if (!string.IsNullOrEmpty(archive) && File.Exists(archive))
                {
                    using var zip = ZipFile.OpenRead(archive);
                    foreach (ZipArchiveEntry entry in zip.Entries)
                    {
                        if (entry.Length > ModuleLimit || !(IsLoenn(entry.FullName) || IsLanguage(entry.FullName))) continue;
                        using Stream stream = entry.Open();
                        if (IsLanguage(entry.FullName)) ReadLanguage(name, entry.FullName, stream);
                        else Read(name, entry.FullName, stream);
                    }
                }
                else if (!string.IsNullOrEmpty(folder) && Directory.Exists(folder))
                {
                    string? loenn = Directory.EnumerateDirectories(folder).FirstOrDefault(path =>
                        Path.GetFileName(path).Equals("Loenn", StringComparison.OrdinalIgnoreCase) &&
                        !File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint));
                    if (loenn == null) continue;
                    var options = new EnumerationOptions
                    {
                        RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint
                    };
                    foreach (string file in Directory.EnumerateFiles(loenn, "*.*", options))
                    {
                        if (new FileInfo(file).Length > ModuleLimit) continue;
                        string path = Path.GetRelativePath(folder, file);
                        if (!(IsLoenn(path) || IsLanguage(path))) continue;
                        using Stream stream = File.OpenRead(file);
                        if (IsLanguage(path)) ReadLanguage(name, path, stream);
                        else Read(name, path, stream);
                    }
                }
            }
            catch (Exception error)
            {
                Diagnostics.Add($"{name}: {error.Message}");
            }
        }
    }

    public LoennSource? Find(string owner, string module)
    {
        if (module.Length == 0 || module.Length > 256 || module.Contains("..", StringComparison.Ordinal) ||
            module.StartsWith('/') || module.Contains('\\') || module.Contains(':'))
            return null;
        string path = module.EndsWith(".lua", StringComparison.OrdinalIgnoreCase) ? module[..^4] : module;
        owner = canonical.GetValueOrDefault(owner, owner);
        if (path.StartsWith("Loenn/", StringComparison.OrdinalIgnoreCase))
            path = path[6..];
        return Lookup(path) ?? Lookup(path.Replace('.', '/'));

        LoennSource? Lookup(string candidate)
        {
            candidate = (candidate + ".lua").ToLowerInvariant();
            if (own.TryGetValue((owner, candidate), out var preferred)) return preferred;
            if (own.TryGetValue(("Celeste", candidate), out var builtIn)) return builtIn;
            return paths.TryGetValue(candidate, out var choices) ? choices[^1] : null;
        }
    }

    private static bool IsLoenn(string path) => path.Replace('\\', '/').StartsWith("Loenn/", StringComparison.OrdinalIgnoreCase) &&
        path.EndsWith(".lua", StringComparison.OrdinalIgnoreCase);

    private static bool IsLanguage(string path) => path.Replace('\\', '/').StartsWith("Loenn/lang/", StringComparison.OrdinalIgnoreCase)
        && path.EndsWith(".lang", StringComparison.OrdinalIgnoreCase);

    private void ReadLanguage(string owner, string path, Stream stream)
    {
        string file = Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
        if (file != locale && file != "en_gb") return;
        using var reader = new StreamReader(stream, Encoding.UTF8);
        while (reader.ReadLine() is { } line)
        {
            int separator = line.IndexOf('=');
            if (separator <= 0 || line.TrimStart().StartsWith('#')) continue;
            string key = line[..separator].Trim();
            string value = line[(separator + 1)..].Trim();
            if (value.Length > 0 && value.Length <= 16384)
                localization[(owner, file, key)] = System.Text.RegularExpressions.Regex.Replace(value,
                    @"\\([nrts\\])", match => match.Value[1] switch
                    {
                        'n' => "\n", 'r' => "\r", 't' => "\t", 's' => " ", _ => "\\"
                    });
        }
    }

    private void Read(string owner, string path, Stream stream)
    {
        string relative = path.Replace('\\', '/')[6..];
        if (relative.Split('/').Any(part => part is "." or ".." or ""))
            return;
        using var reader = new StreamReader(stream, Encoding.UTF8);
        string text = reader.ReadToEnd();
        relative = relative.ToLowerInvariant();
        LoennSource source = new(owner, relative, text);
        if (!own.TryAdd((owner, relative), source))
            return;
        if (!paths.TryGetValue(relative, out var alternatives))
            paths[relative] = alternatives = [];
        alternatives.Add(source);
        if (relative.StartsWith("effects/", StringComparison.Ordinal)) Plugins.Add(new(LoennKind.Styleground, source));
        else if (relative.StartsWith("entities/", StringComparison.Ordinal)) Plugins.Add(new(LoennKind.Entity, source));
        else if (relative.StartsWith("triggers/", StringComparison.Ordinal)) Plugins.Add(new(LoennKind.Trigger, source));
    }
}
