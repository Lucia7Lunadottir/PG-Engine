using System.Numerics;
using Friflo.Engine.ECS;

namespace PG;

/// <summary>Ссылка на другой объект сцены. В «Свойствах» — поле, куда объект перетаскивают.</summary>
public readonly struct ObjectLink(string id)
{
    private Entity Entity => World.Current is { } world && id is { Length: > 0 } && world.Find(id) is { IsNull: false } found ? found : default;

    /// <summary>Объект выбран и ещё жив.</summary>
    public bool Exists => !Entity.IsNull;

    /// <summary>Где он; ноль, если его нет.</summary>
    public Vector3 Position => Has<Transform>() ? Entity.GetComponent<Transform>().Position : Vector3.Zero;

    public bool Has<T>() where T : struct, IComponent => Entity is { IsNull: false } e && e.HasComponent<T>();

    /// <summary>Компонент объекта: <c>Target.Get&lt;Health&gt;().Value</c>. Сначала проверь Has или Exists.</summary>
    public T Get<T>() where T : struct, IComponent => Has<T>() ? Entity.GetComponent<T>() : default;
}
