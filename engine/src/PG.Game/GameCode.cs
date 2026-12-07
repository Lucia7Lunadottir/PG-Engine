using System.Reflection;
using PG.Core;
using Entity = Friflo.Engine.ECS.Entity;

namespace PG;

/// <summary>Компонент игры: как добавить его объекту из файла сцены.</summary>
public sealed record GameComponent(string Name, Type Type, Action<Entity, ComponentReader> Put, Action<Entity> Remove);

/// <summary>Компоненты и системы, найденные в коде игры.</summary>
public sealed class GameCode
{
    private readonly List<GameComponent> components = [];
    private readonly List<Func<ISystem>> systems = [];

    public IReadOnlyList<GameComponent> Components => components;
    public IReadOnlyList<Func<ISystem>> Systems => systems;

    public void AddComponent<T>(string name, Func<ComponentReader, T> read) where T : struct, IComponent =>
        components.Add(new GameComponent(name, typeof(T), 
            (entity, values) => entity.AddComponent(read(values)),
            entity => entity.RemoveComponent<T>()));

    public void AddSystem<T>() where T : ISystem, new() => systems.Add(static () => new T());

    /// <summary>Генератор кладёт в каждую игру класс PG.Generated.GameCodeList с методом Fill.</summary>
    public static GameCode Load(Assembly game)
    {
        var code = new GameCode();
        var list = game.GetType("PG.Generated.GameCodeList");
        list?.GetMethod("Fill", BindingFlags.Public | BindingFlags.Static)?.CreateDelegate<Action<GameCode>>()(code);
        return code;
    }
}
