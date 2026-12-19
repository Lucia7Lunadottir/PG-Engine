namespace PG;

/// <summary>
/// VFX Graph — вид графа на общем API (docs/GRAPHS.md), как Shader Graph и «Диалог»: узлы — вложенные классы с [Node],
/// по файлу на узел в этой папке. Открывается во вкладке VFX Graph, в шейдер частиц переводит PG.Core/Graphs/VfxWriter.cs.
/// Справка — docs/VFX.md.
/// </summary>
[GraphKind("VFX Graph", File = "pgvfx", Window = "vfx", Loops = false)]
public sealed partial class VfxNodeGraph : NodeGraph;
