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
        if (!float.TryParse(text[..end], NumberStyles.Float, CultureInfo.InvariantCulture, out float n) || !float.IsFinite(n))
            return fallback;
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

    public bool Flex { get; init; }
    public bool Scrolls { get; init; }

    // вид
    public Vector4 Background { get; init; }
    public UiGradient? Gradient { get; init; }
    public string Image { get; init; } = "";
    /// <summary>Сколько точек картинки с краёв не растягивать.</summary>
    public float Slice { get; init; }
    /// <summary>Во сколько раз края на экране меньше Slice (Pixels Per Unit Multiplier); 0 — столько же.</summary>
    public float SliceScale { get; init; }
    public bool PreserveAspect { get; init; }
    /// <summary>Какая часть картинки видна: левый верхний и правый нижний углы, от нуля до единицы.</summary>
    public Vector4 Part { get; init; } = new(0, 0, 1, 1);
    /// <summary>Какая часть файла картинки — это изображение (спрайт из листа): углы от нуля до единицы.</summary>
    public Vector4 Crop { get; init; } = new(0, 0, 1, 1);
    /// <summary>Толщина рамки с каждой стороны.</summary>
    public UiEdges Border { get; init; }
    public UiBorderColors BorderColor { get; init; } = new(Vector4.One, Vector4.One, Vector4.One, Vector4.One);
    public float Radius { get; init; }
    public float Opacity { get; init; } = 1;
    public UiShadow? Shadow { get; init; }

    /// <summary>transform: сдвиг в точках и во сколько раз больше. На раскладку не влияет.</summary>
    public Vector2 Move { get; init; }
    public float Scale { get; init; } = 1;
    /// <summary>Поворот, градусы по часовой стрелке.</summary>
    public float Turn { get; init; }

    /// <summary>pointer-events: none — мышь проходит насквозь.</summary>
    public bool Ghost { get; init; }

    /// <summary>pointer-events: auto — ловит мышь, даже если невидим (прозрачная подложка под меню).</summary>
    public bool Solid { get; init; }

    // движение
    public float Transition { get; init; }
    public UiAnimation? Animation { get; init; }

    // текст; достаётся детям
    public Vector4 Color { get; init; } = Vector4.One;
    public float FontSize { get; init; } = 16;
    public bool Bold { get; init; }
    public bool Italic { get; init; }
    public string Font { get; init; } = "";
    public float Spacing { get; init; }
    public bool Upper { get; init; }
    public bool NoWrap { get; init; }
    public UiShadow? TextShadow { get; init; }
    public string TextAlign { get; init; } = "left";
    /// <summary>Холст: 0 — надпись вверху, 0,5 — посередине, 1 — внизу. Меньше нуля — как решит страница.</summary>
    public float TextHeight { get; init; } = -1;
    public bool BestFit { get; init; }
    /// <summary>Свой вид у ползунка и галочки: не рисовать обычный.</summary>
    public bool OwnLook { get; init; }
    public float LineHeight { get; init; } = 1.3f;
}

public readonly record struct UiBorderColors(Vector4 Left, Vector4 Top, Vector4 Right, Vector4 Bottom);

/// <summary>Тень: сдвиг, размытие, цвет.</summary>
public sealed record UiShadow(Vector2 Offset, float Blur, float Spread, Vector4 Color);

/// <summary>animation: имя, секунды на круг, пауза перед началом, сколько кругов (бесконечность — всегда), туда-обратно.</summary>
public sealed record UiAnimation(string Name, float Time, float Delay, float Count, bool Alternate);
