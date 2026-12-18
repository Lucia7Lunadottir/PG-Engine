using System.Numerics;

namespace PG.Logic;

public static partial class ObjectsNodes
{
    /// <summary>
    /// Пройти по кругу вокруг точки на столько градусов, как RotateAround в Unity (вокруг вертикали, плюс — по часовой сверху).
    /// Каждый кадр: градусы в секунду × Delta.
    /// </summary>
    [LogicNode("Objects")]
    public static void RotateAround(ObjectLink who, Vector3 point, float degrees)
    {
        if (!who.Has<Transform>()) return;
        var place = who.Get<Transform>();
        place.RotateAround(point, Vector3.UnitY, degrees);
        who.Set(place);
    }
}
