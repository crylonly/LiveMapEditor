using System.Security.Cryptography;
using Element = Celeste.BinaryPacker.Element;

namespace Celeste.Mod.LiveMapEditor;

internal sealed record MapSource(string VirtualPath, string? File, string? Blocked)
{
    public const string Unknown = "The loaded map source could not be verified.";
    public const string Conflict = "The source map changed on disk or Everest selected a different source.";
    private const string Vanilla = "Original Celeste maps are protected.";
    private const string MountedZip = "Everest keeps the loaded ZIP open and reuses its archive for assets.";

    public static MapSource Resolve(string loadingPath)
    {
        // Match Everest FileProxy's map lookup before considering the loose file.
        string directory = Path.GetDirectoryName(loadingPath) ?? "";
        string key = Path.Combine(directory, Path.GetFileNameWithoutExtension(loadingPath));
        string content = Everest.Content.PathContentOrig;
        if (key.StartsWith(content, StringComparison.Ordinal) && key.Length > content.Length)
            key = key[(content.Length + 1)..];
        key = key.Replace('\\', '/');
        if (Everest.Content.TryGet(key, out ModAsset? asset))
        {
            if (asset is ZipModAsset) return new(key, null, MountedZip);
            if (asset is FileSystemModAsset file && asset.Type == typeof(AssetTypeMap) &&
                asset.Source is FileSystemModContent folder && folder.Mod != null)
            {
                string path = Path.GetFullPath(file.Path);
                if (Path.GetExtension(path).Equals(".bin", StringComparison.OrdinalIgnoreCase) &&
                    MapSave.Within(path, folder.Path) && !MapSave.Protected(path))
                    return new(key, path, null);
            }
            return new(key, null, Unknown);
        }

        return new(key, null, MapSave.Protected(loadingPath) ? Vanilla : Unknown);
    }
}

internal static class MapSave
{
    public const string DestinationChanged = "The destination changed after it was selected. Check it before confirming again.";
    public static string ExportDirectory => Path.Combine(Everest.PathGame, "LiveMapEditor Exports");
    private static StringComparison PathComparison => OperatingSystem.IsWindows() ?
        StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    public static bool SamePath(string first, string second) => string.Equals(first, second, PathComparison);
    public static bool Within(string path, string directory) => Path.GetFullPath(path).StartsWith(
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory)) + Path.DirectorySeparatorChar, PathComparison);

    public static bool Protected(string path) => Within(path, Path.Combine(Everest.Content.PathContentOrig, "Maps"));

    public static string ExportPath(string input)
    {
        string path = Path.GetFullPath(input.Trim(), ExportDirectory);
        if (OperatingSystem.IsWindows() && (path.StartsWith(@"\\?\", StringComparison.Ordinal) ||
            path.StartsWith(@"\\.\", StringComparison.Ordinal)))
            throw new IOException("Use a regular drive or network path.");
        if (!Path.GetExtension(path).Equals(".bin", StringComparison.OrdinalIgnoreCase) ||
            path[Path.GetPathRoot(path)!.Length..].Contains(':'))
            throw new IOException("Enter a file path ending in .bin.");
        if (Protected(path))
            throw new IOException("Original Celeste maps are protected.");
        CheckPath(path);
        return path;
    }

    public static void CheckPath(string path)
    {
        for (string? part = path; part != null; part = Path.GetDirectoryName(part))
        {
            try
            {
                if ((File.GetAttributes(part) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("The destination uses a symbolic link or junction.");
            }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
        }
    }

    public static FileStream OpenGuarded(string path) =>
        new(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);

    public static string Hash(Stream stream) => Convert.ToHexString(SHA256.HashData(stream));

    public static string? CurrentHash(string path)
    {
        CheckPath(path);
        try
        {
            using var file = OpenGuarded(path);
            return Hash(file);
        }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
    }

    public static string Write(string path, Element map, string? expectedHash, string conflict, Action? verifySource = null)
    {
        CheckPath(path);
        string directory = Path.GetDirectoryName(path)!;
        if (expectedHash == null) Directory.CreateDirectory(directory);
        string staged = Path.Combine(directory, $".{Guid.NewGuid():N}.tmp");
        string? backupStage = null;
        try
        {
            using (FileStream stream = new(staged, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                MapBinary.Write(stream, map);
                stream.Flush(true);
            }
            Element? check = BinaryPacker.FromBinary(staged);
            if (check == null || check.Package != map.Package || !MapBinary.Equivalent(map, check))
                throw new InvalidDataException("The written map failed validation.");
            string writtenHash;
            using (var stagedFile = OpenGuarded(staged)) writtenHash = Hash(stagedFile);
            CheckPath(path);
            verifySource?.Invoke();
            if (expectedHash == null)
            {
                if (File.Exists(path)) throw new IOException(conflict);
                File.Move(staged, path, overwrite: false);
                return writtenHash;
            }

            if (!File.Exists(path)) throw new IOException(conflict);
            if ((File.GetAttributes(path) & FileAttributes.ReadOnly) != 0)
                throw new UnauthorizedAccessException("The destination file is read-only.");
            // A directory can permit renames even when the file itself denies writes.
            if (!OperatingSystem.IsWindows())
                using (File.Open(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete)) { }
            using var current = OpenGuarded(path);
            if (Hash(current) != expectedHash) throw new IOException(conflict);

            string backup = path + ".lme-original.bak";
            CheckPath(backup);
            if (!File.Exists(backup))
            {
                backupStage = Path.Combine(directory, $".{Guid.NewGuid():N}.tmp");
                using (FileStream stream = new(backupStage, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    current.Position = 0;
                    current.CopyTo(stream);
                    stream.Flush(true);
                }
                File.Move(backupStage, backup, overwrite: false);
            }
            if (CurrentHash(path) != expectedHash) throw new IOException(conflict);
            verifySource?.Invoke();
            Replace(staged, path, directory);
            return writtenHash;
        }
        finally
        {
            Clean(staged);
            if (backupStage != null) Clean(backupStage);
        }
    }

    private static void Replace(string staged, string path, string directory)
    {
        // Use a separate rollback file for the immediately preceding version.
        // Windows can move the old file before reporting a replacement failure.
        string previous = Path.Combine(directory, $".{Guid.NewGuid():N}.previous");
        try
        {
            File.Replace(staged, path, previous);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            if (File.Exists(previous))
            {
                try { File.Move(previous, path, overwrite: false); }
                catch (Exception rollbackError) when (rollbackError is IOException or UnauthorizedAccessException)
                {
                    throw new IOException(F($"The previous file was preserved at {previous}. {error.Message}"), error);
                }
            }
            throw;
        }
        Clean(previous);
    }

    private static void Clean(string path)
    {
        try { File.Delete(path); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Logger.Log(LogLevel.Warn, "LiveMapEditor", error.Message);
        }
    }
}
