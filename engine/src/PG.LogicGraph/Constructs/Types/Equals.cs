namespace PG.LogicGraph.Constructs;

public static partial class Types
{
    /// <summary>Равны ли (числа, текст, объекты, перечисления, структуры).</summary>
    public static new readonly Construct Equals = new("Types")
    {
        In = { ["A"] = "any", ["B"] = "any" },
        Out = { ["Result"] = "bool" },
        Expr = "PgValue.Same($A, $B)",
    };
}
