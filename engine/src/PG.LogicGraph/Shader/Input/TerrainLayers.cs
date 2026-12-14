namespace PG.LogicGraph.Shader;

public static partial class InputNodes
{
    /// <summary>Доли четырёх слоёв краски земли: Layer1…Layer4 в сумме 1. Только у Terrain.</summary>
    public static readonly Construct TerrainLayers = new("Input")
    {
        Out = { ["Layer1"] = "float", ["Layer2"] = "float", ["Layer3"] = "float", ["Layer4"] = "float" },
    };
}
