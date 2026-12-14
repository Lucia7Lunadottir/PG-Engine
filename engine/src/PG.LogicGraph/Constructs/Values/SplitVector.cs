namespace PG.LogicGraph.Constructs;

public static partial class Values
{
    /// <summary>Разобрать вектор на X, Y, Z.</summary>
    public static readonly Construct SplitVector = new("Values")
    {
        In = { ["Vector"] = "vector3" },
        Out = { ["X"] = "float", ["Y"] = "float", ["Z"] = "float" },
        Outs = { ["X"] = "($Vector).X", ["Y"] = "($Vector).Y", ["Z"] = "($Vector).Z" },
    };
}
