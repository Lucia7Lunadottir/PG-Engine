namespace PG;

/// <summary>
/// Shader Graph — вид графа на общем API (docs/GRAPHS.md), как «Диалог» и «Поведение»: узлы — вложенные классы
/// с [Node], по файлу на узел в этой папке. Открывается во вкладке Shader Graph (там просмотр материала),
/// в код шейдера переводит PG.Core/Graphs/ShaderGraph.cs. Справка — docs/SHADERS.md.
/// </summary>
[GraphKind("Shader Graph", File = "pgshader", Window = "shader", Loops = false)]
public sealed partial class ShaderNodeGraph : NodeGraph;
