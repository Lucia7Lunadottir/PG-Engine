using System.Numerics;
using PG.Editor.InputActions;
using PG.Editor.Inspector;
using PG.UIElements;

namespace PG.Editor.Animators;

/// <summary>
/// Левая часть «Аниматора»: вкладки «Слои» и «Параметры». Слои — список, «＋» и «✕», вес выбранного слоя и «Кости…»
/// (маска); параметры — имя, значение по умолчанию и «✕», а «＋» открывает меню типов. Пока идёт игра, в полях
/// параметров видно их значения сейчас.
/// </summary>
public sealed class AnimatorLists : VisualElement
{
    private static readonly string[] Types = ["Float", "Int", "Bool", "Trigger"];

    private readonly IAnimatorEdits edits;
    private readonly VisualElement layersPage = new();
    private readonly VisualElement parametersPage = new();
    private readonly VisualElement layerRows = new();
    private readonly VisualElement parameterRows = new();
    private readonly Dictionary<string, VisualElement> values = [];
    private readonly Button[] tabs;
    private AnimatorState state = AnimatorState.Empty;
    private string layersShape = "";
    private string parametersShape = "";

    public AnimatorLists(IAnimatorEdits edits)
    {
        this.edits = edits;
        AddToClassList("sm-lists");
        tabs = [Tab("animator.layers", 0), Tab("animator.parameters", 1)];
        var bar = new Row();
        bar.AddToClassList("pg-tabs");
        foreach (var tab in tabs) bar.Add(tab);
        Weight = new FloatField();
        Weight.AddToClassList("sm-weight");
        Weight.RegisterValueChangedCallback(e => Layers("weight", e.newValue, EditMerge.Key($"animator/weight/{state.LayerId}")));
        MaskButton = new Button(() => MaskWanted?.Invoke(state.LayerId)) { text = EditorWords.Of("animator.mask_button") };
        AddParameter = new Button { text = "＋" };
        AddParameter.AddToClassList("in-small");
        AddParameter.RegisterCallback<ClickEvent>(_ => edits.ShowMenu(TypesMenu(), new Vector2(AddParameter.layout.x, AddParameter.layout.yMax)));
        BuildPages();
        Add(bar);
        Add(layersPage);
        Add(parametersPage);
        ShowTab(0);
    }

    public FloatField Weight { get; }
    public Button MaskButton { get; }
    public Button AddParameter { get; }

    /// <summary>Строки слоёв и параметров, как они стоят в списках.</summary>
    public IReadOnlyList<VisualElement> LayerRows => [.. layerRows.Children()];
    public IReadOnlyList<VisualElement> ParameterRows => [.. parameterRows.Children()];

    /// <summary>Выбрали другой слой: его id.</summary>
    public event Action<string>? LayerChosen;

    /// <summary>Просят маску костей слоя: его id.</summary>
    public event Action<string>? MaskWanted;

    private Button Tab(string wordKey, int page)
    {
        var tab = new Button(() => ShowTab(page)) { text = EditorWords.Of(wordKey) };
        tab.AddToClassList("pg-tab");
        return tab;
    }

    /// <summary>Показать вкладку: 0 — слои, 1 — параметры.</summary>
    public void ShowTab(int page)
    {
        layersPage.style.display = page == 0 ? DisplayStyle.Flex : DisplayStyle.None;
        parametersPage.style.display = page == 1 ? DisplayStyle.Flex : DisplayStyle.None;
        for (int n = 0; n < tabs.Length; n++) tabs[n].EnableInClassList("pg-tab-on", n == page);
    }

    private void BuildPages()
    {
        var tools = new Row();
        tools.AddToClassList("sm-tools");
        tools.Add(InputLook.Small("＋", () => Layers("add")));
        tools.Add(InputLook.Small("✕", () => Layers("remove")));
        tools.Add(new Label(EditorWords.Of("animator.weight")));
        tools.Add(Weight);
        tools.Add(MaskButton);
        layerRows.AddToClassList("sm-rows");
        layersPage.AddToClassList("sm-page");
        layersPage.Add(tools);
        layersPage.Add(layerRows);
        var scroll = new ScrollView();
        scroll.AddToClassList("sm-scroll");
        scroll.Add(parameterRows);
        parameterRows.AddToClassList("sm-rows");
        parametersPage.AddToClassList("sm-page");
        parametersPage.Add(AddParameter);
        parametersPage.Add(scroll);
    }

