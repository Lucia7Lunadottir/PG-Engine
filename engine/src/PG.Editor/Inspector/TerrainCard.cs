using System.Text.Json;
using PG.UIElements;

namespace PG.Editor.Inspector;

/// <summary>
/// Terrain: сверху инструменты (соседняя земля, рисование, лес, настройки), под ними страница инструмента.
/// Кисть рисует в сцене инструмент редактора «terrain», лес — «trees»; карточка выбирает их и их значения.
/// Делает то же, что panels/inspector/terrain_card.py; правки — командами редактора (app/remote_terrain.py).
/// </summary>
public sealed partial class TerrainCard : ICustomCard
{
    private static readonly string[] Tabs = ["neighbor", "paint", "trees", "settings"];
    private static readonly string[] Modes = ["raise_lower", "paint", "set_height", "smooth"];
    private static readonly Dictionary<string, string> Brushes = new() { ["raise_lower"] = "Raise", ["paint"] = "Paint", ["set_height"] = "SetHeight", ["smooth"] = "Smooth" };
    private static readonly string[] Parts = ["Color", "Texture", "Tiling", "Softness"];
    private const int MostLayers = 8;

    /// <summary>Что выбрано на страницах: помнится между объектами, пока открыт редактор.</summary>
    private static class State
    {
        public static string Tab = "paint", Mode = "raise_lower", Shape = "Soft";
        public static float Radius = 8, Strength = .3f, Height;
        public static int Layer = 1;
        public static float TreeRadius = 6, Gap = 2.5f;
        public static int Count = 5;
    }

    public string Component => "Terrain";

    /// <summary>Все поля Terrain — на странице «Настройки» или в палитре слоёв.</summary>
    public bool Replaces(string field) => true;

    private static string W(string key, object? value = null) => EditorWords.Of(key, value);

    private static string FieldOf(int layer, string part) => (part == "Color" ? "Layer" : part) + layer;

    public VisualElement Top(SceneObject target)
    {
        EditorWords.Load([.. Tabs.Select(t => $"terrain.tab.{t}"), .. Modes.Select(m => $"terrain.mode.{m}"), .. Modes.Select(m => $"terrain.help.{m}"),
            "terrain.help.neighbor", "terrain.help.trees", "terrain.brush", "terrain.brush_tip", "terrain.size", "terrain.opacity", "terrain.height", "terrain.flatten_all", "terrain.layer",
            "terrain.layer_add", "terrain.layer_remove", .. Parts.Select(p => $"terrain.part.{p}"), "terrain.trees_create", "option.Radius", "option.Gap",
            "option.Count", "component.heightmap_import", "component.heightmap_export", "terrain.shape.Soft", "terrain.shape.Hard", "terrain.shape.Noise"]);
        var top = new VisualElement();
        top.AddToClassList("pg-terrain");
        top.style.flexDirection = FlexDirection.Column;
        var bar = new Row();
        bar.AddToClassList("pg-tabs");
        var title = new Label();
        title.AddToClassList("pg-group");
        var pages = new Dictionary<string, VisualElement>
        {
            ["neighbor"] = Help("terrain.help.neighbor"),
            ["paint"] = PaintPage(target),
            ["trees"] = TreesPage(),
            ["settings"] = SettingsPage(target),
        };
        var buttons = new Dictionary<string, Button>();
        // кисть берётся щелчком по вкладке — об этом легко забыть (её 16.12): отдельная кнопка «Кисть» у вкладок с кистью
        var brush = new Button(() => Use(State.Tab)) { text = "🖌 " + W("terrain.brush"), tooltip = W("terrain.brush_tip") };
        brush.AddToClassList("pg-terrain-brush");
        void Open(string tab, bool use)
        {
            State.Tab = tab;
            title.text = W($"terrain.tab.{tab}");
            foreach (var (name, page) in pages) page.style.display = name == tab ? DisplayStyle.Flex : DisplayStyle.None;
            foreach (var (name, button) in buttons) button.EnableInClassList("pg-tab-on", name == tab);
            brush.style.display = tab == "settings" ? DisplayStyle.None : DisplayStyle.Flex;
            if (use) Use(tab);                          // щёлкнули сами — взять и инструмент сцены
        }
        foreach (var tab in Tabs)
        {
            var button = new Button(() => Open(tab, true)) { text = W($"terrain.tab.{tab}") };
            button.AddToClassList("pg-tab");
            buttons[tab] = button;
            bar.Add(button);
        }
        top.Add(bar);
        var head = new Row();
        title.style.flexGrow = 1;
        head.Add(title);
        head.Add(brush);
        top.Add(head);
        foreach (var page in pages.Values) top.Add(page);
        Open(State.Tab, false);
        return top;
    }

    private static Label Help(string key)
    {
        var help = new Label(W(key));
        help.AddToClassList("pg-hint");
        return help;
    }

    private static void UseTool(string name, Dictionary<string, object> values) =>
        ExtensionHost.Current.Bridge.Call("use_tool", new() { ["name"] = name, ["values"] = values });

