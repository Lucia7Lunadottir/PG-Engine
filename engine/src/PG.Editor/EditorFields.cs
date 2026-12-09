using System.Numerics;
using System.Text.Json;
using PG.Pages;
using PG.UIElements;

namespace PG.Editor;

/// <summary>Черта между частями окна.</summary>
public sealed class Separator : VisualElement
{
    public Separator()
    {
        AddToClassList("unity-separator");
        style.height = 1;
        style.marginTop = 4;
        style.marginBottom = 4;
        style.backgroundColor = "#ffffff26";
    }
}

/// <summary>Дети в ряд. То же, что VisualElement с flexDirection = Row.</summary>
public sealed class Row : VisualElement
{
    public Row()
    {
        style.flexDirection = FlexDirection.Row;
        style.alignItems = Align.Center;
    }
}

/// <summary>Объект сцены из списка. Список обновляется, когда меняется сцена.</summary>
public sealed class ObjectField : BaseField<SceneObject?>
{
    private List<SceneObject> objects = [];

    public ObjectField() : this(null) { }

    public ObjectField(string? label) : base(label, new UiElement("select"))
    {
        AddToClassList("unity-object-field");
        Fill();
        Bindings.Watch(this, Fill);
    }

    /// <summary>Сцена поменялась: перечитать список, выбранное сохранить.</summary>
    private void Fill()
    {
        var chosen = Read();
        try
        {
            objects = [.. Scene.All];
        }
        catch (Exception e) when (e is EditorException or InvalidOperationException)
        {
            objects = [];
        }
        Field.Set("options", string.Join("\n", objects.Select(Shown).Prepend("—")));
        SetValueWithoutNotify(chosen);
    }

    private static string Shown(SceneObject o) => $"{o.Name}  #{o.Id}";

    protected override SceneObject? Read() => objects.FirstOrDefault(o => Shown(o) == Field.Get("value"));

    protected override void Write(SceneObject? o) => Field.Set("value", o is null ? "—" : Shown(o));
}

/// <summary>Файл проекта: <c>new AssetField("Модель", "glb")</c>. Список — файлы с этими расширениями.</summary>
public sealed class AssetField : BaseField<string>
{
    public AssetField(string label, params string[] extensions) : base(label, new UiElement("select"))
    {
        AddToClassList("unity-asset-field");
        var folder = ExtensionHost.Current?.Folder ?? "";
        var files = Directory.Exists(folder)
            ? Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Where(f => extensions.Length == 0 || extensions.Any(e => f.EndsWith("." + e.TrimStart('.'), StringComparison.OrdinalIgnoreCase)))
                .Select(f => Path.GetRelativePath(folder, f).Replace('\\', '/')).Where(f => !f.StartsWith('.')).Order().Take(2000)
            : [];
        Field.Set("options", string.Join("\n", files.Prepend("")));
    }

    protected override string Read() => Field.Get("value");

    protected override void Write(string v) => Field.Set("value", v ?? "");
}

/// <summary>Кто перечитывает себя, когда сцена изменилась: связанные поля, списки объектов.</summary>
public static class Bindings
{
    private static readonly List<(WeakReference<VisualElement> Owner, Action Refresh)> all = [];

    internal static void Forget() => all.Clear();

    public static void Watch(VisualElement owner, Action refresh) => all.Add((new WeakReference<VisualElement>(owner), refresh));

    /// <summary>Сцена в редакторе поменялась.</summary>
    internal static void Refresh()
    {
        all.RemoveAll(b => !b.Owner.TryGetTarget(out _));
        foreach (var binding in all.ToArray())
        {
            try
            {
                binding.Refresh();
            }
            catch (Exception e) when (e is EditorException or InvalidOperationException or KeyNotFoundException)
            {
                all.Remove(binding);                    // объект удалили: этому полю больше нечего показывать
            }
        }
    }

    /// <summary>
    /// Связать поле с полем компонента: показывает его значение и меняет его. Изменили в «Свойствах» — обновится и здесь.
    /// <c>speed.BindProperty(hero, "ThirdPersonMovement", "RunSpeed");</c>
    /// </summary>
    public static void BindProperty<T>(this INotifyValueChanged<T> field, SceneObject target, string component, string name)
    {
        if (field is not VisualElement element) return;
        bool alive = true;
        void Load()
        {
            if (!alive) return;
            try
            {
                field.SetValueWithoutNotify(Parse<T>(target.Get(component, name)));
            }
            catch (Exception e) when (e is EditorException or InvalidOperationException or FormatException)
            {
                alive = false;                  // объект удалили
                element.SetEnabled(false);
            }
        }
        Load();
        Watch(element, Load);
        field.RegisterValueChangedCallback(e => target.Set(component, name, (object?)e.newValue ?? ""));
    }

    private static T Parse<T>(JsonElement json)
    {
        object value = typeof(T) == typeof(float) ? json.GetSingle()
            : typeof(T) == typeof(int) ? (int)Math.Round(json.GetDouble())
            : typeof(T) == typeof(bool) ? json.GetBoolean()
            : typeof(T) == typeof(Vector3) ? Bridge.Vector(json)
            : typeof(T) == typeof(Vector2) ? new Vector2(json[0].GetSingle(), json[1].GetSingle())
            : typeof(T) == typeof(SceneObject) ? (json.GetString() is { Length: > 0 } id ? new SceneObject(id) : null!)
            : typeof(T) == typeof(string) ? json.GetString() ?? ""
            : typeof(T).IsEnum ? Enum.Parse(typeof(T), json.GetString() ?? "")
            : throw new InvalidOperationException($"BindProperty не знает тип {typeof(T).Name}");
        return (T)value;
    }
}
