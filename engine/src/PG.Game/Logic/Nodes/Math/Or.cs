namespace PG.Logic;

public static partial class MathNodes
{
    /// <summary>Или: истина, если истинен хоть один.</summary>
    [LogicNode("Math")] public static bool Or(bool a, bool b) => a || b;
}
