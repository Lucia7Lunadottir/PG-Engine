namespace PG.LogicGraph.Vfx;

public static partial class ParticleNodes
{
    /// <summary>Размер частицы.</summary>
    public static readonly Construct ParticleSize = new("Particle")
    {
        Out = { ["Value"] = "float" },
    };
}
