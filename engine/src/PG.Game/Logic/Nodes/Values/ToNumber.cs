using System.Numerics;

namespace PG.Logic;

public static partial class ValuesNodes
{
    /// <summary>Текст — числом («1,5» и «1.5»).</summary>
    [LogicNode("Values", Out = "Value")]
    public static float ToNumber(string text = "0") => PgValue.Number(text);
}
