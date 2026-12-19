namespace PG;

// Что узел «Логики» пишет в C#. Граф «Логики» не исполняется по узлам: сборщик (engine/src/PG.LogicGraph) превращает его
// в обычный компонент. В строках: $Вход — значение входа, %Поле — текст поля узла, @ — номер узла. Справка — docs/LOGIC.md.

/// <summary>Действие узла: строка C#. <c>[LogicCode("%Name = $Value;")]</c></summary>
public sealed class LogicCodeAttribute(string code) : NodeDataAttribute("code", code);

/// <summary>Значение узла: выражение C#. <c>[LogicExpression("$A + $B")]</c></summary>
public sealed class LogicExpressionAttribute(string expression) : NodeDataAttribute("expr", expression);

/// <summary>Событие, с которого начинается цепочка: start, update, button, contact, method, callback.</summary>
public sealed class LogicEventAttribute(string kind) : NodeDataAttribute("event", kind);

/// <summary>Что лежит в списке на выходе (object, vector3) — чтобы элемент подключался куда нужно.</summary>
public sealed class LogicItemsAttribute(string kind) : NodeDataAttribute("items", kind);

/// <summary>Метод, который зовёт движок (у событий callback): OnTurnStart.</summary>
public sealed class LogicMethodAttribute(string name) : NodeDataAttribute("method", name);

/// <summary>Узел ветвится, как Branch, по этому выражению («получилось?»).</summary>
public sealed class LogicBranchAttribute(string expression) : NodeDataAttribute("branch", expression);

/// <summary>Узел — переменная графа (поле компонента).</summary>
public sealed class LogicVariableAttribute() : NodeDataAttribute("variable", true);

/// <summary>Узлу нужен ввод (кнопки).</summary>
public sealed class LogicNeedsInputAttribute() : NodeDataAttribute("input", true);

/// <summary>Что отдаёт этот выход: своё выражение (касание: <c>[LogicValue("contact.Other")]</c>).</summary>
public sealed class LogicValueAttribute(string expression) : PortDataAttribute("outs", expression);
