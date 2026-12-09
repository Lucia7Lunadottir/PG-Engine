using System.Globalization;
using System.Numerics;
using PG.Pages;

namespace PG.UIElements;

/// <summary>Число в поле ввода. Неправильный ввод — остаётся прежнее число.</summary>
public class FloatField : BaseField<float>
{
    public FloatField() : this((string?)null) { }

    public FloatField(string? label) : base(label, Input()) => AddToClassList("unity-float-field");

    internal static UiElement Input()
    {
        var input = new UiElement("input");
        input.Set("value", "0");
        return input;
    }

    protected override float Read() => float.TryParse(Field.Get("value").Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : 0;

    protected override void Write(float v) => Field.Set("value", Text(v));
}

public class IntegerField : BaseField<int>
{
    public IntegerField() : this((string?)null) { }

    public IntegerField(string? label) : base(label, FloatField.Input()) => AddToClassList("unity-integer-field");

    protected override int Read() => int.TryParse(Field.Get("value"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : 0;

    protected override void Write(int v) => Field.Set("value", v.ToString(CultureInfo.InvariantCulture));
}

/// <summary>Три числа в ряд: X, Y, Z.</summary>
public class Vector3Field : VisualElement, INotifyValueChanged<Vector3>, IMixedValue
{
    /// <summary>Разные у выделенных — «—» в каждом числе.</summary>
    public bool showMixedValue
    {
        get => x.showMixedValue;
        set { foreach (var f in new[] { x, y, z }) f.showMixedValue = value; }
    }

    private readonly FloatField x = new("X"), y = new("Y"), z = new("Z");
    private Vector3 last;

    public Vector3Field() : this(null) { }

    public Vector3Field(string? label)
    {
        AddToClassList("unity-vector3-field");
        style.flexDirection = FlexDirection.Row;
        style.alignItems = Align.Center;
        if (!string.IsNullOrEmpty(label))
        {
            var title = new Label(label);
            title.style.minWidth = 120;
            Add(title);
        }
        foreach (var part in new[] { x, y, z })
        {
            part.style.flexGrow = 1;
            if (part.labelElement is { } letter) letter.style.minWidth = 14;     // X, Y, Z — узкие подписи
            part.RegisterValueChangedCallback(_ => Changed());
            Add(part);
        }
    }

    public Vector3 value
    {
        get => new(x.value, y.value, z.value);
        set
        {
            if (value == this.value) return;
            var before = this.value;
            SetValueWithoutNotify(value);
            Send(new ChangeEvent<Vector3> { previousValue = before, newValue = value });
        }
    }

    public void SetValueWithoutNotify(Vector3 v)
    {
        x.SetValueWithoutNotify(v.X);
        y.SetValueWithoutNotify(v.Y);
        z.SetValueWithoutNotify(v.Z);
        last = v;
    }

    private void Changed()
    {
        var now = value;
        if (now == last) return;
        var before = last;
        last = now;
        Send(new ChangeEvent<Vector3> { previousValue = before, newValue = now });
    }
}

/// <summary>Два числа в ряд: X, Y.</summary>
public class Vector2Field : VisualElement, INotifyValueChanged<Vector2>, IMixedValue
{
    /// <summary>Разные у выделенных — «—» в каждом числе.</summary>
    public bool showMixedValue
    {
        get => x.showMixedValue;
        set { foreach (var f in new[] { x, y }) f.showMixedValue = value; }
    }

    private readonly FloatField x = new("X"), y = new("Y");
    private Vector2 last;

    public Vector2Field() : this(null) { }

    public Vector2Field(string? label)
    {
        AddToClassList("unity-vector2-field");
        style.flexDirection = FlexDirection.Row;
        style.alignItems = Align.Center;
        if (!string.IsNullOrEmpty(label))
        {
            var title = new Label(label);
            title.style.minWidth = 120;
            Add(title);
        }
        foreach (var part in new[] { x, y })
        {
            part.style.flexGrow = 1;
            if (part.labelElement is { } letter) letter.style.minWidth = 14;     // X, Y, Z — узкие подписи
            part.RegisterValueChangedCallback(_ => Changed());
            Add(part);
        }
    }

    public Vector2 value
    {
        get => new(x.value, y.value);
        set
        {
            if (value == this.value) return;
            var before = this.value;
            SetValueWithoutNotify(value);
            Send(new ChangeEvent<Vector2> { previousValue = before, newValue = value });
        }
    }

    public void SetValueWithoutNotify(Vector2 v)
    {
        x.SetValueWithoutNotify(v.X);
        y.SetValueWithoutNotify(v.Y);
        last = v;
    }

    private void Changed()
    {
        var now = value;
        if (now == last) return;
        var before = last;
        last = now;
        Send(new ChangeEvent<Vector2> { previousValue = before, newValue = now });
    }
}

/// <summary>Цвет строкой "#rrggbb": квадратик цвета и поле ввода.</summary>
public class ColorField : BaseField<string>
{
    private readonly VisualElement swatch = new();

    public ColorField() : this((string?)null) { }

    public ColorField(string? label) : base(label, FloatField.Input())
    {
        AddToClassList("unity-color-field");
        swatch.AddToClassList("unity-color-field__swatch");
        swatch.style.width = 24;
        swatch.style.height = 18;
        Add(swatch);
        SetValueWithoutNotify("#ffffff");
        RegisterCallback<ChangeEvent<string>>(_ => Paint());
    }

    protected override string Read() => Field.Get("value");

    protected override void Write(string v)
    {
        Field.Set("value", v ?? "#ffffff");
        Paint();
    }

    private void Paint()
    {
        if (swatch is not null) swatch.style.Set("background-color", Read());
    }
}

/// <summary>Выбор из перечисления: <c>new EnumField&lt;Mode&gt;("Режим", Mode.Fast)</c>.</summary>
public class EnumField<T> : BaseField<T> where T : struct, Enum
{
    public EnumField() : this(null, default) { }

    public EnumField(string? label, T start = default) : base(label, List())
    {
        AddToClassList("unity-enum-field");
        SetValueWithoutNotify(start);
    }

    private static UiElement List()
    {
        var list = new UiElement("select");
        list.Set("options", string.Join("\n", Enum.GetNames<T>()));
        return list;
    }

    protected override T Read() => Enum.TryParse<T>(Field.Get("value"), out var v) ? v : default;

    protected override void Write(T v) => Field.Set("value", v.ToString());
}
