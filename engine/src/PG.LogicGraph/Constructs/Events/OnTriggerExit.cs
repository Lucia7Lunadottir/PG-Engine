namespace PG.LogicGraph.Constructs;

public static partial class Events
{
    /// <summary>Вышел из зоны, триггер.</summary>
    public static readonly Construct OnTriggerExit = new("Events")
    {
        Out = { ["Do"] = "flow", ["Other"] = "object", ["Point"] = "vector3" },
        Outs = { ["Other"] = "contact.Other", ["Point"] = "contact.Point" },
        Event = "contact",
    };
}
