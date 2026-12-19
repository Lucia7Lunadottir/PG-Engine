namespace PG;

/// <summary>
/// Поля провода: вложенный класс вида графа, наследник этого класса (у вида — не больше одного). Открытые поля —
/// «Свойства» провода, как у узла; в файле — "values" у записи провода. Так у перехода «Аниматора» — условия и время,
/// и так же — у провода любого своего графа.
/// <code>
/// [GraphKind("Квест")] public sealed class QuestGraph : NodeGraph
/// {
///     public sealed class Step : WireFields { public string Flag = ""; }
/// }
/// </code>
/// В игре: <c>wire.As&lt;QuestGraph.Step&gt;().Flag</c>.
/// </summary>
public abstract class WireFields
{
}
