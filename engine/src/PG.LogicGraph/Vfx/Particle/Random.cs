namespace PG.LogicGraph.Vfx;

public static partial class ParticleNodes
{
    /// <summary>Случайное число, своё у каждой частицы.</summary>
    public static readonly Construct Random = new("Particle")
    {
        In = { ["Min"] = "float", ["Max"] = "float" },
        Out = { ["Value"] = "float" },
        Fields =
        {
            ["Min"] = Field.Float(0),
            ["Max"] = Field.Float(1),
        },
    };
}
