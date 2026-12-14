using Friflo.Engine.ECS;

namespace PG;

/// <summary>
/// Компонент сняли с объекта и вернули (клип выключил его галочку, «Light.Enabled»): компонент из кода возвращается
/// с тем же состоянием, что был, — как enabled в Unity, а не заново из сцены.
/// </summary>
public sealed partial class World
{
    private static readonly Dictionary<Type, (Func<Entity, object?> Take, Action<Entity, object> Give)> boxes = [];

    /// <summary>Что сейчас в компоненте объекта (копия); null — такого компонента у объекта нет или он не из кода.</summary>
    public object? Take(Entity entity, string component) =>
        !entity.IsNull && known.TryGetValue(component, out var about) ? Box(about.Type).Take(entity) : null;

    /// <summary>Вернуть компоненту то, что взяли Take.</summary>
    public void Give(Entity entity, string component, object value)
    {
        if (!entity.IsNull && known.TryGetValue(component, out var about) && value.GetType() == about.Type)
            Box(about.Type).Give(entity, value);
    }

    private static (Func<Entity, object?> Take, Action<Entity, object> Give) Box(Type type)
    {
        if (boxes.TryGetValue(type, out var made)) return made;
        var take = typeof(World).GetMethod(nameof(TakeOne), System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.MakeGenericMethod(type);
        var give = typeof(World).GetMethod(nameof(GiveOne), System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.MakeGenericMethod(type);
        return boxes[type] = (take.CreateDelegate<Func<Entity, object?>>(), give.CreateDelegate<Action<Entity, object>>());
    }

    private static object? TakeOne<T>(Entity entity) where T : struct, IComponent =>
        entity.HasComponent<T>() ? entity.GetComponent<T>() : null;

    private static void GiveOne<T>(Entity entity, object value) where T : struct, IComponent
    {
        if (entity.HasComponent<T>()) entity.GetComponent<T>() = (T)value;
    }
}
