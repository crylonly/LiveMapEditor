using System.Text.RegularExpressions;

namespace Celeste.Mod.LiveMapEditor;

internal static partial class LoennSyntax
{
    // Preserve strings, long strings and comments. Only lower simple lvalues whose
    // evaluation can be repeated without executing a key expression.
    [GeneratedRegex("""--\[(?<equals>=*)\[.*?\]\k<equals>\]|\[(?<equals>=*)\[.*?\]\k<equals>\]|--[^\r\n]*|"(?:\\[\s\S]|[^"\\])*"|'(?:\\[\s\S]|[^'\\])*'|(?<target>\b[A-Za-z_]\w*(?:\.[A-Za-z_]\w*)*)[ \t]*(?<op>\.\.|//|<<|>>|[+*/%^&|:-])=[ \t]*""", RegexOptions.Singleline, 250)]
    private static partial Regex Tokens();

    public static string Normalize(string source) => Tokens().Replace(source, token =>
    {
        if (!token.Groups["target"].Success) return token.Value;
        string target = token.Groups["target"].Value, op = token.Groups["op"].Value;
        return op == ":" ? $"{target} = {target}:" : $"{target} = {target} {op} ";
    });
}
