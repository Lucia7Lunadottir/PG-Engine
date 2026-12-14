using System.Numerics;

namespace PG.Pages;

/// <summary>Плавный переход цветов: linear-gradient или radial-gradient. Stops — место от нуля до единицы и цвет.</summary>
public sealed class UiGradient(bool radial, float angle, Vector2 center, (float At, Vector4 Color)[] stops)
{
    public bool Radial => radial;
    public float Angle => angle;
    public Vector2 Center => center;
    public IReadOnlyList<(float At, Vector4 Color)> Stops => stops;

    /// <summary>Переход идёт ровно вбок (X) или ровно вниз (Y): таким хватает нескольких полосок.</summary>
    public bool Across => !radial && angle is 90 or 270;
    public bool Down => !radial && angle is 0 or 180;

    /// <summary>Насколько далеко по переходу эта точка. at — доли прямоугольника.</summary>
    public float Part(Vector2 at, Vector2 size)
    {
        if (radial)
        {
            var far = new Vector2(Math.Max(center.X, 1 - center.X), Math.Max(center.Y, 1 - center.Y)) * MathF.Sqrt(2);
            return ((at - center) / far).Length();
        }
        var (sin, cos) = MathF.SinCos(angle * MathF.PI / 180);
        var way = (at - new Vector2(.5f)) * size;
        return (way.X * sin - way.Y * cos) / Math.Max(1e-3f, MathF.Abs(size.X * sin) + MathF.Abs(size.Y * cos)) + .5f;
    }

    public Vector4 Color(float part)
    {
        if (part <= stops[0].At) return stops[0].Color;
        for (int i = 1; i < stops.Length; i++)
            if (part <= stops[i].At)
                return Vector4.Lerp(stops[i - 1].Color, stops[i].Color, (part - stops[i - 1].At) / Math.Max(1e-5f, stops[i].At - stops[i - 1].At));
        return stops[^1].Color;
    }

    /// <summary>null — это не переход цветов.</summary>
    public static UiGradient? Parse(string text)
    {
        int start = text.IndexOf("-gradient(", StringComparison.Ordinal);
        if (start < 0) return null;
        bool radial = text[..start].EndsWith("radial", StringComparison.Ordinal);
        var parts = CssWords.Inside(text, start + 10);
        var stops = new List<(float At, Vector4 Color)>();
        float angle = 180;
        var center = new Vector2(.5f);
        foreach (var part in parts)
        {
            var words = CssWords.Split(part, ' ');
            if (words.Count > 0 && CssColor.Parse(words[0]) is { } color)
                stops.Add((words.Count > 1 ? Percent(words[1]) : float.NaN, color));
            else if (radial) center = CenterOf(words);
            else angle = AngleOf(part);
        }
        return stops.Count < 2 ? null : new UiGradient(radial, angle, center, Spread(stops));
    }

    private static float Percent(string text) => UiLength.Parse(text, 16, UiLength.Auto) is { Kind: UnitKind.Percent } l ? l.Value / 100 : float.NaN;

    private static Vector2 CenterOf(List<string> words)
    {
        int at = words.IndexOf("at");
        float One(int n) => at >= 0 && at + n < words.Count && Percent(words[at + n]) is var v && !float.IsNaN(v) ? v : .5f;
        return new Vector2(One(1), One(2));
    }

    private static float AngleOf(string text) => text.Trim() switch
    {
        "to right" => 90, "to left" => 270, "to top" => 0, "to bottom" => 180, "to top right" => 45, "to bottom right" => 135, "to bottom left" => 225, "to top left" => 315,
        var t => float.TryParse(t.Replace("deg", ""), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float a) ? (a % 360 + 360) % 360 : 180,
    };

    /// <summary>Где место не указано, там поровну.</summary>
    private static (float, Vector4)[] Spread(List<(float At, Vector4 Color)> stops)
    {
        var result = stops.ToArray();
        if (float.IsNaN(result[0].At)) result[0].At = 0;
        if (float.IsNaN(result[^1].At)) result[^1].At = 1;
        for (int i = 1; i < result.Length; i++)
        {
            if (!float.IsNaN(result[i].At)) continue;
            int next = i;
            while (float.IsNaN(result[next].At)) next++;
            result[i].At = result[i - 1].At + (result[next].At - result[i - 1].At) / (next - i + 1);
        }
        return result;
    }
}
