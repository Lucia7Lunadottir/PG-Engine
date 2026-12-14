using System.Numerics;

namespace PG.Logic;

public static partial class ObjectsNodes
{
    /// <summary>Включить или выключить объект вместе с детьми, как SetActive в Unity. Сработает в конце кадра.</summary>
    [LogicNode("Objects")] public static void SetActive(ObjectLink target, bool on) => target.SetActive(on);
}
