namespace PG;

public sealed partial class VfxNodeGraph
{
    /// <summary>Где стоит объект.</summary>
    [Node(Category = "Input")]
    public sealed class EffectPosition : GraphNode
    {
        [Output]
        public ShaderVector3 Position;
    }
}
