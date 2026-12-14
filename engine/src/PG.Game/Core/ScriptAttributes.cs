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

/// <summary>Строка — это файл проекта с таким расширением: <c>[Asset("glb")] public string Model;</c></summary>
[AttributeUsage(AttributeTargets.Field)]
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
/// Значение поля узла «Логики», которое в C# нельзя написать значением параметра по умолчанию (цвет):
/// <c>[LogicNode] public static void Paint(ObjectLink target, [Default("#ff8800")] Color color)</c>.
/// </summary>
[AttributeUsage(AttributeTargets.Parameter)]
public sealed class DefaultAttribute(string value) : Attribute
{
    public string Value => value;
}

/// <summary>
/// Строковый параметр узла «Логики» — выбор из списка, а не свободный текст:
/// <c>[LogicNode] public static bool Compare(float a, [Choice("&gt;", "&lt;")] string op, float b)</c>.
/// В редакторе это выпадающее поле узла.
/// </summary>
[AttributeUsage(AttributeTargets.Parameter)]
public sealed class ChoiceAttribute(params string[] options) : Attribute
{
    public string[] Options => options;
}

/// <summary>Строка в несколько строк — большое поле ввода, как [TextArea] в Unity (надпись, сообщение, а не имя).</summary>
[AttributeUsage(AttributeTargets.Parameter | AttributeTargets.Field)]
public sealed class TextAreaAttribute : Attribute;
