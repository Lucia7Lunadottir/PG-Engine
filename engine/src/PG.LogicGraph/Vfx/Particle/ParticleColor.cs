namespace PG.LogicGraph.Vfx;

public static partial class ParticleNodes
{
    /// <summary>Цвет частицы.</summary>
    public static readonly Construct ParticleColor = new("Particle")
    {
        Out = { ["RGB"] = "vec3" },
    };
}