    /// <summary>Меню «＋» параметров: какого типа добавить.</summary>
    public PopupMenu TypesMenu()
    {
        var menu = new PopupMenu();
        foreach (string type in Types) menu.Add(type, () => Parameter("add", type));
        return menu;
    }

    // --- просьбы редактору ----------------------------------------------------------------------------

    private void Layers(string act, object? value = null, string merge = "") =>
        edits.Do("animator_layers", new() { ["do"] = act, ["layer"] = state.LayerId, ["value"] = value, ["merge"] = merge });

    private void Parameter(string act, string name, object? value = null, string merge = "") =>
        edits.Do("animator_parameter", new() { ["do"] = act, ["name"] = name, ["value"] = value, ["merge"] = merge });

    // --- показать -------------------------------------------------------------------------------------

    public void Show(AnimatorState shown)
    {
        state = shown;
        ShowLayers();
        bool extra = shown.Layer > 0;               // у основного слоя вес всегда 1 и маски нет
        float weight = extra && shown.Layer < shown.Layers.Count ? (float)shown.Layers[shown.Layer].Weight : 1;
        if (Weight.value != weight) Weight.SetValueWithoutNotify(weight);
        Weight.SetEnabled(extra);
        MaskButton.SetEnabled(extra);
        AddParameter.SetEnabled(shown.Open);
        string shape = string.Join('|', shown.Parameters.Select(p => $"{p.Name}:{p.Type}"));
        if (shape != parametersShape) BuildParameters();
        parametersShape = shape;
        ShowValues([.. shown.Parameters.Select(p => p.Default)]);
    }

    private void ShowLayers()
    {
        string shape = $"{state.Layer}|{string.Join('|', state.Layers.Select(l => l.Name))}";
        if (shape == layersShape) return;
        layersShape = shape;
        layerRows.Clear();
        for (int n = 0; n < state.Layers.Count; n++)
        {
            string id = state.Layers[n].Id;
            var row = new Button(() => LayerChosen?.Invoke(id)) { text = state.Layers[n].Name };
            row.AddToClassList("sm-layer");
            row.EnableInClassList("sm-layer-on", n == state.Layer);
            layerRows.Add(row);
        }
    }

    private void BuildParameters()
    {
        parameterRows.Clear();
        values.Clear();
        foreach (var parameter in state.Parameters) parameterRows.Add(ParameterRow(parameter));
    }

    /// <summary>Строка параметра: имя (записывается, когда из поля ушли), значение по умолчанию и «✕».</summary>
    private Row ParameterRow(AnimParameter parameter)
    {
        string name = parameter.Name;
        var row = new Row();
        row.AddToClassList("sm-parameter");
        var title = new TextField { value = name };
        title.RegisterCallback<FocusOutEvent>(e =>
        {
            string typed = title.value.Trim();
            if (e.cancelled || typed.Length == 0 || typed == name) title.SetValueWithoutNotify(name);
            else Parameter("rename", name, typed);
        });
        row.Add(title);
        if (parameter.Type is "Bool" or "Trigger")
        {
            var box = new Toggle();
            box.RegisterValueChangedCallback(e => Parameter("default", name, e.newValue ? 1.0 : 0.0));
            values[name] = box;
        }
        else
        {
            var box = new FloatField();
            box.AddToClassList("sm-value");
            box.RegisterValueChangedCallback(e => Parameter("default", name, e.newValue, EditMerge.Key($"animator/default/{name}")));
            values[name] = box;
        }
        row.Add(values[name]);
        row.Add(InputLook.Small("✕", () => Parameter("remove", name)));
        return row;
    }

    /// <summary>Числа в полях параметров по порядку: значения по умолчанию, а пока идёт игра — значения сейчас.</summary>
    public void ShowValues(IReadOnlyList<double> numbers)
    {
        for (int n = 0; n < state.Parameters.Count && n < numbers.Count; n++)
        {
            if (!values.TryGetValue(state.Parameters[n].Name, out var box)) continue;
            if (box is Toggle toggle && toggle.value != numbers[n] > .5) toggle.SetValueWithoutNotify(numbers[n] > .5);
            if (box is FloatField number && number.value != (float)numbers[n]) number.SetValueWithoutNotify((float)numbers[n]);
        }
    }
}
