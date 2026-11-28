// Ported from the EmpireCraft mod: Scripts/Terminal/TerminalIntel.cs#TerminalIntel.Strip,TerminalIntel.LooksLikeTag @ cec2cb47. Body kept line-for-line for three-way sync;
// see Port/manifest.json and Tools/PortTool.
using System;
using System.Collections.Generic;
using System.Text;

namespace EmpireCraft.Core
{

public static partial class TerminalIntel
{
    public static string Strip(string text)
    {
        if (string.IsNullOrEmpty(text) || text.IndexOf('<') < 0) return text ?? "";
        var plain = new StringBuilder(text.Length);
        int i = 0;
        while (i < text.Length)
        {
            char c = text[i];
            if (c == '<')
            {
                int close = text.IndexOf('>', i + 1);
                if (close > i && close - i <= 40 && LooksLikeTag(text, i + 1, close))
                {
                    i = close + 1;
                    continue;
                }
            }
            plain.Append(c);
            i++;
        }
        return plain.ToString();
    }
}

public static partial class TerminalIntel
{
    private static bool LooksLikeTag(string text, int from, int to)
    {
        if (from >= to) return false;
        int at = text[from] == '/' ? from + 1 : from;
        if (at >= to || !char.IsLetter(text[at])) return false;
        string name = text.Substring(at, to - at);
        if (name.IndexOf('<') >= 0) return false;
        int cut = name.IndexOfAny(new[] { '=', ' ' });
        if (cut < 0) return name is "color" or "b" or "i" or "size" or "material" or "quad";
        // 带参数的只有这几种(<b 1> 这样的是正文)
        name = name.Substring(0, cut);
        return name is "color" or "size" or "material" or "quad";
    }
}
}
