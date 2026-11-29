using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace Celeste.Mod.LiveMapEditor;

internal sealed class RuntimeVariables
{
    private sealed class Watches
    {
        public HashSet<string> Flags { get; } = new(StringComparer.Ordinal);
        public HashSet<string> Channels { get; } = new(StringComparer.Ordinal);
    }

    public readonly record struct Row(string Name, string Value, bool Pinned, bool Writable);
    private readonly ConditionalWeakTable<Session, Watches> watches = new();
    private readonly HashSet<string> pinnedFlags = new(StringComparer.Ordinal);
    private readonly HashSet<string> pinnedChannels = new(StringComparer.Ordinal);
    private AuspiciousChannels? channels;
    private Session? session;

    public bool ChannelAvailable => channels != null;

    public void Bind(Session target)
    {
        session = target;
        channels = AuspiciousChannels.Connect();
    }

    public void Unbind()
    {
        session = null;
        channels = null;
    }

    public string[] Names(bool channel, string query)
    {
        if (session is not { } current || channel && channels == null) return [];
        Watches observed = watches.GetOrCreateValue(current);
        var pinned = channel ? pinnedChannels : pinnedFlags;
        if (!channel) observed.Flags.UnionWith(current.Flags);
        var names = channel ? observed.Channels.Concat(channels!.Names()) : observed.Flags;
        return names.Concat(pinned).Distinct(StringComparer.Ordinal)
            .Where(name => name.Contains(query, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(pinned.Contains).ThenBy(name => name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(name => name, StringComparer.Ordinal).ToArray();
    }

    public Row Read(bool channel, string name)
    {
        if (channel)
        {
            string value = channels?.Value(name) is { } actual ? actual.ToString("G17", CultureInfo.InvariantCulture) : "—";
            return new(name, value, pinnedChannels.Contains(name), channels?.Writable(name) == true);
        }
        bool alias = channels != null && name.StartsWith('@');
        bool active = alias && session?.Flags.Contains(name) != true
            ? channels?.Value(name[1..]) is double number && number != 0
            : session?.GetFlag(name) == true;
        return new(name, active ? "True" : "False", pinnedFlags.Contains(name), session != null && !alias);
    }

    public string? Watch(bool channel, string text)
    {
        if (session == null) return "No active session.";
        string name = channel ? string.Concat(text.Where(c => !char.IsWhiteSpace(c))) : text.Trim();
        if (name.Length is 0 or > 128 || name.Any(char.IsControl)) return "Enter a variable name (1–128 characters).";
        if (channel && channels?.Writable(name) != true && channels?.Value(name) == null)
            return "Enter a writable channel name or an existing channel.";
        var observed = watches.GetOrCreateValue(session);
        (channel ? observed.Channels : observed.Flags).Add(name);
        return null;
    }

    public void Pin(bool channel, string name)
    {
        var pinned = channel ? pinnedChannels : pinnedFlags;
        if (!pinned.Remove(name)) pinned.Add(name);
    }

    public void ToggleFlag(string name)
    {
        if (session is { } current && Read(false, name) is { Writable: true } row)
        {
            watches.GetOrCreateValue(current).Flags.Add(name);
            current.SetFlag(name, row.Value == "False");
        }
    }

    public string? SetChannel(string name, string text)
    {
        if (channels == null || !channels.Writable(name)) return "This channel is read-only.";
        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) || !double.IsFinite(value))
            return "Enter a finite number.";
        return channels.Write(name, value);
    }
}

internal sealed class AuspiciousChannels(FieldInfo state, Func<string, double> read, Action<string, double, bool> write,
    Func<string, bool> clean)
{
    public static AuspiciousChannels? Connect()
    {
        var module = Everest.Modules.FirstOrDefault(entry => entry.Metadata.Name.Equals("auspicioushelper", StringComparison.OrdinalIgnoreCase));
        if (module == null) return null;
        const BindingFlags access = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        try
        {
            Type? type = module.GetType().Assembly.GetType("Celeste.Mod.auspicioushelper.ChannelState");
            if (type?.GetField("state", access) is { } state && typeof(IDictionary).IsAssignableFrom(state.FieldType) &&
                type.GetMethod("readChannel", access, [typeof(string)]) is { } read &&
                type.GetMethod("SetChannel", access, [typeof(string), typeof(double), typeof(bool)]) is { } write &&
                type.GetMethod("checkClean", access, [typeof(string)]) is { } clean)
                return new(state, read.CreateDelegate<Func<string, double>>(),
                    write.CreateDelegate<Action<string, double, bool>>(), clean.CreateDelegate<Func<string, bool>>());
            Logger.Log(LogLevel.Warn, "LiveMapEditor", "AuspiciousHelper ChannelState API is unavailable.");
        }
        catch (Exception error)
        { Logger.Log(LogLevel.Warn, "LiveMapEditor", "AuspiciousHelper ChannelState: " + error.GetBaseException().Message); }
        return null;
    }

    private IDictionary? State => state.GetValue(null) as IDictionary;
    public string[] Names() => State?.Keys.OfType<string>().ToArray() ?? [];
    // Reading an unknown name through the Helper would initialize it. Only sample native entries.
    public double? Value(string name) => State?.Contains(name) == true ? read(name) : null;
    public bool Writable(string name) => name.Length > 0 && !name.StartsWith("SD_", StringComparison.Ordinal) && clean(name) &&
        (name.Length > 1 || name[0] is not ('$' or '#' or '?'));

    public string? Write(string name, double value)
    {
        if (name[0] == '$' && value is not (0 or 1)) return "Flag channels accept only 0 or 1.";
        if (name[0] == '#' && (value != Math.Truncate(value) || value is < int.MinValue or > int.MaxValue))
            return "Counter channels require a 32-bit integer.";
        if (name[0] == '?')
        {
            if (!float.IsFinite((float)value)) return "Slider value is outside the single-precision range.";
            value = (float)value;
        }
        // Keep the Helper's native trackers and Session bridges active.
        try { write(name, value, false); return null; }
        catch (Exception error) { return "Channel update failed: " + error.GetBaseException().Message; }
    }
}
