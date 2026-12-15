using System.Text.Json;
using PG.UIElements;

namespace PG.Editor.Inspector;

/// <summary>
/// «Свойства» на новом интерфейсе: имя объекта и его компоненты с полями по описанию (Schema). Правка идёт через редактор,
/// поэтому Ctrl+Z работает как раньше. Встроенное окно: открывает сам редактор (сообщение "open"), не меню.
/// </summary>
public sealed class InspectorWindow : EditorWindow
{
    private string shape = "";                      // что сейчас построено: объект и его компоненты
    private readonly List<(VisualElement Element, SchemaField Field, string Component)> rows = [];
    private SceneObject? shown;                     // последний выделенный: его значения и видны
    private IReadOnlyList<SceneObject> targets = [];  // все выделенные: правка идёт им всем

    public override void CreateGUI()
    {
        titleContent = EditorWords.Of("inspector.new");
        Schema.changed += Rebuild;
        Rebuild();
    }

    /// <summary>Своё закреплённое окно («Ещё одни „Свойства“») не перестраивается, пока показывает то же: в нём могут печатать.</summary>
    public override void OnSelectionChange()
    {
        bool extra = ViewName.Contains('#');
        if (!extra || Shape() != shape) Rebuild();
    }

    /// <summary>Сцена поменялась: значения поля перечитали сами (Bindings); здесь — состав компонентов и «показывать, когда».</summary>
    public override void OnHierarchyChange()
    {
        if (Shape() != shape) Rebuild();
        else Reveal();
    }

    public override void OnDestroy() => Schema.changed -= Rebuild;

    /// <summary>Что показывают старые «Свойства»: тот же раздел, тот же файл. Редактор без этой команды (тесты) — выделенное в сцене.</summary>
    private JsonElement? Inspected()
    {
        try
        {
            var what = ExtensionHost.Current.Bridge.Call("inspected", new() { ["view"] = ViewName });
            return what.ValueKind == JsonValueKind.Object ? what.Clone() : null;
        }
        catch (EditorException)
        {
            return null;
        }
    }

    private static IReadOnlyList<SceneObject> SceneTargets(JsonElement? what) => what is { } w && w.GetProperty("kind").GetString() == "scene"
        ? [.. w.GetProperty("ids").EnumerateArray().Select(i => new SceneObject(i.GetString()!))]
        : what is null ? Selection.Objects : [];

    private string Shape() => Shape(Inspected());

    /// <summary>Скрипты проекта не собрались: поля их компонентов могут быть старыми.</summary>
    private static bool ScriptsBroken(JsonElement? what) => what is { } w && w.TryGetProperty("scripts_broken", out var broken) && broken.ValueKind == JsonValueKind.True;

    private static string Shape(JsonElement? what)
    {
        if (what is { } w && w.GetProperty("kind").GetString() != "scene") return w.GetRawText();      // файл или запись другого раздела
        var all = SceneTargets(what);
        if (all.Count == 0) return "";
        try
        {
            return string.Join(",", all.Select(t => t.Id)) + "|" + string.Join(",", Common(all)) + "|" + Schema.Components.Count + "|" + ScriptsBroken(what);
        }
        catch (Exception e) when (e is EditorException or InvalidOperationException or KeyNotFoundException)
        {
            return "";
        }
    }

