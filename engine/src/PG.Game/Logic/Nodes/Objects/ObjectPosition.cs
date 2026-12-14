using System.Numerics;

namespace PG.Logic;

/// <summary>Узлы раздела Objects «Логики»: найти объект, где он, включить, покрасить, удалить. Узел — свой файл.</summary>
public static partial class ObjectsNodes
{
    /// <summary>Где объект в мире.</summary>
    [LogicNode("Objects", Out = "Value")] public static Vector3 ObjectPosition(ObjectLink target) => target.Position;
}
