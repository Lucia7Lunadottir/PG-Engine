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

    /// <summary>
    /// В какой вкладке редактора открываются файлы: пусто — общая вкладка «Граф». У Shader Graph — "shader": там же
    /// просмотр материала; у VFX Graph — "vfx", у «Логики» — "logic". Узлы описываются одинаково, вкладка добавляет своё.
    /// </summary>
    public string Window { get; init; } = "";

    /// <summary>
    /// Можно ли проводам замыкаться в круг. Диалог возвращается к прежней реплике, «Поведение» ходит по кругу — можно
    /// (так по умолчанию). Shader Graph, VFX Graph и «Логика» считают значения по проводам: круг сделал бы бесконечный
    /// счёт — у них <c>Loops = false</c>, редактор такой провод не проведёт.
    /// </summary>
    public bool Loops { get; init; } = true;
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

    /// <summary>
    /// Имя узла в файле графа. Пусто — имя класса. Нужно, когда имя класса занято: в C# поле не может называться так же,
    /// как его класс (узел Color с полем Color), а вложенный класс Min закрыл бы атрибут [Min] во всём графе.
    /// </summary>
    public string Name { get; init; } = "";

    /// <summary>
    /// Как рисовать: "frame" — рамка-комментарий, "reroute" — точка на проводе, "group" — группа узлов (вложенный граф:
    /// двойной щелчок открывает, G собирает выделенное; в игре — <see cref="GraphNode.InGroup"/>). Пусто — обычный узел.
    /// </summary>
    public string Look { get; init; } = "";
}

/// <summary>
/// Кружок-вход узла. Тип поля — тип провода: <see cref="Flow"/> — порядок, остальное — значение.
/// <code>[Input] public Flow In;</code>
/// Вход со значением, которое вписывают в узел, пока провод не подключён (как в Shader Graph), — <see cref="InputAttribute{TPort}"/>.
/// </summary>
[AttributeUsage(AttributeTargets.Field)]
public class InputAttribute : Attribute
{
    /// <summary>Тип провода, если он не тип поля; null — тип поля.</summary>
    public virtual Type? Port => null;
}

/// <summary>
/// Вход со значением: провод типа TPort, а пока провод не подключён — значение этого поля, его правят в «Свойствах» узла.
/// <code>[Input&lt;float&gt;] public float Scale = 1;</code> <code>[Input&lt;AnyValue&gt;] public float X;</code> (провод любого типа, число в узле).
/// </summary>
[AttributeUsage(AttributeTargets.Field)]
public sealed class InputAttribute<TPort> : InputAttribute
{
    public override Type? Port => typeof(TPort);
}

/// <summary>
/// Кружок-выход узла. Тип поля — тип провода: <see cref="Flow"/> — порядок, остальное — значение.
/// Поле с [Input] и [Output] сразу — сквозной кружок: что пришло, то и ушло дальше (поток частиц).
/// </summary>
[AttributeUsage(AttributeTargets.Field)]
public class OutputAttribute : Attribute
{
    /// <summary>
    /// Из белого выхода — много проводов (у состояния несколько переходов). Без этого — один: новый провод заменяет прежний.
    /// Все концы — <see cref="GraphNode.FollowAll"/>.
    /// </summary>
    public bool Many { get; init; }

    /// <summary>Тип провода, если он не тип поля; null — тип поля.</summary>
    public virtual Type? Port => null;
}

/// <summary>Выход со значением, которое вписывают в узел (узел-число: <c>[Output&lt;float&gt;] public float Value;</c>).</summary>
[AttributeUsage(AttributeTargets.Field)]
public sealed class OutputAttribute<TPort> : OutputAttribute
{
    public override Type? Port => typeof(TPort);
}

/// <summary>
/// Своё для вкладки вида: запись в описании узла, которую читает она или её сборщик (у «Логики» — код узла:
/// <see cref="LogicCodeAttribute"/>). Свой атрибут — наследник с ключом: <c>class LogicCode(string code) : NodeDataAttribute("code", code)</c>.
/// </summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = true)]
public abstract class NodeDataAttribute(string key, object value) : Attribute
{
    public string Key => key;

    public object Value => value;
}

/// <summary>То же для кружка: в описании узла — {ключ: {кружок: значение}} (у «Логики» — что отдаёт выход: <see cref="LogicValueAttribute"/>).</summary>
[AttributeUsage(AttributeTargets.Field, AllowMultiple = true)]
public abstract class PortDataAttribute(string key, string value) : Attribute
{
    public string Key => key;

    public string Value => value;
}

/// <summary>
/// Тип провода, который не тип C#: структура-метка с этим атрибутом (<see cref="AnyValue"/>, <see cref="ShaderVector3"/>…).
/// Имя — как провод называется у редактора: по нему цвет кружка и что с чем соединяется.
/// </summary>
[AttributeUsage(AttributeTargets.Struct)]
public sealed class GraphPortAttribute(string name) : Attribute
{
    public string Name => name;
}

/// <summary>Белый провод: «что дальше». Во вход такого кружка можно подвести много проводов, из выхода — один (или много, [Output(Many = true)]).</summary>
public readonly struct Flow;
