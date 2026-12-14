using System.Numerics;
using PG.Editor.Inspector;
using PG.UIElements;

namespace PG.Editor.InputActions;

/// <summary>
/// Форма свойств в правой колонке «Управления»: либо действия (<see cref="ActionForm"/>), либо назначения
/// (<see cref="BindingForm"/>). Do — просьба редактору (команда input_… и её параметры); Menu — показать меню у точки.
/// </summary>
public abstract class InputForm : VisualElement
{
    /// <summary>Просьба редактору: имя команды и параметры.</summary>
    public event Action<string, Dictionary<string, object?>>? Do;

    /// <summary>Показать меню (что добавить «＋») у точки окна.</summary>
    public event Action<PopupMenu, Vector2>? Menu;

    protected InputForm() => AddToClassList("in-form");

    protected void Ask(string command, Dictionary<string, object?> with) => Do?.Invoke(command, with);

    /// <summary>Раздел Interactions или Processors: его кнопки — в команды input_stack_… со своим именем списка.</summary>
    protected InputStackView Stack(string list)
    {
        var view = new InputStackView();
        view.AddWanted += at =>
        {
            var menu = new PopupMenu();
            foreach (var choice in view.Choices)
                menu.Add(choice.Title, () => Ask("input_stack_add", new() { ["list"] = list, ["name"] = choice.Value }));
            Menu?.Invoke(menu, at);
        };
        view.Removed += index => Ask("input_stack_remove", new() { ["list"] = list, ["index"] = index });
        view.Moved += (index, step) => Ask("input_stack_move", new() { ["list"] = list, ["index"] = index, ["step"] = step });
        view.Changed += (index, key, value) => Ask("input_stack_change", new() { ["list"] = list, ["index"] = index, ["key"] = key, ["value"] = value });
        return view;
    }

    protected static Label SectionTitle()
    {
        var title = new Label();
        title.AddToClassList("in-form-title");
        return title;
    }
}

/// <summary>Свойства действия: Action (имя, Action Type, Control Type, Initial State Check), Interactions, Processors.</summary>
public sealed class ActionForm : InputForm
{
    private readonly Label section = SectionTitle();
    private readonly TextField title = new();
    private readonly Label bad = new();
    private readonly DropdownField kind;
    private readonly DropdownField control;
    private readonly Toggle initial = new();
    private readonly VisualElement controlRow;
    private readonly VisualElement initialRow;
    private readonly InputStackView interactions;
    private readonly InputStackView processors;
    private ActionProps? shown;

    public TextField Name => title;

    public DropdownField Kind => kind;

    public DropdownField Control => control;

    public Toggle Initial => initial;

    public InputStackView Interactions => interactions;

    public InputStackView Processors => processors;

    /// <summary>Строки Control Type и Initial State Check видны не у всех действий.</summary>
    public bool ControlShown => controlRow.style.display != DisplayStyle.None;

    public bool InitialShown => initialRow.style.display != DisplayStyle.None;

    public ActionForm()
    {
        kind = InputLook.Dropdown([]);
        control = InputLook.Dropdown([]);
        interactions = Stack("interactions");
        processors = Stack("processors");
        controlRow = InputLook.Line(EditorWords.Of("input.control_type"), control);
        initialRow = InputLook.Line(EditorWords.Of("input.initial"), initial);
        bad.AddToClassList("in-bad");
        bad.text = EditorWords.Of("input.bad_name");
        bad.style.display = DisplayStyle.None;
        title.RegisterCallback<FocusOutEvent>(Renamed);
        kind.RegisterValueChangedCallback(_ => Types());
        control.RegisterValueChangedCallback(_ => Types());
        initial.RegisterValueChangedCallback(e => Ask("input_initial", new() { ["on"] = e.newValue }));
        Add(section);
        Add(InputLook.Line(EditorWords.Of("input.name"), title));
        Add(bad);
        Add(InputLook.Line(EditorWords.Of("input.action_type"), kind));
        Add(controlRow);
        Add(initialRow);
        Add(interactions);
        Add(processors);
    }

