namespace PG.LogicGraph.Vfx;

public static partial class ParticleNodes
{
    /// <summary>Номер частицы.</summary>
    public static readonly Construct Index = new("Particle")
    {
        Out = { ["Value"] = "float" },
    };
}
