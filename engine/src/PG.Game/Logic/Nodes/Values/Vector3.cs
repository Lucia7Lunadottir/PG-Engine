using System.Numerics;

namespace PG.Logic;

public static partial class ValuesNodes
{
    /// <summary>Три числа.</summary>
    [LogicNode("Values", Out = "Value")]
    public static Vector3 Vector3(float x = 0, float y = 0, float z = 0) => new Vector3(x, y, z);
}
