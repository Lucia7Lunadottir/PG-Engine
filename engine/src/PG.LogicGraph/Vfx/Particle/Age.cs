namespace PG.LogicGraph.Vfx;

public static partial class ParticleNodes
{
    /// <summary>Возраст в секундах.</summary>
    public static readonly Construct Age = new("Particle")
    {
        Out = { ["Value"] = "float" },
    };
}
