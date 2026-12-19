namespace PG;

public sealed partial class VfxNodeGraph
{
    /// <summary>Кривая по жизни.</summary>
    [Node(Category = "Over life")]
    public sealed class Curve : GraphNode
    {
        [Input]
        public float T;

        [Output]
        public float Value;

        [Kind("ramp")]
        [CurveDefault(0f, 1f, 1f, 0f)]
        public float[] Points = [];
    }
}
