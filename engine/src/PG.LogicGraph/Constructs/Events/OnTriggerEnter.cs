namespace PG.LogicGraph.Constructs;

public static partial class Events
{
    /// <summary>Вошёл в зону, триггер.</summary>
    public static readonly Construct OnTriggerEnter = new("Events")
    {
        Out = { ["Do"] = "flow", ["Other"] = "object", ["Point"] = "vector3" },
        Outs = { ["Other"] = "contact.Other", ["Point"] = "contact.Point" },
        Event = "contact",
    };
}
