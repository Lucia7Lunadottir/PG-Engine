using System.Numerics;

namespace PG.Logic;

public static partial class ObjectsNodes
{
    /// <summary>Имя объекта, как в «Иерархии».</summary>
    [LogicNode("Objects", Out = "Value")] public static string ObjectName(ObjectLink target) => target.Name;
}
