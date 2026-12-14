namespace PG.LogicGraph.Constructs;

public static partial class Objects
{
    /// <summary>Создать копию префаба, Instantiate.</summary>
    public static readonly Construct Spawn = new("Objects")
    {
        In = { ["Do"] = "flow", ["Position"] = "vector3" },
        Out = { ["Then"] = "flow", ["Spawned"] = "object" },
        Outs = { ["Spawned"] = "spawned_@" },
        Fields =
        {
            ["Prefab"] = Field.Choice("Enemy") with { Source = "variables:Prefab", Tip = "переменная типа Prefab этого графа" },
        },
        Code = "var spawned_@ = %Prefab.Instantiate($Position);",
    };
}
