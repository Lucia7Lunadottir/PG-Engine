using System.Numerics;

namespace PG.Logic;

public static partial class ObjectsNodes
{
    /// <summary>Есть ли такой объект: ссылка не пустая и объект не удалён.</summary>
    [LogicNode("Objects")] public static bool Exists(ObjectLink target) => target.Exists;
}
