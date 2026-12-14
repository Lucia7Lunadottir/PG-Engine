using System.Numerics;

namespace PG.Logic;

public static partial class ObjectsNodes
{
    /// <summary>Расстояние между двумя точками в метрах. Объект можно подключить прямо сюда — возьмётся его место.</summary>
    [LogicNode("Objects")] public static float Distance(Vector3 a, Vector3 b) => Vector3.Distance(a, b);
}
