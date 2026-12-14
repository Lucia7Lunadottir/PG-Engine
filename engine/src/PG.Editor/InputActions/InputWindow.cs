using System.Numerics;
using System.Text.Json;
using PG.Editor.Inspector;
using PG.UIElements;

namespace PG.Editor.InputActions;

/// <summary>
/// Окно «Управление» на C#, в три колонки, как окно Input Actions: наборы действий → действия деревом с назначениями
/// и их частями (<see cref="InputTree"/>) → свойства выбранного (<see cref="ActionForm"/> или <see cref="BindingForm"/>).
/// Поверх — окно «Чем вызывать действие» (<see cref="ControlPicker"/>).
/// <para>
/// Действия лежат в документе редактора: окно спрашивает их командой input_state, а правки просит командами input_… —
/// поэтому Ctrl+Z их отменяет. Что выбрано, помнит редактор: вкладка и страница «Настроек» показывают одно и то же.
/// </para>
/// </summary>
public sealed class InputWindow : EditorWindow
{
    private readonly VisualElement maps = new();
    private readonly TextField asked = new();
    private readonly Label badMap = new();
    private readonly Label pads = new();
    private readonly InputTree tree = new();
    private readonly Label propsTitle = new();
    private readonly ScrollView props = new();
    private ActionForm actionForm = null!;
    private BindingForm bindingForm = null!;
    private InputState state = InputState.Empty;
    private ControlPicker? picker;
    private PopupMenu? menu;
    private string shape = "";
    private string renamed = "";            // какой набор переименовывают в поле; пусто — в поле имя нового набора
    private bool asking;

    public InputState State => state;

    public InputTree Tree => tree;

    public ActionForm ActionForm => actionForm;

    public BindingForm BindingForm => bindingForm;

    /// <summary>Окно «Чем вызывать действие», если оно открыто.</summary>
    public ControlPicker? Picker => picker;

    /// <summary>Меню, которое сейчас показано (или показывалось последним).</summary>
    public PopupMenu? Menu => menu;

    /// <summary>Поле имени набора (новый или переименование).</summary>
    public TextField NameField => asked;

    private static JsonElement Call(string name, Dictionary<string, object?>? with = null) => ExtensionHost.Current.Bridge.Call(name, with);

    public override void CreateGUI()
    {
        titleContent = "Input";
        EditorWords.Load(["input.maps", "input.map_add", "input.map_rename", "input.map_hint", "input.actions", "input.add", "input.properties",
            "input.name", "input.action_type", "input.control_type", "input.control_vr", "input.initial", "input.path", "input.path_text",
            "input.composite_part", "input.composite_type", "input.bind", "input.bad_name", "input.pick_title", "input.pick_search",
            "input.pick_listen", "input.pick_listening", "edit.delete"]);
        actionForm = new ActionForm();
        bindingForm = new BindingForm();
        var root = rootVisualElement;
        root.AddToClassList("in-window");
        root.Add(MapsColumn());
        root.Add(ActionsColumn());
        root.Add(PropsColumn());
        tree.Chosen += Choose;
        tree.AddWanted += (action, at) => ShowMenu(BindMenu(action), at);
        tree.MenuWanted += (where, action, at) => ShowMenu(RowMenu(where, action), at);
        foreach (InputForm form in new InputForm[] { actionForm, bindingForm })
        {
            form.Do += Edit;
            form.Menu += ShowMenu;
        }
        bindingForm.PickWanted += OpenPicker;
        Load();
    }

    public override void OnHierarchyChange() => Load();

    // --- три колонки ----------------------------------------------------------------------------------

    private static Label Title(string key)
    {
        var title = new Label(EditorWords.Of(key));
        title.AddToClassList("in-title");
        return title;
    }

