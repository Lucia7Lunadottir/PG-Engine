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
/// <summary>Поле, в которое можно бросить объект из иерархии или файл из «Проекта».</summary>
public interface IDropTarget
{
    /// <summary>entities — id объектов сцены, files — полные пути. true — поле взяло.</summary>
    bool Drop(IReadOnlyList<string> entities, IReadOnlyList<string> files);
}

public sealed class ObjectField : BaseField<SceneObject?>, IDropTarget
{
    /// <summary>◎ рядом со ссылкой: показать, на что она указывает (объект в иерархии, файл в «Проекте»), как щелчок по ссылке.</summary>
    internal static Button PingButton(Func<(string Scope, string Key)?> what)
    {
        var ping = new Button(() =>
        {
            if (what() is { } w)
                ExtensionHost.Current.Bridge.Call("point_at", new() { ["scope"] = w.Scope, ["key"] = w.Key });
        }) { text = "◎", tooltip = Inspector.EditorWords.Of("inspector.point") };
        ping.AddToClassList("pg-ping");
        return ping;
    }

    public bool Drop(IReadOnlyList<string> entities, IReadOnlyList<string> files)
    {
        if (entities.Count == 0) return false;
        Fill();                                         // объект мог появиться только что
        value = new SceneObject(entities[0]);
        return true;
    }

    private List<SceneObject> objects = [];

    /// <summary>Какие компоненты должны быть у объекта (поле типа «объект с Director»): окно выбора покажет только такие.</summary>
    public void Require(IEnumerable<string> components) => Field.Set("accept", string.Join(",", components));

    public ObjectField() : this(null) { }

    public ObjectField(string? label) : base(label, new UiElement("select"))
    {
        AddToClassList("unity-object-field");
        Field.Set("dropdown", "");                      // раскрывается списком с поиском
        Add(PingButton(() => value is { } o ? ("scene", o.Id) : null));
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
        Field.Set("labels", string.Join("\n", objects.Select(o => o.Name).Prepend("—")));        // в списке — имя и значок, без номера
        Field.Set("icons", string.Join("\n", Icons().Prepend("")));
        SetValueWithoutNotify(chosen);
    }

    private static string Shown(SceneObject o) => $"{o.Name}  #{o.Id}";

    /// <summary>Значки объектов — те же, что в «Иерархии»: по главному компоненту. Редактор без них — список без значков.</summary>
    private IEnumerable<string> Icons()
    {
        try
        {
            var known = ExtensionHost.Current.Bridge.Call("entity_icons");
            return [.. objects.Select(o => known.TryGetProperty(o.Id, out var file) ? file.GetString() ?? "" : "")];
        }
        catch (Exception e) when (e is EditorException or InvalidOperationException or NullReferenceException)
        {
            return objects.Select(_ => "");
        }
    }

    protected override SceneObject? Read() => objects.FirstOrDefault(o => Shown(o) == Field.Get("value"));

    /// <summary>Объекта уже нет в сцене — «Missing», а не ошибка.</summary>
    protected override void Write(SceneObject? o) => Field.Set("value", o is null ? "—" : objects.FirstOrDefault(k => k.Id == o.Id) is { } known ? Shown(known) : $"Missing  #{o.Id}");
}

/// <summary>Файл проекта: <c>new AssetField("Модель", "glb")</c>. Список — файлы с этими расширениями.</summary>
public sealed class AssetField : BaseField<string>, IDropTarget
{
    private readonly string[] extensions = [];

    /// <summary>Файл проекта с подходящим расширением — путь от папки проекта; чужой файл или не тот вид — не берём.</summary>
    public bool Drop(IReadOnlyList<string> entities, IReadOnlyList<string> files)
    {
        var folder = ExtensionHost.Current?.Folder ?? "";
        foreach (var file in files)
        {
            var relative = Path.GetRelativePath(folder, file).Replace('\\', '/');
            if (relative.StartsWith("..") || Path.IsPathRooted(relative)) continue;
            if (extensions.Length > 0 && !extensions.Any(e => relative.EndsWith("." + e.TrimStart('.'), StringComparison.OrdinalIgnoreCase)))
                continue;
            value = relative;
            return true;
        }
        return false;
    }

