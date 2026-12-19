namespace PG;

/// <summary>
/// Слой графа: несколько графов в одном файле (слои «Аниматора»: тело, руки, лицо). Вложенный класс вида-наследник
/// этого класса включает слои; его открытые поля — «Свойства» слоя (вес, маска). У вида — не больше одного такого класса.
/// <code>
/// [GraphKind("Движения")] public sealed class MovesGraph : NodeGraph
/// {
///     public sealed class Layer : GraphLayer { [Range(0, 1)] public float Weight = 1; }
/// }
/// </code>
/// В игре: <c>graph.Layers</c>, <c>node.Layer</c>, <c>layer.As&lt;MovesGraph.Layer&gt;().Weight</c>.
/// </summary>
public abstract class GraphLayer
{
    internal readonly List<GraphNode> nodes = [];

    /// <summary>id слоя в файле.</summary>
    public string Id { get; internal set; } = "";

    /// <summary>Имя слоя (вкладка над полем).</summary>
    public string Name { get; internal set; } = "";

    /// <summary>Узлы слоя.</summary>
    public IReadOnlyList<GraphNode> Nodes => nodes;

    /// <summary>Слой своим классом: <c>layer.As&lt;MovesGraph.Layer&gt;()</c>.</summary>
    public T As<T>() where T : GraphLayer => (T)this;
}
