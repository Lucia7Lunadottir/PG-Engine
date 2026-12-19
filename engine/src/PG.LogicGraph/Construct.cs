namespace PG.LogicGraph;

/// <summary>
/// Узел-конструкция «Логики» — то, что не обычный метод: ветвление, цикл, событие, переменная, ожидание (её решение 14.12:
/// узлы на C#, без JSON). Обычные узлы — методы с [LogicNode] в PG.Game/Logic/Nodes; конструкции — поля Construct в
/// PG.LogicGraph/Constructs, по файлу на узел. Имя узла — имя поля. Тем же видом описаны узлы Shader Graph
/// VFX Graph (PG.LogicGraph/Vfx): у них только кружки, поля и раздел. Shader Graph уже на общем API графов (PG.Game/Graphs/Shader).
/// <para>
/// In и Out — кружки: «flow» — белый провод порядка действий, остальное — тип значения. Fields — поля на самом узле.
/// Code — строка действия, Expr — выражение значения: $Порт — значение входа, %Поле — текст поля, @ — номер узла.
/// </para>
/// </summary>
public sealed class Construct(string category)
{
    /// <summary>Раздел в поиске узлов: Flow, Events, Values…</summary>
    public string Category { get; } = category;

    public Dictionary<string, string> In { get; } = [];

    public Dictionary<string, string> Out { get; } = [];

    public Dictionary<string, Field> Fields { get; } = [];

    /// <summary>Своё выражение у каждого выхода-значения (касание: Other — contact.Other).</summary>
    public Dictionary<string, string> Outs { get; } = [];

    /// <summary>Действие: строка C#.</summary>
    public string? Code { get; init; }

    /// <summary>Значение: выражение C#.</summary>
    public string? Expr { get; init; }

    /// <summary>Событие, с которого начинается цепочка: start, update, button, contact, method, callback.</summary>
    public string? Event { get; init; }

    /// <summary>Что лежит в массиве на выходе: object, vector3 — чтобы элемент подключался куда нужно.</summary>
    public string? Items { get; init; }

    /// <summary>Метод, который зовёт движок (у событий callback): OnTurnStart.</summary>
    public string? Method { get; init; }

    /// <summary>Узел ветвится, как Branch, по этому выражению («получилось?»).</summary>
    public string? Branch { get; init; }

    /// <summary>Как рисовать: frame — рамка-комментарий, reroute — точка на проводе.</summary>
    public string? Look { get; init; }

    /// <summary>Узел — переменная графа (поле компонента).</summary>
    public bool Variable { get; init; }

    /// <summary>Узлу нужен ввод (кнопки).</summary>
    public bool Input { get; init; }
}

/// <summary>
/// Поле на узле: вид, значение по умолчанию, пределы, откуда список, подсказка.
/// <c>Field.Float(1) with { Min = 0, Max = 3600 }</c> — число от 0 до 3600, сначала 1.
/// </summary>
public sealed record Field(string Kind, object? Default)
{
    public double? Min { get; init; }

    public double? Max { get; init; }

    /// <summary>Откуда список выбора: variables, types, components… (редактор, core/logic/choices.py).</summary>
    public string? Source { get; init; }

    public string? Tip { get; init; }

    public string[]? Options { get; init; }

    /// <summary>Текст в несколько строк.</summary>
    public bool Lines { get; init; }

    /// <summary>Показывать, только если другое поле узла равно одному из значений.</summary>
    public Dictionary<string, object[]>? When { get; init; }

    /// <summary>У списка: поля одной строки.</summary>
    public Dictionary<string, Field>? Item { get; init; }

    public static Field Bool(bool value) => new("bool", value);

    public static Field Float(double value) => new("float", value);

    public static Field Int(int value) => new("int", value);

    public static Field Text(string value) => new("str", value);

    public static Field Color(string value) => new("color", value);

    public static Field Vec3(double x, double y, double z) => new("vec3", new[] { x, y, z });

    /// <summary>Выбор из списка, который даёт редактор (переменные графа, типы, компоненты…); можно вписать своё.</summary>
    public static Field Choice(string value) => new("choice", value);

    public static Field Enum(string value) => new("enum", value);

    public static Field List() => new("list", Array.Empty<object>());

    public static Field Hidden(object? value) => new("hidden", value);

    /// <summary>Ссылка на ассет (её правило 14.12: ассеты — ссылками, не текстом): Asset("Texture") — выбор картинки
    /// проекта, как поле TextureLink. Какие файлы подходят, редактор берёт у самой ссылки (PG.Game/Core/Assets).</summary>
    public static Field Asset(string kind) => new("asset:" + kind, "");

    /// <summary>Переход цветов: точки [где 0..1, цвет, прозрачность].</summary>
    public static Field Gradient(params object[][] points) => new("gradient", points);

    /// <summary>Кривая: точки [где 0..1, значение].</summary>
    public static Field Ramp(params object[][] points) => new("ramp", points);
}
