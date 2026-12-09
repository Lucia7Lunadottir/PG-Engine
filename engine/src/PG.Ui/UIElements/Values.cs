using System.Globalization;

namespace PG.UIElements;

public enum LengthUnit { Pixel, Percent }

public enum StyleKeyword { Undefined, Null, Auto, None, Initial }

/// <summary>Длина, как в Unity: точки или проценты. <c>style.width = 200</c>, <c>style.width = Length.Percent(50)</c>.</summary>
public readonly record struct Length(float value, LengthUnit unit = LengthUnit.Pixel)
{
    public static Length Percent(float value) => new(value, LengthUnit.Percent);

    public static implicit operator Length(float pixels) => new(pixels);

    public string Css => unit == LengthUnit.Percent ? $"{Num(value)}%" : $"{Num(value)}px";

    internal static string Num(float v) => v.ToString("0.####", CultureInfo.InvariantCulture);
}

/// <summary>Значение стиля: число, длина или «auto».</summary>
public readonly record struct StyleLength(Length value, StyleKeyword keyword = StyleKeyword.Undefined)
{
    public static implicit operator StyleLength(float pixels) => new(new Length(pixels));
    public static implicit operator StyleLength(Length length) => new(length);
    public static implicit operator StyleLength(StyleKeyword keyword) => new(default, keyword);

    public string Css => keyword == StyleKeyword.Auto ? "auto" : keyword is StyleKeyword.None ? "none" : value.Css;
}

public readonly record struct StyleFloat(float value)
{
    public static implicit operator StyleFloat(float v) => new(v);
}

/// <summary>Цвет стиля: <c>style.color = Color.red</c> (PG.Color сам превращается в него) или <c>style.color = "#ffcc00"</c>.</summary>
public readonly record struct StyleColor(System.Numerics.Vector4 value)
{
    /// <summary>Как в CSS.</summary>
    public static implicit operator StyleColor(string css) => Words(css);

    public string Css => text ?? $"rgba({Byte(value.X)}, {Byte(value.Y)}, {Byte(value.Z)}, {Length.Num(Math.Clamp(value.W, 0, 1))})";

    private string? text { get; init; }

    private static StyleColor Words(string css) => new(default(System.Numerics.Vector4)) { text = css };

    private static int Byte(float v) => (int)MathF.Round(Math.Clamp(v, 0, 1) * 255);
}

/// <summary>Перечисление в стиле: <c>style.display = DisplayStyle.None</c>.</summary>
public readonly record struct StyleEnum<T>(T value) where T : struct, Enum
{
    public static implicit operator StyleEnum<T>(T v) => new(v);
}

public enum DisplayStyle { Flex, None }

public enum Visibility { Visible, Hidden }

public enum FlexDirection { Column, ColumnReverse, Row, RowReverse }

public enum Wrap { NoWrap, Wrap, WrapReverse }

public enum Justify { FlexStart, Center, FlexEnd, SpaceBetween, SpaceAround, SpaceEvenly }

public enum Align { Auto, FlexStart, Center, FlexEnd, Stretch }

public enum Position { Relative, Absolute }

public enum Overflow { Visible, Hidden }

public enum WhiteSpace { Normal, NoWrap }

/// <summary>Жирный и курсив (-unity-font-style).</summary>
public enum FontStyle { Normal, Bold, Italic, BoldAndItalic }

/// <summary>Где текст (-unity-text-align).</summary>
public enum TextAnchor { UpperLeft, UpperCenter, UpperRight, MiddleLeft, MiddleCenter, MiddleRight, LowerLeft, LowerCenter, LowerRight }

/// <summary>Слова CSS для перечислений UI Toolkit.</summary>
internal static class UssWords
{
    public static string Of(FlexDirection v) => v switch { FlexDirection.Row => "row", FlexDirection.RowReverse => "row-reverse", FlexDirection.ColumnReverse => "column-reverse", _ => "column" };

    public static string Of(Justify v) => v switch
    {
        Justify.Center => "center", Justify.FlexEnd => "flex-end", Justify.SpaceBetween => "space-between", Justify.SpaceAround => "space-around",
        Justify.SpaceEvenly => "space-evenly", _ => "flex-start",
    };

    public static string Of(Align v) => v switch { Align.Center => "center", Align.FlexEnd => "flex-end", Align.Stretch => "stretch", Align.Auto => "auto", _ => "flex-start" };

    public static string Of(Wrap v) => v switch { Wrap.Wrap => "wrap", Wrap.WrapReverse => "wrap-reverse", _ => "nowrap" };
}
