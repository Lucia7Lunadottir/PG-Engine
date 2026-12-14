namespace PG.LogicGraph.Shader;

public static partial class TextureNodes
{
    /// <summary>Картинка, текстура.</summary>
    public static readonly Construct Texture = new("Texture")
    {
        Out = { ["Texture"] = "texture" },
        Fields =
        {
            ["Name"] = Field.Text(""),
            ["File"] = Field.Asset("Texture"),
        },
    };
}
