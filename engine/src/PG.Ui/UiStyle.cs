using System.Globalization;
using System.Numerics;

namespace PG.Pages;

public enum UnitKind { Auto, Pixels, Percent, ScreenWidth, ScreenHeight }

/// <summary>Размер из CSS: 10px, 50%, 20vw, auto. Число без единицы — точки.</summary>
public readonly record struct UiLength(float Value, UnitKind Kind)
{
    public static readonly UiLength Auto = new(0, UnitKind.Auto);

    public bool IsAuto => Kind == UnitKind.Auto;

    /// <summary>В точках; NaN — сам решай.</summary>
    public float In(float parent, Vector2 screen) => Kind switch
    {
        UnitKind.Pixels => Value, UnitKind.Percent => float.IsNaN(parent) ? float.NaN : parent * Value / 100,
        UnitKind.ScreenWidth => screen.X * Value / 100, UnitKind.ScreenHeight => screen.Y * Value / 100, _ => float.NaN,
    };

    public static UiLength Parse(string text, float fontSize, UiLength fallback)
    {
        text = text.Trim().ToLowerInvariant();
        if (text == "auto") return Auto;
        int end = 0;
        while (end < text.Length && (char.IsAsciiDigit(text[end]) || text[end] is '.' or '-' or '+')) end++;
        if (!float.TryParse(text[..end], NumberStyles.Float, CultureInfo.InvariantCulture, out float n) || !float.IsFinite(n)) return fallback;
        return text[end..] switch
        {
            "%" => new(n, UnitKind.Percent), "vw" => new(n, UnitKind.ScreenWidth), "vh" => new(n, UnitKind.ScreenHeight),
            "em" => new(n * fontSize, UnitKind.Pixels), "rem" => new(n * 16, UnitKind.Pixels), "" or "px" => new(n, UnitKind.Pixels), _ => fallback,
        };
    }
}

public readonly record struct UiSides(UiLength Left, UiLength Top, UiLength Right, UiLength Bottom)
{
    public static readonly UiSides Zero = new(new(0, UnitKind.Pixels), new(0, UnitKind.Pixels), new(0, UnitKind.Pixels), new(0, UnitKind.Pixels));

    /// <summary>Проценты у отступов — от ширины родителя, как в CSS.</summary>
    public UiEdges In(float width, Vector2 screen)
    {
        float One(UiLength l) => l.In(width, screen) is var v && float.IsNaN(v) ? 0 : v;
        return new(One(Left), One(Top), One(Right), One(Bottom));
    }
}

/// <summary>Как элемент выглядит и где стоит. Считается заново, когда что-то изменилось.</summary>
public sealed record UiStyle
{
    public static readonly UiStyle Usual = new();

    // раскладка
    public bool Hidden { get; init; }
    public bool Row { get; init; }
    public bool Reverse { get; init; }
    public bool Wrap { get; init; }
    public bool Absolute { get; init; }
    public bool Clips { get; init; }
    public string Justify { get; init; } = "start";
    public string Align { get; init; } = "stretch";
    public string AlignSelf { get; init; } = "";
    public float Grow { get; init; }
    public float Gap { get; init; }
    public UiLength Width { get; init; } = UiLength.Auto;
    public UiLength Height { get; init; } = UiLength.Auto;
    public UiLength MinWidth { get; init; } = UiLength.Auto;
    public UiLength MinHeight { get; init; } = UiLength.Auto;
    public UiLength MaxWidth { get; init; } = UiLength.Auto;
    public UiLength MaxHeight { get; init; } = UiLength.Auto;
    public UiSides Margin { get; init; } = UiSides.Zero;
    public UiSides Padding { get; init; } = UiSides.Zero;
    public UiSides Place { get; init; } = new(UiLength.Auto, UiLength.Auto, UiLength.Auto, UiLength.Auto);

    // вид
    public Vector4 Background { get; init; }
    public Vector4? Background2 { get; init; }
    public bool GradientAcross { get; init; }
    public string Image { get; init; } = "";
    public float Border { get; init; }
    public Vector4 BorderColor { get; init; }
    public float Radius { get; init; }
    public float Opacity { get; init; } = 1;

    // текст; достаётся детям
    public Vector4 Color { get; init; } = Vector4.One;
    public float FontSize { get; init; } = 16;
    public bool Bold { get; init; }
    public string TextAlign { get; init; } = "left";
    public float LineHeight { get; init; } = 1.3f;
}
