using System.Numerics;

namespace PG.Logic;

public static partial class ObjectsNodes
{
    /// <summary>Удалить объект из сцены.</summary>
    [LogicNode("Objects")] public static void Destroy(ObjectLink target) => target.Destroy();
}
