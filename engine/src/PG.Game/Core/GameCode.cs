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

    private readonly Dictionary<string, Type> behaviours = [], dataTypes = [];

    private readonly Dictionary<string, Type> graphKinds = [];

    /// <summary>Свои виды графов ([GraphKind]) по именам классов: редактору — какие узлы бывают.</summary>
    public IReadOnlyDictionary<string, Type> GraphKinds => graphKinds;

    /// <summary>Вид графа самого движка. Одноимённый вид игры важнее.</summary>
    public void AddGraphKind<T>() where T : NodeGraph, new() => graphKinds[typeof(T).Name] = typeof(T);

    /// <summary>Классы файлов .pgdata по именам.</summary>
    public IReadOnlyDictionary<string, Type> DataTypes => dataTypes;

    /// <summary>Скрипты состояний аниматора по именам классов.</summary>
    public IReadOnlyDictionary<string, Type> Behaviours => behaviours;

    public IReadOnlyList<GameComponent> Components => components;

    /// <summary>Сборка игры, из которой всё найдено (редактору: методы [LogicNode]).</summary>
    public Assembly? Source { get; private set; }
    public IReadOnlyList<Func<ISystem>> Systems => systems;

    /// <summary>Обновить управление в начале кадра.</summary>
    public Action<InputActions> ReadInput { get; private set; } = static _ => { };

    private readonly Dictionary<string, GameCall> calls = [];

    /// <summary>Методы, которые умеют вызывать события: «Door.Open».</summary>
    public IReadOnlyDictionary<string, GameCall> Calls => calls;

    public void AddCall(string component, string method, string kind, Action<Entity, EventArgument> run) =>
        calls[$"{component}.{method}"] = new GameCall(component, method, kind, run);

    private readonly Dictionary<string, List<(string Component, Func<Entity, bool> Has)>> interfaces = [];

    /// <summary>Кто реализует интерфейс: имя интерфейса -> компоненты (IInteractable -> Door, Chest).</summary>
    public IReadOnlyDictionary<string, List<(string Component, Func<Entity, bool> Has)>> Interfaces => interfaces;

    public void AddInterface(string name, string component, Func<Entity, bool> has)
    {
        if (!interfaces.TryGetValue(name, out var list)) interfaces[name] = list = [];
        list.Add((component, has));
    }

    public void AddComponent<T>(string name, Func<ComponentReader, T> read) where T : struct, IComponent =>
        components.Add(new GameComponent(name, typeof(T), 
            (entity, values) => entity.AddComponent(read(values)),
            entity => entity.RemoveComponent<T>()));

    /// <summary>Компонент самого движка.</summary>
    public void Add(GameComponent component) => components.Add(component);

    /// <summary>Скрипт состояний самого движка. Одноимённый скрипт игры важнее.</summary>
    public void AddBehaviour<T>() where T : StateMachineBehaviour => behaviours[typeof(T).Name] = typeof(T);

    public void AddSystem<T>() where T : ISystem, new() => systems.Add(static () => new T());

    public void AddInput<T>() where T : struct, IGameInput<T> =>
        ReadInput += static actions => InputValue<T>.Current = T.Read(actions);

    /// <summary>Генератор кладёт в каждую игру класс PG.Generated.GameCodeList с методом Fill.</summary>
    public static GameCode Load(Assembly game, GameCode? code = null)
    {
        code ??= new GameCode();
        code.Source = game;
        var list = game.GetType("PG.Generated.GameCodeList");
        list?.GetMethod("Fill", BindingFlags.Public | BindingFlags.Static)?.CreateDelegate<Action<GameCode>>()(code);
        foreach (var type in game.GetTypes())
        {
            if (type.IsAbstract || type.GetConstructor(Type.EmptyTypes) is null) continue;
            if (type.IsSubclassOf(typeof(StateMachineBehaviour))) code.behaviours[type.Name] = type;
            else if (type.IsSubclassOf(typeof(GameData))) code.dataTypes[type.Name] = type;
            else if (PG.GraphKinds.IsKind(type)) code.graphKinds[type.Name] = type;
        }
        return code;
    }
}
