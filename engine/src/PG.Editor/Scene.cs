using System.Numerics;
using System.Text.Json;

namespace PG.Editor;

/// <summary>Сцена, открытая в редакторе. Всё, что ты здесь меняешь, отменяется одним Ctrl+Z.</summary>
public static class Scene
{
    /// <summary>В сцене что-то изменилось.</summary>
    public static event Action? changed;

    internal static void Changed()
    {
        SceneObject.Forget();
        changed?.Invoke();
    }

    // список объектов и их значки — до следующего изменения сцены: каждое поле-ссылка «Свойств» спрашивало их заново,
    // и у четырёх выделенных кнопок одно изменение сцены стоило сотни вызовов (лаг 18.12)
    private static JsonElement? list, icons;

    /// <summary>Список и значки устарели: сцена поменялась или её правит само окно.</summary>
    internal static void Forget() => (list, icons) = (null, null);

    private static JsonElement List => list ??= Call("scene").Clone();

    /// <summary>Значки объектов, как в «Иерархии»: id → файл картинки.</summary>
    internal static JsonElement Icons => icons ??= ExtensionHost.Current.Bridge.Call("entity_icons").Clone();

    /// <summary>Все объекты, кроме папок.</summary>
    public static IReadOnlyList<SceneObject> All => List.EnumerateArray().Where(e => !e.GetProperty("folder").GetBoolean())
        .Select(e => new SceneObject(e.GetProperty("id").GetString()!)).ToList();

    /// <summary>Объекты с этим компонентом.</summary>
    public static IReadOnlyList<SceneObject> With(string component) => List.EnumerateArray()
        .Where(e => e.GetProperty("components").EnumerateArray().Any(c => c.GetString() == component)).Select(e => new SceneObject(e.GetProperty("id").GetString()!)).ToList();

    /// <summary>Первый объект с таким именем или null.</summary>
    public static SceneObject? Find(string name)
    {
        foreach (var e in List.EnumerateArray())
            if (e.GetProperty("name").GetString() == name)
                return new SceneObject(e.GetProperty("id").GetString()!);
        return null;
    }

    /// <summary>Создать объект. preset: «cube», «sphere», «lamp», «empty», «hero3»… Все названия — в <see cref="Presets"/>.</summary>
    public static SceneObject Create(string preset, string? name = null, Vector3 position = default)
    {
        var with = new Dictionary<string, object?> { ["preset"] = preset, ["position"] = Bridge.List(position) };
        if (name is not null) with["name"] = name;
        return new SceneObject(Call("create", with).GetString()!);
    }

    /// <summary>Что понимает Create.</summary>
    public static IReadOnlyList<string> Presets => Call("presets").EnumerateArray().Select(e => e.GetString()!).ToList();

    public static void Save() => Call("save");

    private static JsonElement Call(string name, Dictionary<string, object?>? with = null)
    {
        if (name is not ("scene" or "entity_icons")) Forget();             // создать, удалить… — список устарел
        return ExtensionHost.Current.Bridge.Call(name, with);
    }
}

/// <summary>Что выделено в редакторе.</summary>
public static class Selection
{
    /// <summary>Выделили другое: <c>Selection.selectionChanged += Refresh;</c></summary>
    public static event Action? selectionChanged;

    internal static void Changed() => selectionChanged?.Invoke();

    public static IReadOnlyList<SceneObject> Objects
    {
        get => ExtensionHost.Current.Bridge.Call("selection").EnumerateArray().Select(e => new SceneObject(e.GetString()!)).ToList();
        set => ExtensionHost.Current.Bridge.Call("select", new() { ["ids"] = value.Select(o => o.Id).ToArray() });
    }

    /// <summary>Выделенный последним или null.</summary>
    public static SceneObject? Active
    {
        get => Objects.LastOrDefault();
        set => Objects = value is null ? [] : [value];
    }
}

/// <summary>Объект сцены.</summary>
public sealed class SceneObject(string id) : IEquatable<SceneObject>
{
    public string Id => id;

    /// <summary>Объект ещё есть в сцене.</summary>
    public bool Exists => ExtensionHost.Current.Bridge.Call("exists", new() { ["id"] = id }).GetBoolean();

    // что знаем об объектах до следующего изменения сцены: «Свойства» читают десятки полей, а спрашивать редактор каждый раз долго
    private static readonly Dictionary<string, JsonElement> known = [];

