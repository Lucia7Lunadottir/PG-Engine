using System.Numerics;

namespace PG.Logic;

public static partial class ObjectsNodes
{
    /// <summary>Поставить объект в точку (его Transform.Position).</summary>
    [LogicNode("Objects")]
    public static void SetObjectPosition(ObjectLink target, Vector3 position)
    {
        var place = target.Get<Transform>();
        place.Position = position;
        target.Set(place);
    }
}