    private void Rebuild()
    {
        var root = rootVisualElement;
        root.Clear();
        rows.Clear();
        var what = Inspected();
        shape = Shape(what);
        switch (what?.GetProperty("kind").GetString())
        {
            case "script":
                (targets, shown) = ([], null);
                root.Add(new ScriptPage(what.Value.GetProperty("path").GetString()!));
                return;
            case "sound":
                (targets, shown) = ([], null);
                root.Add(new SoundPage(what.Value));
                return;
            case "section":
                (targets, shown) = ([], null);
                root.Add(new SectionPage(what.Value));
                return;
            case "page":
                (targets, shown) = ([], null);
                root.Add(new PageStylePage(what.Value));
                return;
        }
        targets = shape.Length > 0 ? SceneTargets(what) : [];
        shown = targets.Count > 0 ? targets[^1] : null;
        if (shown is null)
        {
            root.Add(new HelpBox(EditorWords.Of("inspector.empty"), HelpBoxMessageType.Info));
            return;
        }
        if (targets.Count > 1)
        {
            var many = new Label(EditorWords.Of("inspector.many", targets.Count));
            many.AddToClassList("pg-group");
            root.Add(many);
        }
        bool mine = targets.Any(t => t.Components.Any(c => Schema.GroupOf(c).Key == "scripts"));
        if (ScriptsBroken(what) && mine)                // как в старых «Свойствах»: ошибка сборки — в «Консоли»
            root.Add(new HelpBox(EditorWords.Of("inspector.scripts_stale"), HelpBoxMessageType.Warning));
        bool locked = what is { } w && w.TryGetProperty("locked", out var l) && l.ValueKind == JsonValueKind.True;
        root.Add(Head(targets, locked, ViewName));
        if (targets.Any(t => t.IsFolder)) return;      // папка: только имя, как у старых «Свойств»
        root.Add(new LayerRow(targets));
        if (targets.Count == 1) root.Add(new PrefabBar(shown));
        foreach (var component in Common(targets)) root.Add(Card(targets, component));
        if (targets.Count == 1 && shown.Components.Contains("MeshRenderer")) root.Add(new ObjectMaterials(shown));    // несколько — материалы могут быть разные
        root.Add(new AddComponentPanel(targets));
        Reveal();
    }

    /// <summary>Замок: «Свойства» не переключаются, что бы ни выделили. Тот же замок, что у старых.</summary>
    internal static Button LockButton(bool locked, string view)
    {
        Button? button = null;
        button = new Button(() =>
        {
            locked = !locked;
            button!.text = locked ? "🔒" : "🔓";
            ExtensionHost.Current.Bridge.Call("inspector_lock", new() { ["on"] = locked, ["view"] = view });
        }) { text = locked ? "🔒" : "🔓", tooltip = EditorWords.Of("inspector.lock") };
        button.AddToClassList("pg-lock");
        return button;
    }

    /// <summary>Компоненты, которые есть у всех выделенных, в порядке последнего.</summary>
    private static IReadOnlyList<string> Common(IReadOnlyList<SceneObject> all)
    {
        var shared = all.Select(t => t.Components.ToHashSet()).Aggregate((a, b) => { a.IntersectWith(b); return a; });
        bool flat = shared.Contains("RectTransform");    // у элемента интерфейса место — в RectTransform, Transform не показываем
        return [.. all[^1].Components.Where(c => shared.Contains(c) && !(flat && c == "Transform"))];
    }

    /// <summary>Галочка «включён» и имя вверху «Свойств». Несколько выделенных — «—», где разное; правка — всем.</summary>
    private static VisualElement Head(IReadOnlyList<SceneObject> all, bool locked, string view)
    {
        var target = all[^1];
        var row = new Row();
        row.AddToClassList("pg-head");
        var on = new Toggle { value = target.Active };
        on.RegisterValueChangedCallback(e => { foreach (var t in all) t.Active = e.newValue; });
        var name = new TextField { value = target.Name };
        name.style.flexGrow = 1;
        name.RegisterValueChangedCallback(e => { foreach (var t in all) t.Name = e.newValue; });
        row.Add(on);
        row.Add(name);
        row.Add(LockButton(locked, view));
        void Load()                                     // переименовали или выключили в другом месте
        {
            on.SetValueWithoutNotify(target.Active);
            name.SetValueWithoutNotify(target.Name);
            on.showMixedValue = all.Select(t => t.Active).Distinct().Count() > 1;
            name.showMixedValue = all.Select(t => t.Name).Distinct().Count() > 1;
        }
        Load();
        Bindings.Watch(row, Load);
        return row;
    }

