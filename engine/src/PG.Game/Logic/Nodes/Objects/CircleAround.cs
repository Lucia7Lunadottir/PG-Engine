namespace PG.Logic;

public static partial class ObjectsNodes
{
    /// <summary>Кружить вокруг цели, как волк вокруг добычи: радиус в метрах, скорость в метрах в секунду.</summary>
    [LogicNode("Objects")] public static void CircleAround(ObjectLink who, ObjectLink target, float radius, float speed, bool clockwise) => who.CircleAround(target, radius, speed, clockwise);
}
