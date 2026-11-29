global using static Celeste.Mod.LiveMapEditor.UiText;

using System.Globalization;
using System.Text;

namespace Celeste.Mod.LiveMapEditor;

internal static class UiText
{
    private const string ChineseResource = "Languages/zh-CN.tsv";
    private static readonly Lazy<IReadOnlyDictionary<string, string>> DefaultChinese = new(LoadDefaultChinese);
    private static Lazy<IReadOnlyDictionary<string, string>> externalChinese = new(LoadExternalChinese);
    private static readonly string[] NoticePrefixes = ["Watching ", "Saved  ", "Invalid "];

    public static void ReloadLanguage() => externalChinese = new(LoadExternalChinese);

    // English source text is the lookup key and fallback. Format arguments are
    // passed separately so map names, asset paths and native values keep their spelling.
    public static string L(string english) =>
        EditorTheme.Settings?.Language == "zh-CN" ? TranslateChinese(english) ?? english : english;

    public static string F(FormattableString message)
    {
        string format = message.Format;
        object?[] arguments = message.GetArguments();
        if (EditorTheme.Settings?.Language == "zh-CN")
        {
            if (externalChinese.Value.TryGetValue(format, out string? custom))
            {
                try { return string.Format(CultureInfo.CurrentCulture, custom, arguments); }
                catch (FormatException) { /* An invalid custom format falls back to the default. */ }
            }
            format = DefaultChinese.Value.GetValueOrDefault(format, format);
        }
        return string.Format(CultureInfo.CurrentCulture, format, arguments);
    }

    private static string? TranslateChinese(string english) =>
        externalChinese.Value.GetValueOrDefault(english) ?? DefaultChinese.Value.GetValueOrDefault(english);

    // Some model notices are also used by save and recovery control flow. Keep
    // their original text until display, including any native diagnostic suffix.
    public static string Message(string english)
    {
        if (EditorTheme.Settings?.Language != "zh-CN") return english;
        if (TranslateChinese(english) is { } translated) return translated;
        foreach (string prefix in NoticePrefixes)
            if (english.StartsWith(prefix, StringComparison.Ordinal)) return L(prefix) + english[prefix.Length..];
        int separator = english.IndexOf(": ", StringComparison.Ordinal);
        if (separator < 0) return english;
        int suffix = separator + 2;
        return TranslateChinese(english[..suffix]) is { } label ? label + L(english[suffix..]) : english;
    }

    private static IReadOnlyDictionary<string, string> LoadDefaultChinese()
    {
        using Stream? stream = typeof(UiText).Assembly.GetManifestResourceStream(ChineseResource);
        if (stream == null) return new Dictionary<string, string>(StringComparer.Ordinal);
        using var reader = new StreamReader(stream);
        return ReadTranslations(reader);
    }

    private static IReadOnlyDictionary<string, string> LoadExternalChinese()
    {
        string path = Path.Combine(Everest.PathGame, "LiveMapEditor", ChineseResource);
        try
        {
            using var reader = new StreamReader(path, new UTF8Encoding(true, true), detectEncodingFromByteOrderMarks: false);
            return ReadTranslations(reader);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or DecoderFallbackException)
        {
            return new Dictionary<string, string>(StringComparer.Ordinal);
        }
    }

    private static IReadOnlyDictionary<string, string> ReadTranslations(TextReader reader)
    {
        Dictionary<string, string> entries = new(StringComparer.Ordinal);
        while (reader.ReadLine() is { } line)
        {
            int separator = line.IndexOf('\t');
            if (separator > 0 && separator < line.Length - 1)
                entries[line[..separator]] = line[(separator + 1)..];
        }
        return entries;
    }
}