    /// <summary>Первая колонка: наборы действий (Game, Menu…), под ними — подключённые геймпады.</summary>
    private VisualElement MapsColumn()
    {
        var column = new VisualElement();
        column.AddToClassList("in-column");
        column.AddToClassList("in-maps");
        var head = new Row();
        head.Add(Title("input.maps"));
        head.Add(InputLook.Small("✎", () => Ask(state.Map), EditorWords.Of("input.map_rename")));
        head.Add(InputLook.Small("＋", () => Ask(""), EditorWords.Of("input.map_add")));
        asked.style.display = DisplayStyle.None;
        asked.RegisterCallback<FocusOutEvent>(e => Answered(!e.cancelled));
        badMap.AddToClassList("in-bad");
        badMap.text = EditorWords.Of("input.bad_name");
        badMap.style.display = DisplayStyle.None;
        maps.AddToClassList("in-map-list");
        maps.tooltip = EditorWords.Of("input.map_hint");
        pads.AddToClassList("in-hint");
        column.Add(head);
        column.Add(asked);
        column.Add(badMap);
        column.Add(maps);
        column.Add(pads);
        return column;
    }

    /// <summary>Вторая колонка: действия открытого набора.</summary>
    private VisualElement ActionsColumn()
    {
        var column = new VisualElement();
        column.AddToClassList("in-column");
        column.AddToClassList("in-actions");
        var head = new Row();
        head.Add(Title("input.actions"));
        head.Add(InputLook.Small("＋", () => Edit("input_add", []), EditorWords.Of("input.add")));
        column.Add(head);
        column.Add(tree);
        return column;
    }

    /// <summary>Третья колонка: свойства выбранного действия или назначения.</summary>
    private VisualElement PropsColumn()
    {
        var column = new VisualElement();
        column.AddToClassList("in-column");
        column.AddToClassList("in-props");
        propsTitle.AddToClassList("in-title");
        props.AddToClassList("in-props-scroll");
        props.Add(actionForm);
        props.Add(bindingForm);
        var head = new Row();               // заголовок — в строке, как у соседних колонок: сам он растягивается, и в колонке занял бы её высоту
        head.Add(propsTitle);
        column.Add(head);
        column.Add(props);
        return column;
    }

    // --- имя набора -----------------------------------------------------------------------------------

    /// <summary>Спросить имя набора в поле над списком: old — какой переименовать; пусто — новый. Enter — да, Escape — нет.</summary>
    private void Ask(string old)
    {
        renamed = old;
        asking = true;
        badMap.style.display = DisplayStyle.None;
        asked.placeholder = EditorWords.Of(old.Length > 0 ? "input.map_rename" : "input.map_add");
        asked.SetValueWithoutNotify(old.Length > 0 ? old : "Menu");
        asked.style.display = DisplayStyle.Flex;
        asked.Focus();
    }

    private void Answered(bool accept)
    {
        if (!asking) return;
        asking = false;
        string name = asked.value.Trim();
        asked.style.display = DisplayStyle.None;
        if (!accept || name.Length == 0 || name == renamed) return;
        bool done = renamed.Length > 0
            ? Asked("input_rename_map", new() { ["old"] = renamed, ["new"] = name })
            : Asked("input_add_map", new() { ["name"] = name });
        badMap.style.display = done ? DisplayStyle.None : DisplayStyle.Flex;        // имя станет словом в C#: не всякое годится
        Load();
    }

    /// <summary>Попросить редактор и узнать, согласился ли он (команда отвечает да или нет).</summary>
    private static bool Asked(string name, Dictionary<string, object?> with)
    {
        try
        {
            return Call(name, with).ValueKind == JsonValueKind.True;
        }
        catch (EditorException)
        {
            return false;
        }
    }

    // --- что показывать -------------------------------------------------------------------------------

    private void Load()
    {
        JsonElement answer;
        try
        {
            answer = Call("input_state");
        }
        catch (EditorException)
        {
            return;
        }
        string raw = answer.GetRawText();
        if (raw == shape) return;
        shape = raw;
        var before = state;
        state = InputState.Read(answer);
        if (!before.Maps.SequenceEqual(state.Maps) || before.Map != state.Map) ShowMaps();
        pads.text = state.Pads;
        tree.Show(state.Actions, state.Where);
        ShowProps();
        FollowPicker(before);
    }

    private void ShowMaps()
    {
        maps.Clear();
        foreach (string name in state.Maps)
        {
            var row = new Button(() => Do("input_map", new() { ["name"] = name })) { text = name };
            row.AddToClassList("in-map");
            row.EnableInClassList("in-on", name == state.Map);
            maps.Add(row);
        }
    }