    private static void UsePaint() => UseTool("terrain", new()
    {
        ["Brush"] = Brushes[State.Mode], ["Shape"] = State.Shape, ["Radius"] = State.Radius, ["Strength"] = State.Strength, ["Height"] = State.Height, ["Layer"] = State.Layer,
    });

    /// <summary>Взять кисть вкладки tab (у «Настроек» кисти нет).</summary>
    private static void Use(string tab)
    {
        if (tab == "neighbor") UseTool("terrain", new() { ["Brush"] = "Neighbor" });
        else if (tab == "paint") UsePaint();
        else if (tab == "trees") UseTrees();
    }

    /// <summary>Кисть леса с последними настройками вкладки «Лес» (её же берёт кнопка у компонента Trees).</summary>
    internal static void UseTrees() => UseTool("trees", new() { ["Radius"] = State.TreeRadius, ["Gap"] = State.Gap, ["Count"] = State.Count });

    // --- рисование ---------------------------------------------------------------------------------
    private static VisualElement PaintPage(SceneObject target)
    {
        var page = Column("pg-terrain-page");
        var mode = new DropdownField(null, [.. Modes], Array.IndexOf(Modes, State.Mode)) { formatListItemCallback = m => W($"terrain.mode.{m}") };
        var help = new Label();
        help.AddToClassList("pg-hint");
        page.Add(mode);
        page.Add(help);
        var shapes = new Row();
        shapes.AddToClassList("pg-pair");
        var shapeButtons = new Dictionary<string, Button>();
        page.Add(shapes);                               // кнопки форм — ниже, когда всё, что они обновляют, уже есть
        var size = new Slider(W("terrain.size"), .5f, 100) { value = State.Radius, showInputField = true };
        size.RegisterValueChangedCallback(e => { State.Radius = e.newValue; UsePaint(); });
        var strength = new Slider(W("terrain.opacity"), .01f, 2) { value = State.Strength, showInputField = true };
        strength.RegisterValueChangedCallback(e => { State.Strength = e.newValue; UsePaint(); });
        var height = new FloatField(W("terrain.height")) { value = State.Height };
        height.RegisterValueChangedCallback(e => { State.Height = e.newValue; UsePaint(); });
        var flatten = new Button(() => Call("terrain_flatten", new() { ["id"] = target.Id, ["height"] = State.Height })) { text = W("terrain.flatten_all") };
        page.Add(size);
        page.Add(strength);
        page.Add(height);
        page.Add(flatten);
        var palette = Column("pg-palette-wrap");
        page.Add(palette);
        mode.RegisterValueChangedCallback(e => { State.Mode = e.newValue; Shown(); UsePaint(); });
        foreach (var pair in Call("brush_shapes", []).EnumerateArray())
        {
            string shape = pair[0].GetString()!;
            var button = new Button(() => { State.Shape = shape; Shown(); UsePaint(); }) { tooltip = W($"terrain.shape.{shape}") };
            button.AddToClassList("pg-brush");
            button.Add(new Image { source = pair[1].GetString()! });
            shapeButtons[shape] = button;
            shapes.Add(button);
        }
        string shownLayers = "";
        void Shown()
        {
            help.text = W($"terrain.help.{State.Mode}");
            foreach (var (name, button) in shapeButtons) button.EnableInClassList("pg-brush-on", name == State.Shape);
            bool setting = State.Mode == "set_height";
            height.style.display = flatten.style.display = setting ? DisplayStyle.Flex : DisplayStyle.None;
            palette.style.display = State.Mode == "paint" ? DisplayStyle.Flex : DisplayStyle.None;
            shownLayers = "";
            Palette();
        }
        void Palette()
        {
            JsonElement values;
            try
            {
                values = target.ComponentValues.GetProperty("Terrain");
            }
            catch (Exception e) when (e is EditorException or InvalidOperationException or KeyNotFoundException)
            {
                return;
            }
            int count = Math.Clamp(values.TryGetProperty("LayerCount", out var c) && c.ValueKind == JsonValueKind.Number ? c.GetInt32() : 4, 1, MostLayers);
            State.Layer = Math.Clamp(State.Layer, 1, count);
            string Text(int n, string part) => values.TryGetProperty(FieldOf(n, part), out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
            var now = $"{count}|{State.Layer}|" + string.Join(",", Enumerable.Range(1, count).Select(n => Text(n, "Color") + Text(n, "Texture")));
            if (now == shownLayers) return;             // перестраиваем, только если поменялись слои: иначе поле потеряло бы ввод
            shownLayers = now;
            palette.Clear();
            var grid = new Row();
            grid.AddToClassList("pg-palette");
            for (int n = 1; n <= count; n++)
            {
                int layer = n;
                var swatch = new Button(() => { State.Layer = layer; shownLayers = ""; Palette(); UsePaint(); });
                swatch.AddToClassList("pg-swatch");
                swatch.EnableInClassList("pg-swatch-on", n == State.Layer);
                var picture = new VisualElement();
                picture.AddToClassList("pg-swatch-picture");
                picture.Node.SetStyle("background-color", Text(n, "Color") is { Length: > 0 } color ? color : "#808080");
                if (Text(n, "Texture") is { Length: > 0 } texture) picture.Add(new Image { source = texture });
                swatch.Add(picture);
                swatch.Node.Set("type", "swatch");     // редактору (виджеты Qt): плитка с цветом и картинкой слоя
                swatch.Node.Set("value", Text(n, "Color") is { Length: > 0 } tint ? tint : "#808080");
                swatch.Node.Set("src", Text(n, "Texture"));
                swatch.Add(new Label(W("terrain.layer", n)));
                grid.Add(swatch);
            }
            palette.Add(grid);
            var buttons = new Row();
            buttons.AddToClassList("pg-pair");
            if (count < MostLayers) buttons.Add(new Button(() => Call("terrain_layer", new() { ["id"] = target.Id, ["what"] = "add" })) { text = W("terrain.layer_add") });
            if (count > 1) buttons.Add(new Button(() =>
            {
                Call("terrain_layer", new() { ["id"] = target.Id, ["what"] = "remove", ["number"] = State.Layer });
                State.Layer = Math.Max(1, State.Layer - 1);
            }) { text = W("terrain.layer_remove") });
            palette.Add(buttons);
            var fields = Schema.Components.GetValueOrDefault("Terrain") ?? [];
            foreach (var part in Parts)
            {
                var name = FieldOf(State.Layer, part);
                if (fields.FirstOrDefault(f => f.Name == name) is not { } f) continue;
                var element = FieldMakers.Make(f with { Name = name }, FieldSlot.Of(target, "Terrain", name));
                if (element.Q<Label>(className: "unity-base-field__label") is { } label) label.text = W($"terrain.part.{part}");
                palette.Add(element);
            }
        }
        Shown();
        Bindings.Watch(page, Palette);
        return page;
    }

    // --- лес и настройки ------------------------------------------------------------------------------
    private static VisualElement TreesPage()
    {
        var page = Column("pg-terrain-page");
        page.Add(Help("terrain.help.trees"));
        var radius = new Slider(W("option.Radius"), .5f, 100) { value = State.TreeRadius, showInputField = true };
        radius.RegisterValueChangedCallback(e => { State.TreeRadius = e.newValue; UseTrees(); });
        var gap = new FloatField(W("option.Gap")) { value = State.Gap };
        gap.RegisterValueChangedCallback(e => { State.Gap = Math.Max(.1f, e.newValue); UseTrees(); });
        var count = new IntegerField(W("option.Count")) { value = State.Count };
        count.RegisterValueChangedCallback(e => { State.Count = Math.Clamp(e.newValue, 1, 200); UseTrees(); });
        page.Add(radius);
        page.Add(gap);
        page.Add(count);
        var forest = new Button(() => Scene.Create("trees")) { text = W("terrain.trees_create") };
        void Check()
        {
            bool none;
            try
            {
                none = Scene.With("Trees").Count == 0;
            }
            catch (EditorException)
            {
                return;
            }
            forest.style.display = none ? DisplayStyle.Flex : DisplayStyle.None;      // лес уже есть — второй не нужен
        }
        page.Add(forest);
        Check();
        Bindings.Watch(page, Check);
        return page;
    }

    /// <summary>Обычные поля Terrain и карта высот, как Terrain Settings.</summary>
    private static VisualElement SettingsPage(SceneObject target)
    {
        var page = Column("pg-terrain-page");
        VisualElement into = page;
        foreach (var f in Schema.Components.GetValueOrDefault("Terrain") ?? [])
        {
            if (f.Kind == "hidden" || IsLayerField(f.Name)) continue;
            if (f.Kind == "header")
            {
                var section = new Foldout { text = Schema.Label(f.Name) };
                section.AddToClassList("pg-section");
                page.Add(section);
                into = section;
                continue;
            }
            into.Add(FieldMakers.Make(f, FieldSlot.Of(target, "Terrain", f.Name)));
        }
        var files = new Row();
        files.AddToClassList("pg-pair");
        foreach (var what in new[] { "heightmap_import", "heightmap_export" })
            files.Add(new Button(() => Call("terrain_heightmap", new() { ["id"] = target.Id, ["what"] = what })) { text = W($"component.{what}") });
        page.Add(files);
        return page;
    }

    /// <summary>Поле слоя палитры (Layer3, Texture3…): его показывает палитра на странице «Рисование».</summary>
    private static bool IsLayerField(string name) => LayerField().IsMatch(name);

    [System.Text.RegularExpressions.GeneratedRegex(@"^(Layer|Texture|Tiling|Softness)\d+$")]
    private static partial System.Text.RegularExpressions.Regex LayerField();

    private static VisualElement Column(string className)
    {
        var column = new VisualElement();
        column.AddToClassList(className);
        column.style.flexDirection = FlexDirection.Column;
        return column;
    }

    private static JsonElement Call(string name, Dictionary<string, object?> with) => ExtensionHost.Current.Bridge.Call(name, with);
}
