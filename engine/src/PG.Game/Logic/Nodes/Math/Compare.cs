namespace PG.Logic;

public static partial class MathNodes
{
    /// <summary>Сравнить два числа: больше, меньше, равно…</summary>
    [LogicNode("Math")]
    public static bool Compare(float a, [Choice(">", "<", ">=", "<=", "==", "!=")] string op = ">", float b = 0) => op switch
    {
        ">" => a > b,
        "<" => a < b,
        ">=" => a >= b,
        "<=" => a <= b,
        "==" => a == b,
        "!=" => a != b,
        _ => false,
    };
}
