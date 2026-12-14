namespace PG.Logic;

public static partial class MathNodes
{
    /// <summary>Не: истина становится ложью, ложь — истиной (bool = !bool).</summary>
    [LogicNode("Math")] public static bool Not(bool a) => !a;
}