    internal static void Forget()
    {
        known.Clear();
        Scene.Forget();
    }

    private JsonElement Data => known.TryGetValue(id, out var data) ? data : known[id] = Call("get");

    public string Name
    {
        get => Data.GetProperty("name").GetString() ?? "";
        set => Call("rename", ("name", value));
    }

    /// <summary>Папка в иерархии: у неё нет компонентов, только имя и вложенные объекты.</summary>
    public bool IsFolder => Data.TryGetProperty("folder", out var f) && f.ValueKind == JsonValueKind.True;

    /// <summary>Слой объекта, по имени.</summary>
    public string Layer
    {
        get => Data.TryGetProperty("layer", out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "Default";
        set => Call("set_layer", ("layer", value));
    }

    /// <summary>Теги объекта: их может быть несколько.</summary>
    public IReadOnlyList<string> Tags
    {
        get => Data.TryGetProperty("tags", out var v) && v.ValueKind == JsonValueKind.Array ? [.. v.EnumerateArray().Where(t => t.ValueKind == JsonValueKind.String).Select(t => t.GetString()!)] : [];
        set => Call("set_tags", ("tags", value.ToArray()));
    }

    public bool Active
    {
        get => Data.GetProperty("active").GetBoolean();
        set => Call("set_active", ("active", value));
    }

    public SceneObject? Parent
    {
        get => Data.GetProperty("parent") is { ValueKind: JsonValueKind.String } p ? new SceneObject(p.GetString()!) : null;
        set => Call("set_parent", ("parent", value?.Id));
    }

    public Vector3 Position { get => GetVector("Transform", "Position"); set => Set("Transform", "Position", value); }

    /// <summary>Поворот в градусах.</summary>
    public Vector3 Rotation { get => GetVector("Transform", "Rotation"); set => Set("Transform", "Rotation", value); }

    public Vector3 Scale { get => GetVector("Transform", "Scale"); set => Set("Transform", "Scale", value); }

    public IReadOnlyList<string> Components => Data.GetProperty("components").EnumerateObject().Select(p => p.Name).ToList();

    public bool Has(string component) => Data.GetProperty("components").TryGetProperty(component, out _);

    public void AddComponent(string component) => Call("add_component", ("component", component));

    public void RemoveComponent(string component) => Call("remove_component", ("component", component));

    /// <summary>Несколько полей компонента одной правкой (одна отмена): место и размер элемента интерфейса.</summary>
    internal void SetFields(string component, Dictionary<string, object> values) =>
        Call("set_fields", ("component", component), ("values", values.ToDictionary(p => p.Key, p => Bridge.Plain(p.Value))));

    /// <summary>Якоря элемента интерфейса, не сдвигая его: across — Left/Center/Right/Stretch, down — Top/Center/Bottom/Stretch. snap — заодно прижать.</summary>
    internal void Anchor(string across, string down, bool snap) => Call("anchor_rect", ("across", across), ("down", down), ("snap", snap));

    /// <summary>Из чего выбирать в поле-списке: клипы проекта, кости модели, группы микшера. Пары (значение, как показать).</summary>
    /// <summary>
    /// Слоты материалов модели: ключ («#2» — материал №2 в файле, как fileID), материал самой модели, подпись (имя в модели).
    /// По ключу, а не по имени: имена в модели могут повторяться (её 14.12).
    /// </summary>
    public IReadOnlyList<(string Key, string Base, string Title)> MaterialSlots(string component, string field, int row = -1) =>
        [.. Call("choices", ("component", component), ("field", field), ("row", row)).EnumerateArray()
            .Select(p => (p[0].GetString() ?? "", p[1].GetString() ?? "", p.GetArrayLength() > 2 ? p[2].GetString() ?? "" : p[0].GetString() ?? ""))];

    /// <summary>
    /// Из чего выбирать в поле-списке: (значение, как показать). kind — вид поля (clip, bone…): нужен полям, которых нет
    /// у компонентов, — клипу на дорожке Timeline.
    /// </summary>
    public IReadOnlyList<(string Value, string Title)> Choices(string component, string field, string kind = "") =>
        [.. Call("choices", ("component", component), ("field", field), ("kind", kind)).EnumerateArray().Select(p => (p[0].GetString() ?? "", p[1].GetString() ?? ""))];

    /// <summary>Компонент включён (галочка в его заголовке).</summary>
    public bool IsOn(string component) => !(Data.TryGetProperty("off", out var off) && off.ValueKind == JsonValueKind.Array && off.EnumerateArray().Any(e => e.GetString() == component));

    public void SetOn(string component, bool on) => Call("switch_component", ("component", component), ("on", on));

    /// <summary>Значения компонента — в буфер обмена; вставить — в такой же компонент (меню карточки).</summary>
    public void CopyComponent(string component) => Call("copy_component", ("component", component));

    public void PasteComponent(string component) => Call("paste_component", ("component", component));

    /// <summary>Все поля компонента — как у нового.</summary>
    public void ResetComponent(string component) => Call("reset_component", ("component", component));

    /// <summary>Выше (-1) или ниже (1) в списке компонентов.</summary>
    public void MoveComponent(string component, int step) => Call("move_component", ("component", component), ("step", step));

    /// <summary>Все компоненты объекта с их полями, как в файле сцены.</summary>
    internal JsonElement ComponentValues => Data.GetProperty("components");

    /// <summary>Значение поля как есть.</summary>
    internal JsonElement Get(string component, string field) => Field(component, field);

    public float GetFloat(string component, string field) => Field(component, field).GetSingle();
    public int GetInt(string component, string field) => (int)Field(component, field).GetDouble();
    public bool GetBool(string component, string field) => Field(component, field).GetBoolean();
    public string GetText(string component, string field) => Field(component, field).GetString() ?? "";
    public Vector3 GetVector(string component, string field) => Bridge.Vector(Field(component, field));

    /// <summary>Изменить поле: число, bool, string, Vector3, enum или SceneObject.</summary>
    public void Set(string component, string field, object value) => Set(component, field, value, null);

    /// <summary>merge — правки с одной меткой подряд редактор склеивает в одну отмену (тянут ползунок, печатают).</summary>
    internal void Set(string component, string field, object value, string? merge)
    {
        if (merge is null)
            Call("set", ("component", component), ("field", field), ("value", Bridge.Plain(value)));
        else Call("set", ("component", component), ("field", field), ("value", Bridge.Plain(value)), ("merge", merge));
    }

    public void Delete() => Call("delete");

    private JsonElement Field(string component, string field) =>
        Data.GetProperty("components").TryGetProperty(component, out var c) && c.TryGetProperty(field, out var value)
            ? value : throw new InvalidOperationException($"У объекта «{Name}» нет {component}.{field}");

    private JsonElement Call(string name, params (string Key, object? Value)[] with)
    {
        if (name is not ("get" or "exists" or "choices"))       // объект меняется: прежнее знание устарело
        {
            known.Remove(id);
            Scene.Forget();
        }
        var all = new Dictionary<string, object?> { ["id"] = id };
        foreach (var (key, value) in with) all[key] = value;
        return ExtensionHost.Current.Bridge.Call(name, all);
    }

    public bool Equals(SceneObject? other) => other is not null && other.Id == id;
    public override bool Equals(object? obj) => Equals(obj as SceneObject);
    public override int GetHashCode() => id.GetHashCode();
    public override string ToString() => id;
}

/// <summary>Проект, открытый в редакторе.</summary>
public static class Project
{
    /// <summary>Полный путь к папке проекта.</summary>
    public static string Folder => ExtensionHost.Current.Folder;

    /// <summary>Послушать звук проекта в редакторе; тот же файл ещё раз — остановить.</summary>
    public static void Listen(string path) => ExtensionHost.Current.Bridge.Call("listen", new() { ["path"] = path });

    /// <summary>Файлы проекта с этим расширением: <c>Files("png")</c>. Пути — от папки проекта.</summary>
    public static IReadOnlyList<string> Files(string extension) => Directory.EnumerateFiles(Folder, "*." + extension.TrimStart('.'), SearchOption.AllDirectories)
        .Select(f => Path.GetRelativePath(Folder, f).Replace('\\', '/')).Where(f => !f.StartsWith('.') && !f.Contains("/.")).Order().ToList();
}

/// <summary>Окошки с вопросом и сообщением.</summary>
public static class EditorDialog
{
    public static void Message(string text) => ExtensionHost.Current.Bridge.Call("message", new() { ["text"] = text });

    /// <summary>true — нажали «Да».</summary>
    public static bool Ask(string text) => ExtensionHost.Current.Bridge.Call("ask", new() { ["text"] = text }).GetBoolean();
}
