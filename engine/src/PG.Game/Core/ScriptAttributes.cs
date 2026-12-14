namespace PG;

/// <summary>Ползунок в «Свойствах»: от и до.</summary>
[AttributeUsage(AttributeTargets.Field)]
public sealed class RangeAttribute(float min, float max) : Attribute
{
    public float Min => min;
    public float Max => max;
}

/// <summary>Заголовок над полем в «Свойствах».</summary>
[AttributeUsage(AttributeTargets.Field)]
public sealed class HeaderAttribute(string text) : Attribute
{
    public string Text => text;

    /// <summary>Показывать заголовок, только пока это поле пустое: <c>[Header("Clips", ShowIfEmpty = "Controller")]</c>.</summary>
    public string ShowIfEmpty { get; init; } = "";
}

/// <summary>Подсказка, когда навели мышь на поле.</summary>
[AttributeUsage(AttributeTargets.Field)]
public sealed class TooltipAttribute(string text) : Attribute
{
    public string Text => text;
}

/// <summary>Показать в редакторе закрытое поле. Для скриптов состояний аниматора.</summary>
[AttributeUsage(AttributeTargets.Field)]
public sealed class SerializeFieldAttribute : Attribute;

/// <summary>Не показывать поле в «Свойствах».</summary>
[AttributeUsage(AttributeTargets.Field)]
public sealed class HideInInspectorAttribute : Attribute;

/// <summary>Строка — это файл проекта с таким расширением: <c>[Asset("glb")] public string Model;</c>, у узла «Логики» — параметр.</summary>
[AttributeUsage(AttributeTargets.Field | AttributeTargets.Parameter)]
public sealed class AssetAttribute(params string[] extensions) : Attribute
{
    public string[] Extensions => extensions;
}

/// <summary>
/// Метод — узел «Логики» этого проекта (как BlueprintCallable): <c>[LogicNode] public static void Heal(ObjectLink target, float amount)</c>.
/// Метод должен быть <c>public static</c>. Параметры — входы узла; без результата — действие (белые провода Do и Then),
/// с результатом — значение (выход Result). Типы: float, int, bool, string, Vector3, Color, ObjectLink и их массивы.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class LogicNodeAttribute(string category = "", string tip = "") : Attribute
{
    /// <summary>Группа в поиске узлов; пусто — имя класса.</summary>
    public string Category => category;

    /// <summary>Подсказка у узла.</summary>
    public string Tip => tip;

    /// <summary>Имя выхода-значения: <c>Result</c>, у некоторых узлов — <c>Value</c> (так подключены старые графы).</summary>
    public string Out { get; init; } = "Result";
}

/// <summary>
/// Значение по умолчанию, которое в C# нельзя написать значением параметра (цвет), или значение поля встроенного
/// компонента в «Свойствах»:
/// <c>[LogicNode] public static void Paint(ObjectLink target, [Default("#ff8800")] Color color)</c>,
/// <c>[Default(1f)] public float Volume;</c>, <c>[Default(0, 1, 0)] public Vector3 Up;</c>.
/// </summary>
[AttributeUsage(AttributeTargets.Parameter | AttributeTargets.Field)]
public sealed class DefaultAttribute : Attribute
{
    public DefaultAttribute(string value) => Value = value;

    public DefaultAttribute(float value) => Value = value;

    public DefaultAttribute(int value) => Value = value;

    public DefaultAttribute(bool value) => Value = value;

    /// <summary>Vector2: два числа.</summary>
    public DefaultAttribute(float x, float y) => Value = new[] { x, y };

    /// <summary>Vector3: три числа.</summary>
    public DefaultAttribute(float x, float y, float z) => Value = new[] { x, y, z };

    public object Value { get; }
}

/// <summary>
/// Строковый параметр узла «Логики» — выбор из списка, а не свободный текст:
/// <c>[LogicNode] public static bool Compare(float a, [Choice("&gt;", "&lt;")] string op, float b)</c>.
/// В редакторе это выпадающее поле узла.
/// </summary>
[AttributeUsage(AttributeTargets.Parameter | AttributeTargets.Field)]
public sealed class ChoiceAttribute(params string[] options) : Attribute
{
    public string[] Options => options;
}

/// <summary>Строка в несколько строк — большое поле ввода, как [TextArea] в Unity (надпись, сообщение, а не имя).</summary>
[AttributeUsage(AttributeTargets.Parameter | AttributeTargets.Field)]
public sealed class TextAreaAttribute : Attribute;
