using System.Globalization;
using System.Numerics;

namespace PG;

/// <summary>
/// Цвет, как в Unity: каналы от 0 до 1 (r, g, b и прозрачность a). <c>Color.red</c>, <c>Color.Lerp(a, b, t)</c>, <c>Color.Hex("#ff8800")</c>.
/// В «Свойствах» поле <c>public Color Tint = Color.white;</c> — выбор цвета.
/// </summary>
public struct Color : IEquatable<Color>
{
    public float r, g, b, a;

    public Color(float r, float g, float b, float a = 1) => (this.r, this.g, this.b, this.a) = (r, g, b, a);

    public Color(Vector3 rgb, float a = 1) : this(rgb.X, rgb.Y, rgb.Z, a) { }

    public static Color red => new(1, 0, 0);
    public static Color green => new(0, 1, 0);
    public static Color blue => new(0, 0, 1);
    public static Color white => new(1, 1, 1);
    public static Color black => new(0, 0, 0);
    public static Color gray => new(.5f, .5f, .5f);
    public static Color grey => gray;
    public static Color yellow => new(1, .92f, .016f);
    public static Color cyan => new(0, 1, 1);
    public static Color magenta => new(1, 0, 1);
    public static Color clear => new(0, 0, 0, 0);

    /// <summary>Самый яркий канал.</summary>
    public readonly float maxColorComponent => MathF.Max(r, MathF.Max(g, b));

    /// <summary>Тот же цвет без прозрачности.</summary>
    public readonly Vector3 RGB => new(r, g, b);

    /// <summary>Из часть пути t от a к b: t = 0 — a, t = 1 — b. t обрезается до 0…1.</summary>
    public static Color Lerp(Color a, Color b, float t) => LerpUnclamped(a, b, Mathf.Clamp01(t));

    public static Color LerpUnclamped(Color a, Color b, float t) => new(a.r + (b.r - a.r) * t, a.g + (b.g - a.g) * t, a.b + (b.b - a.b) * t, a.a + (b.a - a.a) * t);

    /// <summary>"#rrggbb" или "#rrggbbaa"; не вышло — белый.</summary>
    public static Color Hex(string text)
    {
        var s = (text ?? "").TrimStart('#');
        if (s.Length is not (6 or 8) || !uint.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint v)) return white;
        if (s.Length == 6) v = v << 8 | 255;
        return new((v >> 24 & 255) / 255f, (v >> 16 & 255) / 255f, (v >> 8 & 255) / 255f, (v & 255) / 255f);
    }

    /// <summary>"#rrggbb", как в «Свойствах».</summary>
    public readonly string ToHex() => $"#{Byte(r):x2}{Byte(g):x2}{Byte(b):x2}";

    private static int Byte(float x) => (int)MathF.Round(Mathf.Clamp01(x) * 255);

    /// <summary>Оттенок, насыщенность, яркость — все от 0 до 1.</summary>
    public static Color HSVToRGB(float h, float s, float v)
    {
        h = Mathf.Repeat(h, 1) * 6;
        float c = v * s, x = c * (1 - MathF.Abs(h % 2 - 1)), m = v - c;
        var (r, g, b) = (int)h switch { 0 => (c, x, 0f), 1 => (x, c, 0f), 2 => (0f, c, x), 3 => (0f, x, c), 4 => (x, 0f, c), _ => (c, 0f, x) };
        return new(r + m, g + m, b + m);
    }

    public static void RGBToHSV(Color color, out float h, out float s, out float v)
    {
        float most = color.maxColorComponent, least = MathF.Min(color.r, MathF.Min(color.g, color.b)), span = most - least;
        v = most;
        s = most > 0 ? span / most : 0;
        h = span <= 0 ? 0 : most == color.r ? (color.g - color.b) / span : most == color.g ? 2 + (color.b - color.r) / span : 4 + (color.r - color.g) / span;
        h = Mathf.Repeat(h / 6, 1);
    }

    public static Color operator +(Color x, Color y) => new(x.r + y.r, x.g + y.g, x.b + y.b, x.a + y.a);
    public static Color operator -(Color x, Color y) => new(x.r - y.r, x.g - y.g, x.b - y.b, x.a - y.a);
    public static Color operator *(Color x, Color y) => new(x.r * y.r, x.g * y.g, x.b * y.b, x.a * y.a);
    public static Color operator *(Color x, float k) => new(x.r * k, x.g * k, x.b * k, x.a * k);
    public static Color operator *(float k, Color x) => x * k;
    public static Color operator /(Color x, float k) => new(x.r / k, x.g / k, x.b / k, x.a / k);
    public static bool operator ==(Color x, Color y) => x.Equals(y);
    public static bool operator !=(Color x, Color y) => !x.Equals(y);

    /// <summary>Три числа от 0 до 1 — цвет без прозрачности.</summary>
    public static implicit operator Color(Vector3 rgb) => new(rgb);
    public static implicit operator Vector4(Color c) => new(c.r, c.g, c.b, c.a);
    public static implicit operator Color(Vector4 v) => new(v.X, v.Y, v.Z, v.W);
    public static explicit operator Vector3(Color c) => c.RGB;

    public readonly bool Equals(Color other) => r == other.r && g == other.g && b == other.b && a == other.a;
    public override readonly bool Equals(object? obj) => obj is Color c && Equals(c);
    public override readonly int GetHashCode() => HashCode.Combine(r, g, b, a);
    public override readonly string ToString() => string.Create(CultureInfo.InvariantCulture, $"RGBA({r:0.###}, {g:0.###}, {b:0.###}, {a:0.###})");

    /// <summary>Цвет в стиле интерфейса: <c>button.style.backgroundColor = Color.red</c>.</summary>
    public static implicit operator UIElements.StyleColor(Color c) => new(new Vector4(c.r, c.g, c.b, c.a));
}
