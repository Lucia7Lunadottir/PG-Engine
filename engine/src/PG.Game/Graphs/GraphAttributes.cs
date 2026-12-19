namespace PG;

/// <summary>
/// Свой вид графа (как Graph Toolkit): класс-наследник <see cref="NodeGraph"/> с этим атрибутом. Редактор находит его сам,
/// в «Проекте» появляется «Новый … » и вкладка «Граф» открывает такие файлы. Узлы — вложенные классы с [Node].
/// <code>[GraphKind("Диалог", File = "pgdialogue")] public sealed class DialogueGraph : NodeGraph { … }</code>
/// </summary>
[AttributeUsage(AttributeTargets.Class)]
public sealed class GraphKindAttribute(string title) : Attribute
{
    /// <summary>Как граф называется в редакторе.</summary>
    public string Title => title;

    /// <summary>Расширение файла без точки, например "pgdialogue". Пусто — "pg" и имя класса маленькими буквами.</summary>
    public string File { get; init; } = "";
}

/// <summary>
/// Узел графа: вложенный класс-наследник <see cref="GraphNode"/>. Поля с [Input] и [Output] — кружки, остальные
/// открытые поля — «Свойства» узла (те же виды, что у компонентов: числа, текст, ссылки на объекты и файлы).
/// </summary>
[AttributeUsage(AttributeTargets.Class)]
public sealed class NodeAttribute(string title = "") : Attribute
{
    /// <summary>Заголовок узла на поле. Пусто — имя класса.</summary>
    public string Title => title;

    /// <summary>Группа в поиске узлов. Пусто — название графа.</summary>
    public string Category { get; init; } = "";

    /// <summary>Что узел делает: подсказка в поиске узлов.</summary>
    public string Tip { get; init; } = "";

    /// <summary>
    /// Поля, значения которых видны в заголовке перед его названием: <c>Label = [nameof(Not), nameof(When)]</c> → «Not SeesTarget · Переход».
    /// Включённое поле да/нет показывает своё имя, выключенное — ничего. Пусто — поле Name, если оно есть.
    /// </summary>
    public string[] Label { get; init; } = [];
}

/// <summary>Кружок-вход узла. Тип поля — тип провода: <see cref="Flow"/> — порядок, остальное — значение.</summary>
[AttributeUsage(AttributeTargets.Field)]
public sealed class InputAttribute : Attribute;

/// <summary>Кружок-выход узла. Тип поля — тип провода: <see cref="Flow"/> — порядок, остальное — значение.</summary>
[AttributeUsage(AttributeTargets.Field)]
public sealed class OutputAttribute : Attribute
{
    /// <summary>
    /// Из белого выхода — много проводов (у состояния несколько переходов). Без этого — один: новый провод заменяет прежний.
    /// Все концы — <see cref="GraphNode.FollowAll"/>.
    /// </summary>
    public bool Many { get; init; }
}

/// <summary>Белый провод: «что дальше». Во вход такого кружка можно подвести много проводов, из выхода — один (или много, [Output(Many = true)]).</summary>
public readonly struct Flow;
