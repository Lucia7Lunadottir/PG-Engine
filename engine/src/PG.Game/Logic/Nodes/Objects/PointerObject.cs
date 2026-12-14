using System.Numerics;

namespace PG.Logic;

public static partial class ObjectsNodes
{
    /// <summary>Объект под мышью (или под пальцем); никого — пустая ссылка.</summary>
    [LogicNode("Objects", Out = "Value")] public static ObjectLink PointerObject() => Pointer.Object;
}
