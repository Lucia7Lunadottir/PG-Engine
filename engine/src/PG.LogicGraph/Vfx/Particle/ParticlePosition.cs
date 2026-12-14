namespace PG.LogicGraph.Vfx;

public static partial class ParticleNodes
{
    /// <summary>Где частица.</summary>
    public static readonly Construct ParticlePosition = new("Particle")
    {
        Out = { ["Position"] = "vec3" },
    };
}
