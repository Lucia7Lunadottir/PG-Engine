using System.Numerics;
using PG.Core;

namespace PG.UI;

/// <summary>Место элемента интерфейса внутри родителя, как RectTransform. Ось Y вверх, якоря от нижнего левого угла.</summary>
public record struct RectTransform : IComponent
{
    /// <summary>К каким долям родителя привязан. Одинаковые — держится за точку, разные — растягивается вместе с родителем.</summary>
    public Vector2 AnchorMin, AnchorMax;

    /// <summary>Какая точка самого элемента считается его местом: (0,5; 0,5) — середина.</summary>
    public Vector2 Pivot;

    /// <summary>Сдвиг от якорей (anchoredPosition).</summary>
    public Vector2 Position;

    /// <summary>Размер сверх того, что задали якоря (sizeDelta). Якоря в точке — просто размер.</summary>
    public Vector2 Size;

    /// <summary>Поворот, градусы против часовой стрелки.</summary>
    public float Rotation;

    public Vector2 Scale;

    internal static RectTransform Read(ComponentReader c) => new()
    {
        AnchorMin = c.Vector2("AnchorMin", new(.5f)),
        AnchorMax = c.Vector2("AnchorMax", new(.5f)),
        Pivot = c.Vector2("Pivot", new(.5f)),
        Position = c.Vector2("Position", default),
        Size = c.Vector2("Size", new(100)),
        Rotation = c.Float("Rotation", 0),
        Scale = c.Vector2("Scale", Vector2.One),
    };
}

/// <summary>Холст: экран, на котором лежат элементы. Reference — под какой экран он нарисован; на других всё растёт или уменьшается.</summary>
[AddComponentMenu("interface")]
public record struct Canvas : IComponent
{
    [Default(1920f, 1080f)]
    public Vector2 Reference;

    /// <summary>0 — подгонять по ширине экрана, 1 — по высоте.</summary>
    [Default(0.5f)]
    [Min(0f)]
    [Max(1f)]
    public float Match;

    /// <summary>Кто выше, тот поверх.</summary>
    [Min(-1000f)]
    [Max(1000f)]
    public int Order;

    /// <summary>«Назад» (B, ○, Esc) на этом холсте: закрыть меню, вернуться на прошлый экран.</summary>
    [Tooltip("«Назад» (B, ○, Esc) на этом холсте: закрыть меню, вернуться на прошлый экран")]
    public GameEvent OnBack;

    /// <summary>Какая кнопка выбрана первой, когда меню открыли геймпадом или стрелками; пусто — верхняя.</summary>
    [Tooltip("какая кнопка выбрана первой у геймпада и стрелок; пусто — верхняя")]
    public ObjectLink FirstSelected;

    internal static Canvas Read(ComponentReader c) => new()
    {
        FirstSelected = new(c.Text("FirstSelected", "")),
        Reference = c.Vector2("Reference", new(1920, 1080)),
        Match = c.Float("Match", .5f),
        Order = (int)c.Float("Order", 0),
        OnBack = GameEvent.Read(c.Json("OnBack")),
    };

    /// <summary>Во сколько раз точка холста больше точки экрана.</summary>
    public readonly float ScaleFor(Vector2 screen)
    {
        var part = screen / Vector2.Max(Reference, Vector2.One);
        return MathF.Pow(part.X, 1 - Match) * MathF.Pow(part.Y, Match);
    }
}

/// <summary>Прозрачность и доступность всех детей разом.</summary>
[AddComponentMenu("interface")]
public record struct CanvasGroup : IComponent
{
    [Default(1f)]
    [Min(0f)]
    [Max(1f)]
    public float Alpha;

    /// <summary>Кнопки внутри нажимаются.</summary>
    [Default(true)]
    public bool Interactable;

    /// <summary>Мышь не проходит насквозь.</summary>
    [Default(true)]
    public bool BlocksClicks;

    internal static CanvasGroup Read(ComponentReader c) => new() { Alpha = c.Float("Alpha", 1), Interactable = c.Bool("Interactable", true), BlocksClicks = c.Bool("BlocksClicks", true) };
}
