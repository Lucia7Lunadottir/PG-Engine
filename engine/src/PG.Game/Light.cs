using System.Collections.Concurrent;
using System.Numerics;

namespace PG;

/// <summary>
/// Свет объекта, как <c>GetComponent&lt;Light&gt;()</c> в Unity: <c>self.Light.Intensity = 3;</c>, <c>self.Light.Color = Color.red;</c>.
/// Поля только записываются: системы идут в нескольких потоках, а сам свет живёт у рендерера. Правки применяются в этом же кадре.
/// Выключить свет целиком — <c>self.SetActive(false)</c>.
/// </summary>
public sealed class LightLink
{
    private const string Component = "Light";
    private static readonly ConcurrentDictionary<string, LightLink> known = new();
    private readonly ObjectLink owner;

    private LightLink(ObjectLink owner) => this.owner = owner;

    /// <summary>Один на объект: каждый кадр новых не появляется, мусора нет.</summary>
    internal static LightLink Of(ObjectLink owner) => owner.Id is { Length: > 0 } id ? known.GetOrAdd(id, _ => new LightLink(new ObjectLink(id))) : new LightLink(owner);

    /// <summary>Яркость: 1 — обычная.</summary>
    public float Intensity { set => Send("Intensity", new Vector3(value), "number"); }

    public Color Color { set => Send("Color", value.RGB, "color"); }

    /// <summary>Докуда достаёт лампа или прожектор, метров.</summary>
    public float Range { set => Send("Range", new Vector3(value), "number"); }

    /// <summary>Угол конуса прожектора, градусов.</summary>
    public float Angle { set => Send("Angle", new Vector3(value), "number"); }

    /// <summary>Какая доля края конуса размыта, от 0 до 1.</summary>
    public float Softness { set => Send("Softness", new Vector3(value), "number"); }

    public bool CastShadows { set => Send("CastShadows", new Vector3(value ? 1 : 0), "bool"); }

    private void Send(string field, Vector3 value, string kind) => World.Current?.Renderer?.SetField(owner.Id, Component, field, value, kind);
}
