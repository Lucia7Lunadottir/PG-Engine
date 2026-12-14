namespace PG.LogicGraph.Constructs;

public static partial class Events
{
    /// <summary>Удар, столкновение.</summary>
    public static readonly Construct OnCollisionEnter = new("Events")
    {
        Out = { ["Do"] = "flow", ["Other"] = "object", ["Point"] = "vector3" },
        Outs = { ["Other"] = "contact.Other", ["Point"] = "contact.Point" },
        Event = "contact",
    };
}
