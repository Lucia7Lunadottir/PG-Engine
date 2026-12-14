namespace PG.LogicGraph.Vfx;

public static partial class ParticleNodes
{
    /// <summary>Прожитая часть жизни, от 0 до 1.</summary>
    public static readonly Construct Life = new("Particle")
    {
        Out = { ["Value"] = "float" },
    };
}
