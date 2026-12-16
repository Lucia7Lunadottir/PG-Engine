using System.Numerics;
using System.Reflection;
using System.Text.Json;
using PG.Pages;
using PG.UIElements;

namespace PG.Editor;

/// <summary>
/// Запускает расширения редактора, написанные на C#: папка Editor проекта. Живёт отдельным процессом,
/// поэтому ошибка или зависание здесь не роняет сам редактор.
/// </summary>
public sealed class ExtensionHost
{
    private const BindingFlags Any = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    /// <summary>
    /// Открытое окно или дополнение в «Свойствах»: страница с корнем окна. Раскладывает её тот же движок интерфейса, что и игру;
    /// редактор только рисует готовый список и присылает мышь и клавиши.
    /// </summary>
    private sealed class View
    {
        public readonly VisualElement Root;
        public readonly object Owner;
        public readonly UiDocument Document;
        public Vector2 Size;
        public string Shown = "";

        /// <summary>Какую перерисовку страницы отправили последней (<see cref="UiDocument.Painted"/>); −1 — отправить заново.</summary>
        public long Painted = -1;

        /// <summary>Редактор показывает окно настоящими виджетами (Qt), а не картинкой.</summary>
        public bool Widgets;
        public DateTime Last = DateTime.UtcNow;

        public View(VisualElement root, object owner, IExtensionPainter painter)
        {
            (Root, Owner) = (root, owner);
            var page = HtmlReader.Read($"<style>{EditorStyle.Css}</style>", _ => null);
            root.AddToClassList("pg-window");
            page.Root.Add(root.Node);
            Document = new UiDocument(page, painter.Measure);
        }

        public string Title => Owner is EditorWindow { titleContent: { Length: > 0 } title } ? title : Owner.GetType().Name;
    }

    private readonly Dictionary<string, MethodInfo> menus = [];
    private readonly Dictionary<string, Type> editors = [];
    private readonly Dictionary<string, View> views = [];

    private readonly IExtensionPainter painter;

    /// <summary>Встроенные окна редактора на новом интерфейсе: открывает сам редактор по имени ("open").</summary>
    private static readonly Dictionary<string, Type> builtins = new()
    {
        ["inspector"] = typeof(Inspector.InspectorWindow),
        ["timeline"] = typeof(Timeline.TimelineWindow),
        ["hierarchy"] = typeof(Hierarchy.HierarchyWindow),
        ["console"] = typeof(ConsolePanel.ConsoleWindow),
        ["animation"] = typeof(Animation.AnimationWindow),
        ["profiler"] = typeof(Profiling.ProfilerWindow),
        ["mixer"] = typeof(Mixer.MixerWindow),
        ["texts"] = typeof(Texts.TextsWindow),
        ["input"] = typeof(InputActions.InputWindow),
        ["layers"] = typeof(Layers.LayersWindow),
        ["settings"] = typeof(Settings.SettingsWindow),
        ["project"] = typeof(ProjectFiles.ProjectWindow),
        ["build"] = typeof(Building.BuildWindow),
        ["shader"] = typeof(Graphs.ShaderGraphWindow),
        ["vfx"] = typeof(Graphs.VfxGraphWindow),
        ["logic"] = typeof(LogicPage.LogicGraphWindow),
        ["animator"] = typeof(Animators.AnimatorWindow),
        ["canvas"] = typeof(UiCanvas.CanvasWindow),
        ["page"] = typeof(PageDesigner.PageWindow),
    };

    /// <summary>extensions — сборка расширений проекта; null — их нет, работают только встроенные окна.</summary>
    public ExtensionHost(Assembly? extensions, Bridge bridge, string folder, IExtensionPainter painter)
    {
        (Bridge, Folder, Current, this.painter) = (bridge, folder, this, painter);
        SceneObject.Forget();                           // знание об объектах, привязки и описание — только от этого редактора
        Bindings.Forget();
        Inspector.EditorWords.Forget();
        Inspector.Schema.Forget();
        foreach (var type in extensions is null ? [] : TypesOf(extensions))
        {
            foreach (var method in type.GetMethods(Any))
                if (method.GetCustomAttribute<MenuItemAttribute>() is { } item) menus[item.Path] = method;
            if (type.GetCustomAttribute<CustomEditorAttribute>() is { } editor && typeof(ComponentEditor).IsAssignableFrom(type))
                editors[editor.Component] = type;
        }
    }

    /// <summary>Хост один на процесс: до него дотягиваются Scene, Selection и GUI.</summary>
    public static ExtensionHost Current { get; private set; } = null!;

    public Bridge Bridge { get; }
    public string Folder { get; }

