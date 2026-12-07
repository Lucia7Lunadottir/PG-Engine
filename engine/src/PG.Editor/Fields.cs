using System.Numerics;
using System.Text.Json;

namespace PG.Editor;

/// <summary>Значение поля изменилось: было и стало.</summary>
public sealed class ChangeEvent<T>(T previous, T now, VisualElement owner)
{
    public T previousValue => previous;
    public T newValue => now;
    public VisualElement target => owner;
}

/// <summary>Поле со значением: <c>field.RegisterValueChangedCallback(e => Debug(e.newValue));</c></summary>
public abstract class BaseField<T>(string label, T start) : VisualElement
{
    private T current = start;
    private string caption = label;
    private Action<ChangeEvent<T>>? changed;
    private Func<T>? source;

    public string label { get => caption; set => Change(ref caption, value ?? ""); }

    /// <summary>Присвоить новое значение — всё равно что это сделал человек: подписчики узнают.</summary>
    public T value
    {
        get => current;
        set
        {
            var fixedValue = Fix(value);
            if (EqualityComparer<T>.Default.Equals(current, fixedValue)) return;
            var before = current;
            SetValueWithoutNotify(fixedValue);
            changed?.Invoke(new ChangeEvent<T>(before, fixedValue, this));
        }
    }

    public void SetValueWithoutNotify(T value) => Change(ref current, Fix(value));

    public void RegisterValueChangedCallback(Action<ChangeEvent<T>> callback) => changed += callback;
    public void UnregisterValueChangedCallback(Action<ChangeEvent<T>> callback) => changed -= callback;

    /// <summary>
    /// Связать с полем компонента: поле показывает его значение и меняет его. Изменили в «Свойствах» — обновится и здесь.
    /// <c>speed.BindProperty(hero, "ThirdPersonMovement", "RunSpeed");</c>
    /// </summary>
    public void BindProperty(SceneObject target, string component, string field)
    {
        source = () => Parse(target.Get(component, field));
        SetValueWithoutNotify(source());
        RegisterValueChangedCallback(e => target.Set(component, field, (object?)e.newValue ?? ""));
    }

    internal override void Refresh()
    {
        if (source is null) return;
        try
        {
            SetValueWithoutNotify(source());
        }
        catch (Exception e) when (e is EditorException or InvalidOperationException)
        {
            source = null;          // объект удалили
            SetEnabled(false);
        }
    }

    internal override void Receive(JsonElement json)
    {
        T parsed;
        try
        {
            parsed = Parse(json);
        }
        catch (Exception e) when (e is InvalidOperationException or FormatException)
        {
            MarkDirty();            // прислали не то — покажем прежнее
            return;
        }
        value = parsed;
        MarkDirty();
    }

    private protected abstract T Parse(JsonElement json);
    private protected virtual T Fix(T value) => value;

    internal override void Describe(Dictionary<string, object?> about) => (about["label"], about["value"]) = (caption, Bridge.Plain(current));
}

public sealed class Toggle(string label = "") : BaseField<bool>(label, false)
{
    internal override string Kind => "bool";
    private protected override bool Parse(JsonElement json) => json.GetBoolean();
}

public sealed class TextField(string label = "") : BaseField<string>(label, "")
{
    internal override string Kind => "str";
    private protected override string Parse(JsonElement json) => json.GetString() ?? "";
    private protected override string Fix(string value) => value ?? "";
}

public class FloatField(string label = "") : BaseField<float>(label, 0)
{
    internal override string Kind => "float";
    private protected override float Parse(JsonElement json) => json.GetSingle();
}

public class IntegerField(string label = "") : BaseField<int>(label, 0)
{
    internal override string Kind => "int";
    private protected override int Parse(JsonElement json) => (int)Math.Round(json.GetDouble());
}

/// <summary>Ползунок с дробными числами.</summary>
public sealed class Slider(string label = "", float start = 0, float end = 1) : FloatField(label)
{
    public float lowValue => start;
    public float highValue => end;
    private protected override float Fix(float value) => Math.Clamp(value, start, end);

    internal override void Describe(Dictionary<string, object?> about)
    {
        base.Describe(about);
        (about["min"], about["max"]) = (start, end);
    }
}

/// <summary>Ползунок с целыми числами.</summary>
public sealed class SliderInt(string label = "", int start = 0, int end = 10) : IntegerField(label)
{
    public int lowValue => start;
    public int highValue => end;
    private protected override int Fix(int value) => Math.Clamp(value, start, end);

    internal override void Describe(Dictionary<string, object?> about)
    {
        base.Describe(about);
        (about["min"], about["max"]) = (start, end);
    }
}

public sealed class Vector3Field(string label = "") : BaseField<Vector3>(label, Vector3.Zero)
{
    internal override string Kind => "vec3";
    private protected override Vector3 Parse(JsonElement json) => Bridge.Vector(json);
}

/// <summary>Цвет «#rrggbb».</summary>
public sealed class ColorField(string label = "") : BaseField<string>(label, "#ffffff")
{
    internal override string Kind => "color";
    private protected override string Parse(JsonElement json) => json.GetString() ?? "#ffffff";
    private protected override string Fix(string value) => value is { Length: 7 } && value[0] == '#' ? value : "#ffffff";
}

/// <summary>Выпадающий список строк.</summary>
public sealed class DropdownField : BaseField<string>
{
    private readonly List<string> options;

    public DropdownField(string label, IEnumerable<string> choices, int index = 0) : base(label, "")
    {
        options = choices.ToList();
        if (index >= 0 && index < options.Count) SetValueWithoutNotify(options[index]);
    }

    internal override string Kind => "enum";
    public IReadOnlyList<string> choices => options;
    public int index => options.IndexOf(value);
    private protected override string Parse(JsonElement json) => json.GetString() ?? "";

    internal override void Describe(Dictionary<string, object?> about)
    {
        base.Describe(about);
        about["options"] = options;
    }
}

/// <summary>Выпадающий список из твоего enum.</summary>
public sealed class EnumField<T>(string label = "", T start = default) : BaseField<T>(label, start) where T : struct, Enum
{
    internal override string Kind => "enum";
    private protected override T Parse(JsonElement json) => Enum.TryParse<T>(json.GetString(), out var v) ? v : value;

    internal override void Describe(Dictionary<string, object?> about)
    {
        base.Describe(about);
        about["options"] = Enum.GetNames<T>();
    }
}

/// <summary>Объект сцены: выбрать в окне поиска или перетащить.</summary>
public sealed class ObjectField(string label = "") : BaseField<SceneObject?>(label, null)
{
    internal override string Kind => "entity";
    private protected override SceneObject? Parse(JsonElement json) => json.GetString() is { Length: > 0 } id ? new SceneObject(id) : null;
}

/// <summary>Файл проекта: <c>new AssetField("Модель", "glb")</c>.</summary>
public sealed class AssetField(string label, params string[] extensions) : BaseField<string>(label, "")
{
    internal override string Kind => "file";
    private protected override string Parse(JsonElement json) => json.GetString() ?? "";

    internal override void Describe(Dictionary<string, object?> about)
    {
        base.Describe(about);
        about["options"] = extensions;
    }
}

/// <summary>Сворачиваемый раздел. Дети — внутри.</summary>
public sealed class Foldout : BaseField<bool>
{
    public Foldout(string text = "", bool open = true) : base(text, open) { }

    internal override string Kind => "foldout";
    public string text { get => label; set => label = value; }
    private protected override bool Parse(JsonElement json) => json.GetBoolean();
}
