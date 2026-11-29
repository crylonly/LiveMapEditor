using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Element = Celeste.BinaryPacker.Element;

namespace Celeste.Mod.LiveMapEditor;

internal sealed class RecoveryStore(string baseDirectory)
{
    internal sealed record Receipt(string Map, string Source, string Checksum, DateTime Created);
    internal sealed record Point(Receipt Info, string File);
    internal sealed class Slot(string identity, string directory)
    {
        public readonly string Identity = identity, Directory = directory;
        public long Revision;
        public double Elapsed;
        public bool Offered;
        public Task<Point[]>? Scan;
    }

    private readonly Dictionary<MapDocument, Slot> slots = [];
    private Task<bool>? write;
    private Slot? writing;
    private Slot? active;
    private double elapsed;
    private bool requested;
    public Point[] Points { get; private set; } = [];
    public bool Open { get; private set; }
    public bool Expanded { get; set; }
    public int Offset { get; set; }
    public bool ConfirmDiscard { get; set; }
    public string Source { get; private set; } = "";
    public bool RequestList()
    {
        if (active is not { } slot) return false;
        requested = true;
        if (slot.Scan == null) slot.Scan = Task.Run(() => Scan(slot));
        return true;
    }

    public void Observe(Level level, MapDocument document)
    {
        string identity = $"{level.Session.Area.GetSID()}\n{(int)level.Session.Area.Mode}";
        if (!slots.TryGetValue(document, out var slot))
        {
            string key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity)));
            slots.Add(document, slot = new(identity, Path.Combine(baseDirectory, key)));
        }
        if (!ReferenceEquals(active, slot)) { Close(); active = slot; }
        Source = document.SourceFingerprint;
        if (!slot.Offered && slot.Scan == null)
            slot.Scan = Task.Run(() => Scan(slot));
    }

    public void Tick(MapDocument? document, double seconds, bool canCopy, bool canOffer, LiveMapEditorSettings settings, Action<string> status)
    {
        if (write?.IsCompleted == true)
        {
            try
            {
                if (write.GetAwaiter().GetResult()) status("Recovery point saved");
            }
            catch (Exception error)
            {
                if (writing != null) writing.Revision = -1;
                status("Auto save failed: " + error.GetBaseException().Message);
            }
            write = null;
            writing = null;
        }
        elapsed += seconds;
        if (active == null || document == null || !slots.TryGetValue(document, out var slot) || slot != active) return;
        if (canOffer && slot.Scan?.IsCompleted == true)
        {
            try
            {
                Points = slot.Scan.GetAwaiter().GetResult();
                Open = requested || Points.Length > 0 && !document.Dirty && !document.CanUndo;
            }
            catch (Exception error) { status("Recovery unavailable: " + error.GetBaseException().Message); }
            slot.Scan = null;
            slot.Offered = true;
            requested = false;
        }
        if (settings.AutoSave && slot.Elapsed == 0) slot.Elapsed = elapsed;
        if (!settings.AutoSave || !canCopy || Open || !document.Dirty || slot.Revision == document.Revision ||
            write != null || elapsed - slot.Elapsed < Math.Clamp(settings.AutoSaveMinutes, 1, 120) * 60) return;
        slot.Elapsed = elapsed;
        try
        {
            Element snapshot = document.Snapshot();
            string source = document.SourceFingerprint;
            int count = Math.Clamp(settings.RecoveryPointCount, 1, 20);
            DateTime now = DateTime.UtcNow;
            writing = slot;
            slot.Revision = document.Revision;
            write = Task.Run(() => Write(slot, source, snapshot, now, count));
        }
        catch (Exception error) { status("Auto save failed: " + error.GetBaseException().Message); }
    }

    public void Close()
    {
        Open = Expanded = ConfirmDiscard = false;
        requested = false;
        Offset = 0;
        Points = [];
    }

    public Action Restore(MapDocument document, Point point, IEnumerable<string> rooms)
    {
        if (active == null || ReadPoint(active, Path.GetDirectoryName(point.File)!) is not { } verified ||
            verified.Info != point.Info || verified.Info.Source != document.SourceFingerprint)
            throw new InvalidDataException("Recovery point is damaged or the source chapter changed.");
        return document.Restore(verified.File, rooms);
    }

    public void CompleteRestore(MapDocument document)
    {
        slots[document].Revision = document.Revision;
        Close();
    }

    public void RetryRestore(MapDocument document) => slots[document].Offered = false;

    public void MarkSaved(MapDocument document)
    {
        if (slots.TryGetValue(document, out var slot)) WriteCutoff(slot, "exported", DateTime.UtcNow);
    }

    public void Discard()
    {
        if (active is { } slot)
        {
            DateTime cutoff = DateTime.UtcNow;
            WriteCutoff(slot, "discarded", cutoff);
            foreach (string folder in Enumerate(slot))
            {
                if (ReadPoint(slot, folder)?.Info.Created > cutoff) continue;
                if ((File.GetAttributes(folder) & FileAttributes.ReparsePoint) != 0) continue;
                File.Delete(Path.Combine(folder, "map.bin"));
                File.Delete(Path.Combine(folder, "manifest.json"));
                if (!Directory.EnumerateFileSystemEntries(folder).Any()) Directory.Delete(folder);
            }
        }
        Close();
    }

    private static void WriteCutoff(Slot slot, string name, DateTime time)
    {
        Directory.CreateDirectory(slot.Directory);
        string temporary = Path.Combine(slot.Directory, $".{Guid.NewGuid():N}.tmp");
        try
        {
            WriteFile(temporary, stream => JsonSerializer.Serialize(stream, time));
            File.Move(temporary, Path.Combine(slot.Directory, name + ".json"), overwrite: true);
        }
        finally { File.Delete(temporary); }
    }

    private static DateTime Cutoff(Slot slot)
    {
        DateTime Read(string name)
        {
            try
            {
                string path = Path.Combine(slot.Directory, name + ".json");
                return File.Exists(path) ? JsonSerializer.Deserialize<DateTime>(File.ReadAllBytes(path)) : default;
            }
            catch (JsonException) { return default; }
        }
        return new(Math.Max(Read("exported").Ticks, Read("discarded").Ticks), DateTimeKind.Utc);
    }

    private static Point[] Scan(Slot slot) => Directory.Exists(slot.Directory)
        ? ScanSince(slot, Cutoff(slot))
        : [];

    private static Point[] ScanSince(Slot slot, DateTime cutoff) =>
        Enumerate(slot).Select(folder => ReadPoint(slot, folder)).OfType<Point>()
            .Where(point => point.Info.Created > cutoff).OrderByDescending(point => point.Info.Created).ToArray();

    private static IEnumerable<string> Enumerate(Slot slot) =>
        Directory.EnumerateDirectories(slot.Directory, "point-*").OrderDescending(StringComparer.Ordinal);

    private static Point? ReadPoint(Slot slot, string path)
    {
        try
        {
            string file = Path.Combine(path, "map.bin");
            using var manifest = File.OpenRead(Path.Combine(path, "manifest.json"));
            if (manifest.Length > 65536 || JsonSerializer.Deserialize<Receipt>(manifest) is not { } info ||
                info.Map != slot.Identity || info.Checksum == null || info.Source == null) return null;
            using var map = File.OpenRead(file);
            if (map.Length is < 16 or > 268435456) return null;
            string checksum = Convert.ToHexString(SHA256.HashData(map));
            return checksum == info.Checksum ? new(info, file) : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }

    private static bool Write(Slot slot, string source, Element snapshot, DateTime now, int limit)
    {
        Directory.CreateDirectory(slot.Directory);
        string id = Guid.NewGuid().ToString("N");
        string staged = Path.Combine(slot.Directory, ".pending-" + id);
        Directory.CreateDirectory(staged);
        try
        {
            string file = Path.Combine(staged, "map.bin");
            WriteFile(file, stream => MapBinary.Write(stream, snapshot));
            string checksum;
            using (var stream = File.OpenRead(file)) checksum = Convert.ToHexString(SHA256.HashData(stream));
            if (now <= Cutoff(slot) || Scan(slot).FirstOrDefault(point =>
                point.Info.Source == source)?.Info.Checksum == checksum)
                return false;
            WriteFile(Path.Combine(staged, "manifest.json"),
                stream => JsonSerializer.Serialize(stream, new Receipt(slot.Identity, source, checksum, now)));
            Directory.Move(staged, Path.Combine(slot.Directory, $"point-{now:yyyyMMddHHmmssfffffff}-{id}"));
            var valid = Enumerate(slot).Where(folder => ReadPoint(slot, folder) != null).Skip(limit);
            foreach (string folder in valid)
            {
                if ((File.GetAttributes(folder) & FileAttributes.ReparsePoint) != 0) continue;
                File.Delete(Path.Combine(folder, "map.bin"));
                File.Delete(Path.Combine(folder, "manifest.json"));
                if (!Directory.EnumerateFileSystemEntries(folder).Any()) Directory.Delete(folder);
            }
            return true;
        }
        finally
        {
            if (Directory.Exists(staged)) Directory.Delete(staged, recursive: true);
        }
    }

    private static void WriteFile(string file, Action<FileStream> write)
    {
        using FileStream stream = new(file, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        write(stream);
        stream.Flush(flushToDisk: true);
    }
}
