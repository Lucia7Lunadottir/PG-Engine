using System.Collections.Concurrent;
using System.Numerics;

namespace PG.Core.Graphs;

/// <summary>
/// Общие числа шейдеров (Shader.SetGlobal… в PG.Game): одно имя — одно значение у всех материалов, в чьём графе есть
/// значение с этим именем. Ветер, время суток, уровень воды, сила дождя — один вызов на всю сцену.
/// </summary>
public static class ShaderGlobals
{
    private static readonly ConcurrentDictionary<string, Vector3> values = new();
    private static int version;

    /// <summary>Растёт с каждой правкой: рисование знает, что пора разослать.</summary>
    public static int Version => Volatile.Read(ref version);

    public static IReadOnlyDictionary<string, Vector3> All => values;

    public static void Set(string name, Vector3 value)
    {
        if (values.TryGetValue(name, out var old) && old == value) return;
        values[name] = value;
        Interlocked.Increment(ref version);
    }

    public static Vector3 Get(string name) => values.GetValueOrDefault(name);

    /// <summary>Игра остановилась: общие числа прошлого запуска не нужны.</summary>
    public static void Clear()
    {
        values.Clear();
        Interlocked.Increment(ref version);
    }
}
