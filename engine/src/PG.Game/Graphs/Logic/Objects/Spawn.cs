using System.Numerics;

namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Создать копию префаба, Instantiate.</summary>
    [Node(Category = "Objects")]
    [LogicCode("var spawned_@ = %Prefab.Instantiate($Position);")]
    public sealed class Spawn : GraphNode
    {
        [Input]
        public Flow Do;

        [Input]
        public Vector3 Position;

        [Output]
        public Flow Then;

        [Output]
        [LogicValue("spawned_@")]
        public ObjectLink Spawned;

        [Kind("choice")]
        [ChoiceFrom("variables:Prefab")]
        [Tooltip("переменная типа Prefab этого графа")]
        public string Prefab = "Enemy";
    }
}
