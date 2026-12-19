using System.Collections.Concurrent;
using System.Numerics;

namespace PG;

/// <summary>
/// SpriteRenderer объекта из кода: <c>self.SpriteRenderer</c>. Перевернуть карту — <c>card.SpriteRenderer.Sprite = Back;</c>,
/// поднять поверх остальных — <c>SortingOrder</c>. Поля только записываются: системы идут в нескольких потоках,
/// а картинка живёт у рендерера. Правки применяются в этом же кадре, перед рисованием; после «Играть» сцена прежняя.
/// </summary>
public sealed class SpriteRendererLink
{
    private const string Component = "SpriteRenderer";
    private static readonly ConcurrentDictionary<string, SpriteRendererLink> known = new();
    private readonly ObjectLink owner;

    private SpriteRendererLink(ObjectLink owner) => this.owner = owner;

    /// <summary>Один на объект: каждый кадр новых не появляется.</summary>
    internal static SpriteRendererLink Of(ObjectLink owner) => owner.Id is { Length: > 0 } id ? known.GetOrAdd(id, _ => new SpriteRendererLink(new ObjectLink(id))) : new SpriteRendererLink(owner);

    /// <summary>Картинка: <c>public TextureLink Face;</c> в «Свойствах», потом <c>self.SpriteRenderer.Sprite = Face;</c>.</summary>
    public TextureLink Sprite { set => SendText("Sprite", value.Path); }

    /// <summary>Кусок картинки по имени (нарезка «Редактора спрайтов»); пусто — вся картинка.</summary>
    public string Slice { set => SendText("Slice", value ?? ""); }

    /// <summary>Оттенок: белый — как в картинке.</summary>
    public Color Color { set => Send("Color", value.RGB, "color"); }

    /// <summary>Кто впереди при одной глубине: больше — ближе.</summary>
    public int SortingOrder { set => Send("SortingOrder", new Vector3(value), "number"); }

    public bool FlipX { set => Send("FlipX", new Vector3(value ? 1 : 0), "bool"); }

    public bool FlipY { set => Send("FlipY", new Vector3(value ? 1 : 0), "bool"); }

    private void Send(string field, Vector3 value, string kind) => World.Current?.Renderer?.SetField(owner.Id, Component, field, value, kind);

    private void SendText(string field, string value) => World.Current?.Renderer?.SetText(owner.Id, Component, field, value);
}