    public void Show(ActionProps props)
    {
        bool other = shown?.Name != props.Name;
        shown = props;
        section.text = props.Section;
        if (other) bad.style.display = DisplayStyle.None;
        title.SetValueWithoutNotify(props.Name);
        InputLook.Retitle(kind, props.ActionTypes);
        kind.SetValueWithoutNotify(props.ActionType);
        // Bone, Eyes, Pose — устройства VR, которых у движка пока нет: в списке помечены, выбрать их редактор не даст
        string vr = EditorWords.Of("input.control_vr");
        InputLook.Retitle(control, [.. props.ControlTypes.Select(c => c.Enabled ? c : c with { Title = $"{c.Title} — {vr}" })]);
        control.SetValueWithoutNotify(props.ControlType);
        initial.SetValueWithoutNotify(props.Initial);
        controlRow.style.display = props.ShowControl ? DisplayStyle.Flex : DisplayStyle.None;
        initialRow.style.display = props.ShowInitial ? DisplayStyle.Flex : DisplayStyle.None;
        interactions.Show(props.Interactions);
        processors.Show(props.Processors);
    }

    /// <summary>Имя не подошло (оно станет словом в C#): вернуть прежнее и объяснить.</summary>
    public void Refuse()
    {
        if (shown is not null) title.SetValueWithoutNotify(shown.Name);
        bad.style.display = DisplayStyle.Flex;
    }

    private void Renamed(FocusOutEvent e)
    {
        string wanted = title.value.Trim();
        if (shown is null) return;
        if (e.cancelled || wanted == shown.Name)
        {
            title.SetValueWithoutNotify(shown.Name);
            return;
        }
        Ask("input_rename", new() { ["name"] = wanted });
    }

    private void Types() => Ask("input_types", new() { ["action_type"] = kind.value, ["control_type"] = control.value });
}

/// <summary>
/// Путь назначения: кнопка открывает окно со всеми устройствами, поиском и «Слушать»; «T» — написать путь текстом
/// (Key/W, Pad/South).
/// </summary>
public sealed class PathField : VisualElement
{
    private readonly Button choose;
    private readonly TextField text = new();
    private string path = "";

    /// <summary>Просят окно выбора.</summary>
    public event Action? ChooseWanted;

    /// <summary>Путь написали текстом.</summary>
    public event Action<string>? Typed;

    public Button Choose => choose;

    public TextField Text => text;

    public PathField()
    {
        AddToClassList("in-path");
        style.flexDirection = FlexDirection.Row;
        choose = new Button(() => ChooseWanted?.Invoke());
        choose.AddToClassList("in-path-button");
        text.AddToClassList("in-path-text");
        text.style.display = DisplayStyle.None;
        text.RegisterCallback<FocusOutEvent>(Left);
        Add(choose);
        Add(text);
        Add(InputLook.Small("T", Switch, EditorWords.Of("input.path_text")));
    }

    public void Show(string value, string title)
    {
        path = value;
        choose.text = $"{title}  ▾";
        choose.tooltip = value;
        text.SetValueWithoutNotify(value);
    }

    /// <summary>«T»: кнопка ↔ поле с текстом пути.</summary>
    private void Switch()
    {
        bool typing = text.style.display == DisplayStyle.None;
        text.style.display = typing ? DisplayStyle.Flex : DisplayStyle.None;
        choose.style.display = typing ? DisplayStyle.None : DisplayStyle.Flex;
    }

    private void Left(FocusOutEvent e)
    {
        string wanted = text.value.Trim();
        if (e.cancelled || wanted == path)
        {
            text.SetValueWithoutNotify(path);
            return;
        }
        Typed?.Invoke(wanted);
    }
}

