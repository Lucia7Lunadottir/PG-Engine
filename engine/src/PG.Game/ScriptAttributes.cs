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
