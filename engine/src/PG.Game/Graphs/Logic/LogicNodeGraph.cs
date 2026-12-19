namespace PG;

/// <summary>
/// «Логика» (как Blueprint) — вид графа на общем API (docs/GRAPHS.md), как Shader Graph и «Диалог». Здесь конструкции:
/// ветвления, циклы, события, переменные — по файлу на узел; что узел пишет в C# — атрибуты LogicAttributes.cs.
/// Обычные узлы-действия — методы с [LogicNode] в PG.Game/Logic/Nodes (её решение 14.12): редактор кладёт их в ту же вкладку.
/// Граф собирает в компонент C# engine/src/PG.LogicGraph. Справка — docs/LOGIC.md.
/// </summary>
[GraphKind("Логика", File = "pglogic", Window = "logic", Loops = false)]
public sealed partial class LogicNodeGraph : NodeGraph;
