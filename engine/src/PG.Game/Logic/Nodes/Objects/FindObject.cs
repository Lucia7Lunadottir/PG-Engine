using System.Numerics;

namespace PG.Logic;

public static partial class ObjectsNodes
{
    /// <summary>Объект сцены по имени (первый такой), как GameObject.Find. Не нашёлся — пустая ссылка (Exists — нет).</summary>
    [LogicNode("Objects", Out = "Value")] public static ObjectLink FindObject(string name = "Door") => ObjectLink.Find(name);
}
