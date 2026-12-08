namespace PG.Pages;

/// <summary>Делит текст CSS на части, не разрывая скобок: rgba(0, 0, 0, 1) — одно слово.</summary>
internal static class CssWords
{
    public static List<string> Split(string text, char by)
    {
        var result = new List<string>();
        int start = 0, depth = 0;
        for (int i = 0; i <= text.Length; i++)
        {
            if (i < text.Length && text[i] == '(') depth++;
            if (i < text.Length && text[i] == ')') depth--;
            if (i < text.Length && (text[i] != by || depth > 0)) continue;
            if (i > start && text[start..i].Trim() is { Length: > 0 } word) result.Add(word);
            start = i + 1;
        }
        return result;
    }

    /// <summary>То, что в скобках, через запятую. from — сразу после открывающей.</summary>
    public static List<string> Inside(string text, int from)
    {
        int depth = 1, end = from;
        while (end < text.Length && depth > 0)
        {
            if (text[end] == '(') depth++;
            if (text[end] == ')') depth--;
            end++;
        }
        return Split(text[from..Math.Max(from, depth == 0 ? end - 1 : end)], ',');
    }
}
