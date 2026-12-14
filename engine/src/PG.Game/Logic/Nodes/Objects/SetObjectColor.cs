using System.Numerics;

namespace PG.Logic;

public static partial class ObjectsNodes
{
    /// <summary>Покрасить объект: цвет материала его Mesh Renderer.</summary>
    [LogicNode("Objects")]
    public static void SetObjectColor(ObjectLink target, [Default("#ff8800")] Color color) => target.MeshRenderer.Material.Color = color;
}
