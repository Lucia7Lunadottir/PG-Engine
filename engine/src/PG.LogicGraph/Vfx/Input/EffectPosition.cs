namespace PG.LogicGraph.Vfx;

public static partial class InputNodes
{
    /// <summary>Где стоит объект.</summary>
    public static readonly Construct EffectPosition = new("Input")
    {
        Out = { ["Position"] = "vec3" },
    };
}
