namespace PG.LogicGraph.Vfx;

public static partial class ParticleNodes
{
    /// <summary>Быстрота частицы.</summary>
    public static readonly Construct Speed = new("Particle")
    {
        Out = { ["Value"] = "float" },
    };
}
