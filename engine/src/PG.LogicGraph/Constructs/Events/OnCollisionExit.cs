namespace PG.LogicGraph.Constructs;

public static partial class Events
{
    /// <summary>Перестал касаться.</summary>
    public static readonly Construct OnCollisionExit = new("Events")
    {
        Out = { ["Do"] = "flow", ["Other"] = "object", ["Point"] = "vector3" },
        Outs = { ["Other"] = "contact.Other", ["Point"] = "contact.Point" },
        Event = "contact",
    };
}
