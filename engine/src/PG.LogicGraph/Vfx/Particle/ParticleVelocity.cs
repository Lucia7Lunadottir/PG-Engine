namespace PG.LogicGraph.Vfx;

public static partial class ParticleNodes
{
    /// <summary>Скорость частицы.</summary>
    public static readonly Construct ParticleVelocity = new("Particle")
    {
        Out = { ["Velocity"] = "vec3" },
    };
}
