using System.Text.Json;
using PG.Editor.Inspector;
using PG.UIElements;

namespace PG.Editor.Layers;

/// <summary>
/// Окно «Слои и теги» на C#: слева список слоёв, рядом список тегов, справа таблица «Кто с кем сталкивается».
/// <para>
/// Слои и теги — настройка проекта (файл Layers.pglayers), а не сцены: окно спрашивает их командой layers_state и просит
/// layers_add, layers_remove, layers_collide; редактор записывает сразу. Ctrl+Z их не отменяет — как и раньше.
/// </para>
/// </summary>
public sealed class LayersWindow : EditorWindow
{
    private NameList layers = null!;
    private NameList tags = null!;
    private readonly CollisionTable table = new();
    private LayersState state = LayersState.Empty;
    private string shape = "";

    public LayersState State => state;

    public NameList LayerList => layers;

    public NameList TagList => tags;

    public CollisionTable Table => table;

    private static JsonElement Call(string name, Dictionary<string, object?>? with = null) => ExtensionHost.Current.Bridge.Call(name, with);

    public override void CreateGUI()
    {
        titleContent = "Layers and Tags";
        EditorWords.Load(["layers.layers", "layers.layers_hint", "layers.tags", "layers.tags_hint", "layers.matrix", "layers.builtin", "input.bad_name"]);
        layers = new NameList("layers.layers", "layers.layers_hint");
        tags = new NameList("layers.tags", "layers.tags_hint");
        layers.AddToClassList("ly-first");
        tags.AddToClassList("ly-second");
        Wire(layers, "layers");
        Wire(tags, "tags");
        table.Toggled += (a, b, on) => Do("layers_collide", new() { ["a"] = a, ["b"] = b, ["on"] = on });
        var root = rootVisualElement;
        root.AddToClassList("ly-window");
        root.Add(layers);
        root.Add(tags);
        root.Add(Matrix());
        Load();
    }

    public override void OnHierarchyChange() => Load();

    /// <summary>Правая часть: заголовок и таблица под ним.</summary>
    private VisualElement Matrix()
    {
        var page = new VisualElement();
        page.AddToClassList("ly-matrix");
        var title = new Label(EditorWords.Of("layers.matrix"));
        title.AddToClassList("ly-title");
        var scroll = new ScrollView();
        scroll.AddToClassList("ly-table-scroll");
        scroll.Add(table);
        page.Add(title);
        page.Add(scroll);
        return page;
    }

    /// <summary>Кнопки списка — в команды редактора: kind — «layers» или «tags».</summary>
    private void Wire(NameList list, string kind)
    {
        list.Added += name =>
        {
            bool done = Do("layers_add", new() { ["kind"] = kind, ["name"] = name });
            if (!done) list.Refuse();
        };
        list.Removed += name => Do("layers_remove", new() { ["kind"] = kind, ["name"] = name });
    }

    private void Load()
    {
        JsonElement answer;
        try
        {
            answer = Call("layers_state");
        }
        catch (EditorException)
        {
            return;
        }
        string raw = answer.GetRawText();
        if (raw == shape) return;
        shape = raw;
        state = LayersState.Read(answer);
        layers.Show(state.Layers, state.Fixed, state.Project);
        tags.Show(state.Tags, [], state.Project);
        table.Show(state);
    }

    /// <summary>Попросить редактор; true — он согласился. Потом перечитать, что получилось.</summary>
    private bool Do(string name, Dictionary<string, object?> with)
    {
        bool done;
        try
        {
            done = Call(name, with).ValueKind == JsonValueKind.True;
        }
        catch (EditorException)
        {
            done = false;
        }
        Load();
        return done;
    }
}
