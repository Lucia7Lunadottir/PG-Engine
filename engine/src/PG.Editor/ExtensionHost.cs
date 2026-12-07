using System.Reflection;
using System.Text.Json;

namespace PG.Editor;

/// <summary>
/// Запускает расширения редактора, написанные на C#: папка Editor проекта. Живёт отдельным процессом,
/// поэтому ошибка или зависание здесь не роняет сам редактор.
/// </summary>
public sealed class ExtensionHost
{
    private const BindingFlags Any = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    /// <summary>Открытое окно или дополнение в «Свойствах».</summary>
    private sealed class View(VisualElement root, object owner)
    {
        public readonly VisualElement Root = root;
        public readonly object Owner = owner;
        public string Title => Owner is EditorWindow { titleContent: { Length: > 0 } title } ? title : Owner.GetType().Name;
    }

    private readonly Dictionary<string, MethodInfo> menus = [];
    private readonly Dictionary<string, Type> editors = [];
    private readonly Dictionary<string, View> views = [];

    public ExtensionHost(Assembly extensions, Bridge bridge, string folder)
    {
        (Bridge, Folder, Current) = (bridge, folder, this);
        foreach (var type in TypesOf(extensions))
        {
            foreach (var method in type.GetMethods(Any))
                if (method.GetCustomAttribute<MenuItemAttribute>() is { } item) menus[item.Path] = method;
            if (type.GetCustomAttribute<CustomEditorAttribute>() is { } editor && typeof(ComponentEditor).IsAssignableFrom(type)) editors[editor.Component] = type;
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

    private void Handle(JsonElement m)
    {
        string Text(string name) => m.GetProperty(name).GetString() ?? "";
        switch (Text("type"))
        {
            case "menu":
                if (!menus.TryGetValue(Text("path"), out var method)) return;
                if (method.GetParameters().Length > 0) throw new InvalidOperationException($"{method.Name}: у метода с [MenuItem] не должно быть параметров");
                method.Invoke(null, null);
                break;
            case "inspect":
                OpenInspector(Text("view"), Text("component"), Text("target"));
                break;
            case "event":
                if (views.TryGetValue(Text("view"), out var view))
                {
                    int id = m.GetProperty("element").GetInt32();
                    view.Root.All().FirstOrDefault(e => e.Id == id && e.enabledSelf)?.Receive(m.GetProperty("value"));
                }
                break;
            case "selection":
                Selection.Changed();
                foreach (var v in views.Values.ToArray()) Safely(() => (v.Owner as EditorWindow)?.OnSelectionChange());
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

    private static void Refresh(View view)
    {
        foreach (var element in view.Root.All()) element.Refresh();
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
            views[name] = view = new View(window.rootVisualElement, window);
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

    private void OpenInspector(string name, string component, string target)
    {
        if (!editors.TryGetValue(component, out var type)) return;
        var editor = (ComponentEditor)Activator.CreateInstance(type)!;
        editor.target = new SceneObject(target);
        var view = views[name] = new View(new VisualElement(), editor);
        Build(view, () => view.Root.Add(editor.CreateInspectorGUI()));
    }

    /// <summary>Упало при постройке — окно всё равно откроется и скажет почему.</summary>
    private void Build(View view, Action build)
    {
        if (Try(build) is not { } problem) return;
        view.Root.Add(new HelpBox(problem.Message));
        Tell(problem);
    }

    private void Safely(Action action)
    {
        if (Try(action) is { } problem) Tell(problem);
    }

    /// <summary>После каждого события: отправить окна, в которых что-то изменилось.</summary>
    private void Flush()
    {
        foreach (var (name, view) in views)
        {
            if (!view.Root.Dirty) continue;
            view.Root.Dirty = false;
            Bridge.Send(new { type = "tree", view = name, title = view.Title, root = view.Root.ToTree() });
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
        var lines = e.ToString().Split('\n').Where(l => l.Contains(".cs:line")).Select(l => l.Trim().Replace(Folder + Path.DirectorySeparatorChar, "")).Where(l => !l.Contains("PG.Editor/") && !l.Contains("PG.Editor\\")).Take(3);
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
