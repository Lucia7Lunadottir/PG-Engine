using System.Globalization;
using System.Numerics;

namespace PG.Pages;

/// <summary>Цвета CSS.</summary>
public static class CssColor
{
    private static readonly Dictionary<string, string> Names = new()
    {
        ["white"] = "#ffffff", ["black"] = "#000000", ["red"] = "#ff0000", ["green"] = "#008000", ["lime"] = "#00ff00", ["blue"] = "#0000ff", ["yellow"] = "#ffff00",
        ["orange"] = "#ffa500", ["purple"] = "#800080", ["pink"] = "#ffc0cb", ["gray"] = "#808080", ["grey"] = "#808080", ["silver"] = "#c0c0c0", ["gold"] = "#ffd700",
        ["cyan"] = "#00ffff", ["magenta"] = "#ff00ff", ["brown"] = "#a52a2a", ["navy"] = "#000080", ["teal"] = "#008080", ["violet"] = "#ee82ee", ["transparent"] = "#00000000",
    };

    /// <summary>#rgb, #rrggbb, #rrggbbaa, rgb(), rgba() или название; null — не цвет.</summary>
    public static Vector4? Parse(string text)
    {
        text = text.Trim().ToLowerInvariant();
        if (Names.TryGetValue(text, out var known)) text = known;
        if (text.StartsWith('#'))
        {
            var hex = text[1..];
            if (hex.Length is 3 or 4) hex = string.Concat(hex.Select(c => $"{c}{c}"));
            if (hex.Length == 6) hex += "ff";
            return hex.Length == 8 && uint.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint v)
                ? new Vector4(v >> 24, v >> 16 & 255, v >> 8 & 255, v & 255) / 255 : null;
        }
        if (!text.StartsWith("rgb", StringComparison.Ordinal) || text.IndexOf('(') is var open && open < 0)
            return null;
        var parts = text[(open + 1)..].TrimEnd(')').Split([',', ' ', '/'], StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 3) return null;
        var n = new float[4] { 0, 0, 0, 1 };
        for (int i = 0; i < Math.Min(4, parts.Length); i++)
        {
            bool part = parts[i].EndsWith('%');
            if (!float.TryParse(parts[i].TrimEnd('%'), NumberStyles.Float, CultureInfo.InvariantCulture, out float v))
                return null;
            n[i] = Math.Clamp(part ? v / 100 : i < 3 ? v / 255 : v, 0, 1);
        }
        return new Vector4(n[0], n[1], n[2], n[3]);
    }
}