    private static IEnumerable<Type> TypesOf(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException e)
        {
            return e.Types.OfType<Type>();
        }
    }

    /// <summary>Работать, пока открыт редактор.</summary>
    public void Run()
    {
        Bridge.Send(new
        {
            type = "hello", editors = editors.Keys,
            menus = menus.Select(m => new { path = m.Key, shortcut = m.Value.GetCustomAttribute<MenuItemAttribute>()!.Shortcut }),
        });
        while (Bridge.Next() is { } message)
        {
            try
            {
                Handle(message);
            }
            catch (Exception e)
            {
                Tell(e);
            }
            Flush();
            Bridge.Send(new { type = "done" });
        }
    }

    /// <summary>
    /// Хозяин окон на C# (Shell): разобрать всё, что он положил в очередь (ввод, «открыть окно»), не дожидаясь Python.
    /// Рисует он сам — <see cref="Frame"/>, без перевода в JSON.
    /// </summary>
    public void Pump()
    {
        while (Bridge.Next() is { } message)
        {
            try
            {
                Handle(message);
            }
            catch (Exception e)
            {
                Tell(e);
            }
        }
    }

    /// <summary>Окно для хозяина: имя, заголовок, что нарисовать.</summary>
    public readonly record struct Drawn(string Name, string Title, IReadOnlyList<UiDraw> Draws, bool Typing);

    /// <summary>Кадр хозяина окон: каждое открытое окно с размером рисует себя.</summary>
    public List<Drawn> Frame()
    {
        var found = new List<Drawn>();
        foreach (var (name, view) in views)
        {
            if (view.Widgets || view.Size.X < 1 || view.Size.Y < 1) continue;
            var now = DateTime.UtcNow;
            float delta = (float)Math.Min(.1, (now - view.Last).TotalSeconds);
            view.Last = now;
            found.Add(new Drawn(name, view.Title, view.Document.Draw(view.Size, delta), view.Document.Typing));
        }
        return found;
    }

    private void Handle(JsonElement m)
    {
        string Text(string name) => m.GetProperty(name).GetString() ?? "";
        switch (Text("type"))
        {
            case "menu":
                if (!menus.TryGetValue(Text("path"), out var method)) return;
                if (method.GetParameters().Length > 0)
                    throw new InvalidOperationException($"{method.Name}: у метода с [MenuItem] не должно быть параметров");
                method.Invoke(null, null);
                break;
            case "inspect":
                OpenInspector(Text("view"), Text("component"), Text("target"));
                break;
            case "open":
                OpenBuiltin(Text("name"), Text("view"));
                break;
            case "schema":
                Inspector.Schema.Read(m.GetProperty("components"), m.TryGetProperty("groups", out var groups) ? groups : null,
                    m.TryGetProperty("calls", out var calls) ? calls : null, m.TryGetProperty("assets", out var assets) ? assets : null,
                    m.TryGetProperty("presets", out var presets) ? presets : null);
                break;
            case "size" or "mouse" or "context" or "leave" or "wheel" or "text" or "key" or "tick" or "theme" or "drop":
                if (views.TryGetValue(Text("view"), out var view)) Input(view, m);
                break;
            case "widgets":                             // окно — настоящими виджетами редактора
                if (views.TryGetValue(Text("view"), out var shown)) (shown.Widgets, shown.Shown, shown.Painted) = (true, "", -1);
                break;
            case "set" or "press":                      // поменяли поле или нажали кнопку в виджете
                if (views.TryGetValue(Text("view"), out var on) && UiWidgets.Find(on.Document.Root, Text("key")) is { } element)
                {
                    if (Text("type") == "set") on.Document.Set(element, Text("value"));
                    else on.Document.Press(element);
                }
                break;
            case "field_menu":                          // правая кнопка на поле в окне-виджетах: копировать, вставить, сбросить
                if (views.TryGetValue(Text("view"), out var asked) && UiWidgets.Find(asked.Document.Root, Text("key")) is { } clicked)
                    Safely(() => Inspector.FieldMakers.Menu(VisualElement.Of(clicked)));
                break;
            case "sound_look":                          // длина и картинка звука, который попросили посмотреть
                Inspector.SoundPage.Looked(m.GetProperty("answer"));
                break;
            case "sound_at":                            // где сейчас играет звук; меньше нуля — доиграл
                Inspector.SoundPage.At(m.GetProperty("at").GetSingle());
                break;
            case "selection":
                Selection.Changed();
                foreach (var v in views.Values.ToArray())
                    Safely(() => (v.Owner as EditorWindow)?.OnSelectionChange());
                break;
            case "changed":
                Scene.Changed();
                foreach (var v in views.Values.ToArray()) Safely(() => Refresh(v));
                break;
            case "close":
                if (views.Remove(Text("view"), out var gone)) (gone.Owner as EditorWindow)?.OnDestroy();
                break;
        }
    }

    /// <summary>Мышь над полем — ключ анимации с его значением в этот момент.</summary>
    private static void KeyField(View view)
    {
        for (var node = view.Document.At(view.Document.Pointer); node is not null; node = node.Parent)
            if (node.Owner is VisualElement element && FieldSlot.Of(element) is { Path: { } path } slot)
            {
                Current.Bridge.Call("key_field", new() { ["section"] = slot.Section, ["path"] = path, ["value"] = slot.Read() });
                return;
            }
    }

    private static string[] Strings(JsonElement m, string name) =>
        m.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array ? [.. v.EnumerateArray().Where(s => s.ValueKind == JsonValueKind.String).Select(s => s.GetString()!)] : [];

    /// <summary>Отдать брошенное полю под мышью или тому, кто вокруг него (ObjectField, AssetField). true — взяли.</summary>
    private static bool Drop(View view, Vector2 at, string[] entities, string[] files)
    {
        for (var node = view.Document.At(at); node is not null; node = node.Parent)
            if (node.Owner is IDropPlace spot && spot.Drop(at, files) || node.Owner is IDropTarget target && target.Drop(entities, files)) return true;
        return false;
    }

    /// <summary>Мышь, клавиши и размер окна — в страницу, как в игре.</summary>
    private static void Input(View view, JsonElement m)
    {
        float Number(string name) => m.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetSingle() : 0;
        var at = new Vector2(Number("x"), Number("y"));
        bool Held(string name) => m.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;
        view.Document.Modifiers(Held("ctrl"), Held("shift"), Held("alt"), Held("middle"));
        switch (m.GetProperty("type").GetString())
        {
            case "context":                             // правая кнопка: элементу под мышью — ContextClickEvent
                view.Document.Context(at);
                break;
            case "size":
                view.Size = new Vector2(Number("width"), Number("height"));
                break;
            case "theme":                               // цвета темы редактора: переменные CSS окна
                foreach (var color in m.GetProperty("colors").EnumerateObject())
                    view.Document.Root.SetStyle("--" + color.Name, color.Value.GetString() ?? "");
                break;
            case "mouse":
                view.Document.Mouse(at, m.GetProperty("held").GetBoolean());
                break;
            case "leave":
                view.Document.Mouse(null, false);
                break;
            case "wheel":
                view.Document.Wheel(at, Number("notches"));
                break;
            case "drop":                                // перетащили объект из иерархии или файл из «Проекта»
                Drop(view, at, Strings(m, "entities"), Strings(m, "files"));
                break;
            case "text":
                var letter = m.GetProperty("text").GetString() ?? "";
                if (!view.Document.Typing && letter is "i" or "I" or "ш" or "Ш") KeyField(view);      // как в старых «Свойствах»: I над полем — ключ анимации
                else view.Document.Type(letter);
                break;
            case "key":
                view.Document.Key(m.GetProperty("key").GetString() ?? "");
                break;
            case "tick":                                // такт: окно, которое что-то играет, двигает своё время
                (view.Owner as EditorWindow)?.Update();
                break;
        }
    }

    private static void Refresh(View view)
    {
        Bindings.Refresh();
        (view.Owner as EditorWindow)?.OnHierarchyChange();
        (view.Owner as ComponentEditor)?.OnHierarchyChange();
    }

    // --- окна ---------------------------------------------------------------------------------
    private static string NameOf(Type window) => "window:" + window.FullName;

    internal EditorWindow ShowWindow(Type type, string title)
    {
        var name = NameOf(type);
        if (!views.TryGetValue(name, out var view))
        {
            var window = (EditorWindow)Activator.CreateInstance(type)!;
            window.titleContent = title;
            views[name] = view = new View(window.rootVisualElement, window, painter);
            Build(view, window.CreateGUI);
        }
        Bridge.Send(new { type = "show", view = name, title = view.Title });
        return (EditorWindow)view.Owner;
    }

    internal void CloseWindow(Type type)
    {
        if (!views.Remove(NameOf(type), out var view)) return;
        Bridge.Send(new { type = "hide", view = NameOf(type) });
        ((EditorWindow)view.Owner).OnDestroy();
    }

    /// <summary>Открытое окно по имени вида ("builtin:inspector", "window:…"); null — такого нет.</summary>
    public EditorWindow? WindowOf(string view) => views.TryGetValue(view, out var found) ? found.Owner as EditorWindow : null;

    private void OpenBuiltin(string name, string view)
    {
        if (!builtins.TryGetValue(name, out var type) || views.ContainsKey(view)) return;
        var window = (EditorWindow)Activator.CreateInstance(type)!;
        window.ViewName = view;                         // «Ещё одни „Свойства“» — то же окно под другим именем, со своим замком
        views[view] = new View(window.rootVisualElement, window, painter);
        Build(views[view], window.CreateGUI);
    }

    /// <summary>
    /// Редактор компонента из расширения ([CustomEditor]) для «Свойств»: его интерфейс под полями карточки, как у старых «Свойств».
    /// null — такого нет. Упал при постройке — вместо него объяснение, окно «Свойств» не падает.
    /// </summary>
    internal VisualElement? EditorFor(string component, SceneObject target)
    {
        if (!editors.TryGetValue(component, out var type)) return null;
        var holder = new VisualElement();
        holder.AddToClassList("pg-extension-editor");
        if (Try(() =>
        {
            var editor = (ComponentEditor)Activator.CreateInstance(type)!;
            editor.target = target;
            holder.Add(editor.CreateInspectorGUI());
        }) is { } problem)
        {
            Tell(problem);
            holder.Add(new HelpBox($"{type.Name}: {problem.Message}", HelpBoxMessageType.Error));
        }
        return holder;
    }

    private void OpenInspector(string name, string component, string target)
    {
        if (!editors.TryGetValue(component, out var type)) return;
        var editor = (ComponentEditor)Activator.CreateInstance(type)!;
        editor.target = new SceneObject(target);
        var view = views[name] = new View(new VisualElement(), editor, painter);
        Build(view, () => view.Root.Add(editor.CreateInspectorGUI()));
    }

    /// <summary>Упало при постройке — окно всё равно откроется и скажет почему.</summary>
    private void Build(View view, Action build)
    {
        if (Try(build) is not { } problem) return;
        view.Root.Add(new HelpBox(problem.Message, HelpBoxMessageType.Error));
        Tell(problem);
    }

    private void Safely(Action action)
    {
        if (Try(action) is { } problem) Tell(problem);
    }

    /// <summary>После каждого события: разложить окна и отправить те, что выглядят иначе. Плавные переходы идут по "tick".</summary>
    private void Flush()
    {
        foreach (var (name, view) in views)
        {
            if (view.Widgets)
            {
                var tree = JsonSerializer.Serialize(UiWidgets.Tree(view.Root.Node));
                if (tree == view.Shown) continue;
                view.Shown = tree;
                using var parsed = JsonDocument.Parse(tree);
                Bridge.Send(new { type = "widgets", view = name, title = view.Title, tree = parsed.RootElement.Clone() });
                continue;
            }
            if (view.Size.X < 1 || view.Size.Y < 1) continue;
            var now = DateTime.UtcNow;
            float delta = (float)Math.Min(.1, (now - view.Last).TotalSeconds);
            view.Last = now;
            var draws = view.Document.Draw(view.Size, delta);
            if (view.Document.Painted == view.Painted) continue;        // не перерисовалось — не переводим в текст (замер 16.12: «Проект» 9 → 17+ кадров)
            view.Painted = view.Document.Painted;
            var text = JsonSerializer.Serialize(draws.Select(painter.Show));
            if (text == view.Shown) continue;
            view.Shown = text;
            using var json = JsonDocument.Parse(text);
            Bridge.Send(new { type = "draws", view = name, title = view.Title, draws = json.RootElement.Clone(), typing = view.Document.Typing });
        }
    }

    private static Exception? Try(Action action)
    {
        try
        {
            action();
            return null;
        }
        catch (Exception e)
        {
            return e;
        }
    }

    /// <summary>Ошибка — в «Консоль», со строками из файлов человека.</summary>
    private void Tell(Exception e)
    {
        while (e is TargetInvocationException { InnerException: { } inner }) e = inner;
        var all = e.ToString().Split('\n').Where(l => l.Contains(".cs:line")).Select(l => l.Trim().Replace(Folder + Path.DirectorySeparatorChar, "")).ToList();
        var theirs = all.Where(l => !l.Contains("PG.Editor/") && !l.Contains("PG.Editor\\")).ToList();
        var lines = (theirs.Count > 0 ? theirs : all).Take(3);         // упало встроенное окно: тогда строки движка, а не пусто
        Bridge.Send(new { type = "error", text = string.Join('\n', lines.Prepend($"{e.GetType().Name}: {e.Message}")) });
    }

    /// <summary>Прочитать сборку в память: файл не занят, и его можно пересобрать.</summary>
    public static Assembly Load(string path)
    {
        var symbols = Path.ChangeExtension(path, ".pdb");
        var context = System.Runtime.Loader.AssemblyLoadContext.Default;
        // ссылки на код игры лежат рядом
        context.Resolving += (c, name) => Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!, name.Name + ".dll") is var near && File.Exists(near) ? c.LoadFromStream(new MemoryStream(File.ReadAllBytes(near))) : null;
        return context.LoadFromStream(new MemoryStream(File.ReadAllBytes(path)), File.Exists(symbols) ? new MemoryStream(File.ReadAllBytes(symbols)) : null);
    }
}