    private void ShowProps()
    {
        propsTitle.text = state.Props?.Title ?? EditorWords.Of("input.properties");
        actionForm.style.display = state.Props is ActionProps ? DisplayStyle.Flex : DisplayStyle.None;
        bindingForm.style.display = state.Props is BindingProps ? DisplayStyle.Flex : DisplayStyle.None;
        if (state.Props is ActionProps action) actionForm.Show(action);
        if (state.Props is BindingProps binding) bindingForm.Show(binding);
    }

    // --- просьбы редактору ----------------------------------------------------------------------------

    private void Do(string name, Dictionary<string, object?> with)
    {
        try
        {
            Call(name, with);
        }
        catch (EditorException)
        {
        }
        Load();
    }

    /// <summary>Правка из формы свойств. Имя действия редактор может не принять — тогда форма вернёт прежнее и объяснит.</summary>
    private void Edit(string name, Dictionary<string, object?> with)
    {
        if (name == "input_rename")
        {
            if (!Asked(name, with)) actionForm.Refuse();
            Load();
            return;
        }
        Do(name, with);
    }

    private void Choose(Where where) =>
        Do("input_choose", new() { ["action"] = where.Action, ["binding"] = where.Binding, ["part"] = where.Part });

    // --- меню -----------------------------------------------------------------------------------------

    /// <summary>«＋» у действия: какое назначение добавить (у Vector2 — четыре кнопки, у оси — две, у кнопки — модификаторы).</summary>
    private PopupMenu BindMenu(ActionRow action)
    {
        var built = new PopupMenu();
        foreach (var kind in action.Kinds)
            built.Add(kind.Title, () => Do("input_bind", new() { ["action"] = action.Id, ["kind"] = kind.Value }));
        return built;
    }

    /// <summary>Меню строки дерева: у действия — «＋ Чем вызывать ▸» и «Удалить»; у назначения — «Удалить»; у части составного — пусто.</summary>
    private PopupMenu RowMenu(Where where, ActionRow action)
    {
        var built = new PopupMenu();
        if (where.Binding < 0) built.AddSubmenu(EditorWords.Of("input.bind"), BindMenu(action));
        if (where.Part.Length == 0)
            built.Add(EditorWords.Of("edit.delete"), () => Do("input_remove", new() { ["action"] = where.Action, ["binding"] = where.Binding }));
        return built;
    }

    private void ShowMenu(PopupMenu built, Vector2 at)
    {
        menu?.Close();
        menu = built;
        if (built.Texts.Count > 0) built.Show(rootVisualElement, at);
    }

    // --- «Чем вызывать действие» ----------------------------------------------------------------------

    private void OpenPicker()
    {
        if (state.Props is not BindingProps { Path: { } path }) return;
        List<ControlDevice> devices;
        try
        {
            devices = ControlDevice.Read(Call("input_devices"));
        }
        catch (EditorException)
        {
            return;
        }
        ClosePicker();
        picker = new ControlPicker();
        picker.Picked += chosen =>
        {
            ClosePicker();
            Do("input_path", new() { ["path"] = chosen });
        };
        picker.ListenWanted += on => Do("input_listen", new() { ["on"] = on });
        picker.Closed += ClosePicker;
        rootVisualElement.Add(picker);
        picker.Show(devices, path);
        picker.Listening(state.Listening);
    }

    private void ClosePicker()
    {
        if (picker is null) return;
        picker.RemoveFromHierarchy();
        picker = null;
        if (state.Listening) Do("input_listen", new() { ["on"] = false });
    }

    /// <summary>
    /// Пришло новое состояние, а окно выбора открыто: редактор услышал нажатие (перестал слушать, и путь стал другим) или
    /// выбрали другое — окно выбора больше не нужно. Просто перестал слушать (Escape) — остаётся открытым.
    /// </summary>
    private void FollowPicker(InputState before)
    {
        if (picker is null) return;
        string? was = (before.Props as BindingProps)?.Path;
        string? now = (state.Props as BindingProps)?.Path;
        if (now is null || before.Where != state.Where || (before.Listening && !state.Listening && was != now))
        {
            ClosePicker();
            return;
        }
        picker.Listening(state.Listening);
    }
}