/// <summary>
/// Свойства назначения. Обычное или часть составного: Binding (Path, у части — Composite Part). Составное целиком:
/// Composite (Composite Type и его параметры). Processors — у всего, кроме части составного.
/// </summary>
public sealed class BindingForm : InputForm
{
    private readonly Label section = SectionTitle();
    private readonly PathField path = new();
    private readonly DropdownField part;
    private readonly DropdownField composite;
    private readonly VisualElement pathRow;
    private readonly VisualElement partRow;
    private readonly VisualElement compositeRow;
    private readonly VisualElement paramRows = new();
    private readonly InputStackView processors;
    private readonly List<ParamEditor> editors = [];
    private string paramShape = "";

    /// <summary>Просят окно «Чем вызывать действие».</summary>
    public event Action? PickWanted;

    public PathField Path => path;

    public DropdownField Part => part;

    public DropdownField Composite => composite;

    public InputStackView Processors => processors;

    /// <summary>Редакторы параметров составного (Mode, Min, Max…).</summary>
    public IReadOnlyList<ParamEditor> Params => editors;

    public bool PathShown => pathRow.style.display != DisplayStyle.None;

    public bool ProcessorsShown => processors.style.display != DisplayStyle.None;

    public BindingForm()
    {
        part = InputLook.Dropdown([]);
        composite = InputLook.Dropdown([]);
        processors = Stack("processors");
        pathRow = InputLook.Line(EditorWords.Of("input.path"), path);
        partRow = InputLook.Line(EditorWords.Of("input.composite_part"), part);
        compositeRow = InputLook.Line(EditorWords.Of("input.composite_type"), composite);
        paramRows.AddToClassList("in-params");
        path.ChooseWanted += () => PickWanted?.Invoke();
        path.Typed += value => Ask("input_path", new() { ["path"] = value });
        part.RegisterValueChangedCallback(e => Ask("input_part", new() { ["part"] = e.newValue }));
        composite.RegisterValueChangedCallback(e => Ask("input_composite", new() { ["kind"] = e.newValue }));
        Add(section);
        Add(compositeRow);
        Add(paramRows);
        Add(pathRow);
        Add(partRow);
        Add(processors);
    }

    public void Show(BindingProps props)
    {
        section.text = props.Section;
        pathRow.style.display = props.Path is null ? DisplayStyle.None : DisplayStyle.Flex;
        if (props.Path is not null) path.Show(props.Path, props.PathTitle);
        partRow.style.display = props.Part is null ? DisplayStyle.None : DisplayStyle.Flex;
        if (props.Part is not null)
        {
            InputLook.Retitle(part, props.Parts);
            part.SetValueWithoutNotify(props.Part);
        }
        compositeRow.style.display = props.Composite is null ? DisplayStyle.None : DisplayStyle.Flex;
        if (props.Composite is not null)
        {
            InputLook.Retitle(composite, props.Composite.Types);
            composite.SetValueWithoutNotify(props.Composite.Type);
        }
        ShowParams(props.Composite?.Params ?? []);
        processors.style.display = props.Processors is null ? DisplayStyle.None : DisplayStyle.Flex;
        if (props.Processors is not null) processors.Show(props.Processors);
    }

    /// <summary>Параметры составного: те же поля — только новые значения; другие — строим заново.</summary>
    private void ShowParams(IReadOnlyList<InputField> fields)
    {
        string now = string.Join(",", fields.Select(f => f.Key + f.Kind));
        if (now == paramShape)
        {
            for (int i = 0; i < fields.Count; i++) editors[i].Show(fields[i]);
            return;
        }
        paramShape = now;
        paramRows.Clear();
        editors.Clear();
        foreach (var field in fields)
        {
            var editor = ParamEditor.For(field);
            editor.Changed += value => Ask("input_param", new() { ["key"] = editor.Key, ["value"] = value });
            editors.Add(editor);
            paramRows.Add(editor.Row);
        }
    }
}
