namespace PG.LogicGraph.Constructs;

public static partial class Events
{
    /// <summary>Касается.</summary>
    public static readonly Construct OnCollisionStay = new("Events")
    {
        Out = { ["Do"] = "flow", ["Other"] = "object", ["Point"] = "vector3" },
        Outs = { ["Other"] = "contact.Other", ["Point"] = "contact.Point" },
        Event = "contact",
    };
}
