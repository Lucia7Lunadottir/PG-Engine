namespace PG.Logic;

public static partial class MathNodes
{
    /// <summary>И: истина, только если истинны оба.</summary>
    [LogicNode("Math")] public static bool And(bool a = true, bool b = true) => a && b;
}