    /// <summary>
    /// Кнопки готовых наборов над полями компонента: одна кнопка ставит несколько полей разом, одной отменой — у всех выделенных.
    /// Были в старых «Свойствах»; у компонента без наборов — ничего (null).
    /// </summary>
    private static VisualElement? Presets(IReadOnlyList<SceneObject> all, string component)
    {
        var sets = Schema.PresetsOf(component);
        if (sets.Count == 0) return null;
        var row = new Row();
        row.AddToClassList("pg-actions");
        row.AddToClassList("pg-presets");
        foreach (var (title, values) in sets)
        {
            var button = new Button(() =>
            {
                foreach (var target in all)
                    ExtensionHost.Current.Bridge.Call("set_fields", new() { ["id"] = target.Id, ["component"] = component, ["values"] = values });
                SceneObject.Forget();
            }) { text = title };
            button.AddToClassList("pg-action");
            row.Add(button);
        }
        return row;
    }

    /// <summary>
    /// Компонент без описания. Его скрипт удалили — карточка называет компонент и файл, который вернуть (данные на объекте
    /// остаются: вернёшь скрипт и соберёшь — всё на месте). Иначе скрипт просто ещё не собран.
    /// </summary>
    private static VisualElement Unknown(string component)
    {
        string about;
        try
        {
            about = ExtensionHost.Current.Bridge.Call("missing_script", new() { ["component"] = component }).GetString() ?? "";
        }
        catch (EditorException)
        {
            about = "";
        }
        if (about.Length == 0) return new Label(EditorWords.Of("inspector.no_schema"));
        var note = new HelpBox(about, HelpBoxMessageType.Warning);
        note.AddToClassList("pg-missing-script");
        return note;
    }

    /// <summary>Карточка компонента: раскрывашка с его полями; заголовок поля (header) — своя раскрывашка внутри.</summary>
    private VisualElement Card(IReadOnlyList<SceneObject> all, string component)
    {
        var target = all[^1];
        var shell = new ComponentCard(all, component);
        var card = shell.Fields;
        if (!Schema.Components.TryGetValue(component, out var fields))
        {
            card.Add(Unknown(component));
            return shell;
        }
        if (Presets(all, component) is { } ready) card.Add(ready);
        VisualElement into = card;
        var custom = all.Count == 1 ? CustomCards.For(component) : null;      // своя карточка — для одного; нескольким — обычные поля
        if (custom is not null) card.Add(custom.Top(target));
        foreach (var field in fields)
        {
            if (field.Kind == "hidden" || custom?.Replaces(field.Name) == true) continue;
            if (field.Kind == "header")
            {
                var section = new Foldout { text = Schema.Label(field.Name) };
                section.AddToClassList("pg-section");
                card.Add(section);
                into = section;
                rows.Add((section, field, component));
                continue;
            }
            var element = FieldMakers.Make(field, FieldSlot.Of(all, component, field.Name));
            into.Add(element);
            rows.Add((element, field, component));
        }
        if (all.Count == 1 && component == "VisualEffect") card.Add(new GraphValues(target));                     // числа, что отдал VFX Graph
        if (all.Count == 1 && ExtensionHost.Current.EditorFor(component, target) is { } extra) card.Add(extra);     // [CustomEditor] из расширений
        return shell;
    }

    /// <summary>Спрятать поля, которые сейчас не нужны (when / unless).</summary>
    private void Reveal()
    {
        if (shown is null) return;
        JsonElement values;
        try
        {
            values = shown.ComponentValues;
        }
        catch (Exception e) when (e is EditorException or InvalidOperationException or KeyNotFoundException)
        {
            return;
        }
        foreach (var (element, field, component) in rows)
        {
            bool visible = field.Visible(name => values.TryGetProperty(component, out var c) && c.TryGetProperty(name, out var v) ? v : null);
            element.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
        }
    }
}
