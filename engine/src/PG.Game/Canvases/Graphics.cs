using System.Numerics;
using PG.Core;

namespace PG.UI;

/// <summary>Simple — растянуть; Sliced — углы не растягиваются (рамка); Filled — видна только часть (полоса здоровья).</summary>
public enum ImageType { Simple, Sliced, Filled }

public enum ImageFill { Left, Right, Bottom, Top }

/// <summary>Картинка или просто цвет. <c>ref Image image</c>, затем <c>image.FillAmount = 0.5f</c>.</summary>
[AddComponentMenu("interface")]
public record struct Image : IComponent
{
    public TextureLink Sprite;
    [Kind("color")]
    public Vector3 Color;
    [Default(1f)]
    [Min(0f)]
    [Max(1f)]
    public float Alpha;
    public ImageType Type;

    /// <summary>Sliced: сколько точек картинки с каждого края не растягивать.</summary>
    [Default(16f)]
    [Min(0f)]
    [Max(2000f)]
    [ShowIf("Type", "Sliced")]
    public float Border;

    /// <summary>Во сколько раз края на экране меньше, чем в картинке, как Pixels Per Unit Multiplier в Unity.</summary>
    [Default(1f)]
    [Min(.01f)]
    [Max(100f)]
    [ShowIf("Type", "Sliced")]
    public float BorderScale;

    [ShowIf("Type", "Filled")]
    public ImageFill FillFrom;
    [Default(1f)]
    [Min(0f)]
    [Max(1f)]
    [ShowIf("Type", "Filled")]
    public float FillAmount;
    public bool PreserveAspect;

    /// <summary>Скругление углов, в точках.</summary>
    [Min(0f)]
    [Max(5000f)]
    public float Radius;

    /// <summary>Мышь не проходит насквозь.</summary>
    [Default(true)]
    public bool BlocksClicks;

    /// <summary>
    /// Какая часть картинки — этот спрайт, как Rect у спрайта в Sprite Editor Unity: левый верхний и правый нижний углы
    /// от нуля до единицы. (0, 0, 1, 1) — картинка целиком.
    /// </summary>
    [Kind("json")]
    public Vector4 SpriteRect;

    internal static Image Read(ComponentReader c) => new()
    {
        Sprite = new TextureLink(c.Text("Sprite", "")),
        Color = c.Color("Color", Vector3.One),
        Alpha = c.Float("Alpha", 1),
        Type = c.Enum("Type", ImageType.Simple),
        Border = c.Float("Border", 16),
        BorderScale = Math.Max(.01f, c.Float("BorderScale", 1)),
        FillFrom = c.Enum("FillFrom", ImageFill.Left),
        FillAmount = c.Float("FillAmount", 1),
        PreserveAspect = c.Bool("PreserveAspect", false),
        Radius = c.Float("Radius", 0),
        BlocksClicks = c.Bool("BlocksClicks", true),
        SpriteRect = c.Json("SpriteRect") is { ValueKind: System.Text.Json.JsonValueKind.Array } rect && rect.GetArrayLength() == 4
            ? new Vector4(rect[0].GetSingle(), rect[1].GetSingle(), rect[2].GetSingle(), rect[3].GetSingle()) : new Vector4(0, 0, 1, 1),
    };
}

public enum TextSide { Left, Center, Right }

public enum TextHeight { Top, Middle, Bottom }

/// <summary>Надпись. <c>ref Text text</c>, затем <c>text.Value = "Привет"</c>.</summary>
[AddComponentMenu("interface")]
public record struct Text : IComponent
{
    [TextArea]
    public string Value;

    public FontLink Font;
    [Default(32f)]
    [Min(1f)]
    [Max(400f)]
    public float FontSize;
    [Kind("color")]
    public Vector3 Color;
    [Default(1f)]
    [Min(0f)]
    [Max(1f)]
    public float Alpha;
    [Default("Center")]
    public TextSide Align;
    [Default("Middle")]
    public TextHeight Vertical;
    public bool Bold;

    public bool Italic;

    [Default(true)]
    public bool Wrap;

    /// <summary>Уменьшать буквы, пока не поместится.</summary>
    public bool BestFit;

    [Min(-100f)]
    [Max(200f)]
    public float Spacing;

    [Default(1.2f)]
    [Min(0.5f)]
    [Max(5f)]
    public float LineHeight;

    internal static Text Read(ComponentReader c) => new()
    {
        Value = c.Text("Value", ""),
        Font = new FontLink(c.Text("Font", "")),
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
[AddComponentMenu("interface")]
public record struct Shadow : IComponent
{
    [Kind("color")]
    [Default("#000000")]
    public Vector3 Color;
    [Default(0.5f)]
    [Min(0f)]
    [Max(1f)]
    public float Alpha;

    /// <summary>Куда отброшена; Y вверх.</summary>
    [Default(3f, -3f)]
    public Vector2 Offset;
    [Default(4f)]
    [Min(0f)]
    [Max(200f)]
    public float Blur;

    internal static Shadow Read(ComponentReader c) => new() { Color = c.Color("Color", default), Alpha = c.Float("Alpha", .5f), Offset = c.Vector2("Offset", new(3, -3)), Blur = c.Float("Blur", 4) };
}

/// <summary>Рамка вокруг картинки.</summary>
[AddComponentMenu("interface")]
public record struct Outline : IComponent
{
    [Kind("color")]
    public Vector3 Color;
    [Default(1f)]
    [Min(0f)]
    [Max(1f)]
    public float Alpha;

    [Default(2f)]
    [Min(0f)]
    [Max(200f)]
    public float Width;

    internal static Outline Read(ComponentReader c) => new() { Color = c.Color("Color", Vector3.One), Alpha = c.Float("Alpha", 1), Width = c.Float("Width", 2) };
}

/// <summary>Дети не видны за краем.</summary>
[AddComponentMenu("interface")]
public record struct Mask : IComponent
{
    internal static Mask Read(ComponentReader c) => default;
}
