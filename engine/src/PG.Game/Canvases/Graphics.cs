using System.Numerics;
using PG.Core;

namespace PG.UI;

/// <summary>Simple — растянуть; Sliced — углы не растягиваются (рамка); Filled — видна только часть (полоса здоровья).</summary>
public enum ImageType { Simple, Sliced, Filled }

public enum ImageFill { Left, Right, Bottom, Top }

/// <summary>Картинка или просто цвет. <c>ref Image image</c>, затем <c>image.FillAmount = 0.5f</c>.</summary>
public record struct Image : IComponent
{
    public string Sprite;
    public Vector3 Color;
    public float Alpha;
    public ImageType Type;

    /// <summary>Sliced: сколько точек картинки с каждого края не растягивать.</summary>
    public float Border;

    public ImageFill FillFrom;
    public float FillAmount;
    public bool PreserveAspect;

    /// <summary>Скругление углов, в точках.</summary>
    public float Radius;

    /// <summary>Мышь не проходит насквозь.</summary>
    public bool BlocksClicks;

    internal static Image Read(ComponentReader c) => new()
    {
        Sprite = c.Text("Sprite", ""),
        Color = c.Color("Color", Vector3.One),
        Alpha = c.Float("Alpha", 1),
        Type = c.Enum("Type", ImageType.Simple),
        Border = c.Float("Border", 16),
        FillFrom = c.Enum("FillFrom", ImageFill.Left),
        FillAmount = c.Float("FillAmount", 1),
        PreserveAspect = c.Bool("PreserveAspect", false),
        Radius = c.Float("Radius", 0),
        BlocksClicks = c.Bool("BlocksClicks", true),
    };
}

public enum TextSide { Left, Center, Right }

public enum TextHeight { Top, Middle, Bottom }

/// <summary>Надпись. <c>ref Text text</c>, затем <c>text.Value = "Привет"</c>.</summary>
public record struct Text : IComponent
{
    public string Value, Font;
    public float FontSize;
    public Vector3 Color;
    public float Alpha;
    public TextSide Align;
    public TextHeight Vertical;
    public bool Bold, Italic, Wrap;

    /// <summary>Уменьшать буквы, пока не поместится.</summary>
    public bool BestFit;

    public float Spacing, LineHeight;

    internal static Text Read(ComponentReader c) => new()
    {
        Value = c.Text("Value", ""),
        Font = c.Text("Font", ""),
        FontSize = c.Float("FontSize", 32),
        Color = c.Color("Color", Vector3.One),
        Alpha = c.Float("Alpha", 1),
        Align = c.Enum("Align", TextSide.Center),
        Vertical = c.Enum("Vertical", TextHeight.Middle),
        Bold = c.Bool("Bold", false),
        Italic = c.Bool("Italic", false),
        Wrap = c.Bool("Wrap", true),
        BestFit = c.Bool("BestFit", false),
        Spacing = c.Float("Spacing", 0), LineHeight = c.Float("LineHeight", 1.2f),
    };
}

/// <summary>Тень под картинкой или надписью.</summary>
public record struct Shadow : IComponent
{
    public Vector3 Color;
    public float Alpha;

    /// <summary>Куда отброшена; Y вверх.</summary>
    public Vector2 Offset;
    public float Blur;

    internal static Shadow Read(ComponentReader c) => new() { Color = c.Color("Color", default), Alpha = c.Float("Alpha", .5f), Offset = c.Vector2("Offset", new(3, -3)), Blur = c.Float("Blur", 4) };
}

/// <summary>Рамка вокруг картинки.</summary>
public record struct Outline : IComponent
{
    public Vector3 Color;
    public float Alpha, Width;

    internal static Outline Read(ComponentReader c) => new() { Color = c.Color("Color", Vector3.One), Alpha = c.Float("Alpha", 1), Width = c.Float("Width", 2) };
}

/// <summary>Дети не видны за краем.</summary>
public record struct Mask : IComponent
{
    internal static Mask Read(ComponentReader c) => default;
}
