using System.Numerics;

namespace PG.Logic;

public static partial class ObjectsNodes
{
    /// <summary>Включён ли объект — он сам и все его родители (activeInHierarchy).</summary>
    [LogicNode("Objects")] public static bool IsActive(ObjectLink target) => target.Active;
}