    public AssetField(string label, params string[] extensions) : base(label, new UiElement("select"))
    {
        this.extensions = extensions;
        AddToClassList("unity-asset-field");
        Field.Set("accept", string.Join(",", extensions.Select(e => e.TrimStart('.'))));        // редактору: какие файлы подходят (его окно выбора с поиском)
        Field.Set("dropdown", "");                      // раскрывается списком с поиском
        Add(ObjectField.PingButton(() => value is { Length: > 0 } file ? ("asset", file) : null));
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

/// <summary>
/// Где лежит значение поля: откуда его читать и куда писать. Поле компонента — <see cref="Of(SceneObject, string, string)"/>;
/// поле строки списка (правила раскраски земли) — та же ячейка, только внутри списка. Поля «Свойств» работают с ячейкой и не знают, где она.
/// </summary>
public sealed record FieldSlot(SceneObject Owner, string Component, string Field, Func<JsonElement> Read, Action<object?> Write)
{
    private readonly Action<object?>? continued;

    /// <summary>
    /// Записать как продолжение той же правки: ползунок тянут, в поле печатают — одна отмена на всё движение.
    /// Добавить/убрать строку, выбрать метод — обычный <see cref="Write"/>, каждая своя отмена.
    /// </summary>
    public Action<object?> Continue { get => continued ?? Write; init => continued = value; }

    /// <summary>Номер строки, если ячейка — поле строки списка (Kinds у Trees); −1 — поле самого компонента.</summary>
    public int Row { get; init; } = -1;

    /// <summary>Раздел документа и путь до значения в записи: для ключа анимации (I над полем). null — ключ сюда не ставят.</summary>
    public string Section { get; init; } = "scene";
    public string[]? Path { get; init; }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<VisualElement, FieldSlot> fields = new();

    /// <summary>Ячейка, с которой связано поле (Bind); null — поле ни с чем не связано.</summary>
    public static FieldSlot? Of(VisualElement element) => fields.TryGetValue(element, out var slot) ? slot : null;

    internal static void Remember(VisualElement element, FieldSlot slot) => fields.AddOrUpdate(element, slot);

    /// <summary>Выделено несколько объектов, и у них это значение разное: поле покажет «—».</summary>
    public Func<bool>? Mixed { get; init; }

    /// <summary>Поле у всех выделенных: показывает последнего, правка — всем сразу одной отменой (вектор — только тронутые числа).</summary>
    public static FieldSlot Of(IReadOnlyList<SceneObject> targets, string component, string field)
    {
        if (targets.Count == 1) return Of(targets[0], component, field);
        var last = targets[^1];
        var ids = targets.Select(t => t.Id).ToArray();
        void Many(object? v, string? merge)
        {
            var with = new Dictionary<string, object?> { ["ids"] = ids, ["component"] = component, ["field"] = field, ["value"] = Bridge.Plain(v ?? "") };
            if (merge is not null) with["merge"] = merge;
            SceneObject.Forget();
            ExtensionHost.Current.Bridge.Call("set_many", with);
        }
        return new(last, component, field, () => last.Get(component, field), v => Many(v, null))
        {
            Path = ["components", component, field],
            Continue = v => Many(v, EditMerge.Key($"{string.Join(",", ids)}/{component}/{field}")),
            Mixed = () => targets.Select(t => t.Get(component, field).GetRawText()).Distinct().Count() > 1,
        };
    }

    public static FieldSlot Of(SceneObject target, string component, string field) =>
        new(target, component, field, () => target.Get(component, field), v => target.Set(component, field, v ?? ""))
        {
            Path = ["components", component, field],
            Continue = v => target.Set(component, field, v ?? "", EditMerge.Key($"{target.Id}/{component}/{field}")),
        };
}

/// <summary>
/// Правки одного и того же поля подряд (тянут ползунок, крутят колесо, печатают) — одна отмена.
/// Другое поле или пауза дольше <see cref="Pause"/> — уже новая отмена. Так же делают старые «Свойства» (MERGE_TIME).
/// </summary>
public static class EditMerge
{
    public static readonly TimeSpan Pause = TimeSpan.FromSeconds(.8);
    private static string last = "";
    private static DateTime when;
    private static int number;

    /// <summary>Метка для правки поля what: та же, что у прошлой, если это продолжение.</summary>
    public static string Key(string what)
    {
        var now = DateTime.UtcNow;
        if (what != last || now - when > Pause) number++;
        (last, when) = (what, now);
        return $"{what}#{number}";
    }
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
    public static void BindProperty<T>(this INotifyValueChanged<T> field, SceneObject target, string component, string name) =>
        field.Bind(FieldSlot.Of(target, component, name));

    /// <summary>Связать поле с ячейкой: полем компонента или полем строки в списке компонента.</summary>
    public static void Bind<T>(this INotifyValueChanged<T> field, FieldSlot slot)
    {
        if (field is not VisualElement element) return;
        FieldSlot.Remember(element, slot);
        bool alive = true;
        void Load()
        {
            if (!alive) return;
            try
            {
                field.SetValueWithoutNotify(Parse<T>(slot.Read()));
                if (field is IMixedValue mixed) mixed.showMixedValue = slot.Mixed?.Invoke() == true;
            }
            catch (Exception e) when (e is EditorException or InvalidOperationException or FormatException)
            {
                alive = false;                  // объект удалили
                element.SetEnabled(false);
            }
        }
        Load();
        Watch(element, Load);
        field.RegisterValueChangedCallback(e => slot.Continue((object?)e.newValue ?? ""));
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
