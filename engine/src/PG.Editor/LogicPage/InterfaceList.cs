using PG.Editor.Inspector;
using PG.UIElements;

namespace PG.Editor.LogicPage;

/// <summary>
/// Интерфейсы проекта. Сверху — их список, «＋ Интерфейс» и «Переименовать» (двойной щелчок по строке — тоже).
/// Выбрала строку — ниже галочка «Этот граф реализует» (ставит в граф узел Implements, Ctrl+Z работает) и методы:
/// имя и какое одно значение метод принимает.
/// </summary>
public sealed class InterfaceList : LogicPanel
{
    private static readonly NamedRow Fresh = new("Interact", "none");

    private LogicFiles shown = LogicFiles.Empty;

    public InterfaceList(ILogicEdits edits) : base(edits, "logic.interfaces")
    {
        Rows.Chosen += path => Edits.Call("logic_interface_choose", new() { ["path"] = path });
        Rows.Twice += _ => AskRename();
        AddButton = new Button(AskNew) { text = EditorWords.Of("logic.add_interface") };
        RenameButton = new Button(AskRename) { text = EditorWords.Of("logic.rename_interface") };
        Uses = new Toggle(EditorWords.Of("logic.implements"));
        Uses.RegisterValueChangedCallback(e => Edits.Call("logic_interface_use", new() { ["on"] = e.newValue }));
        Methods.Edited += rows => Edits.Call("logic_interface_methods", new() { ["methods"] = Plain(rows, "Takes") });
        Add(Rows);
        Add(Buttons(AddButton, RenameButton));
        Add(Asked);
        Add(Uses);
        Add(Methods);
        Add(Hint("logic.interfaces_hint"));
    }

    public ChoiceRows Rows { get; } = new();

    public Button AddButton { get; }

    public Button RenameButton { get; }

    /// <summary>Вопрос об имени нового или переименованного интерфейса.</summary>
    public NameAsk Asked { get; } = new();

    public Toggle Uses { get; }

    public RowsEditor Methods { get; } = new();

    public override void Show(LogicState state)
    {
        shown = state.Interfaces;
        bool chosen = shown.Chosen.Length > 0;
        Rows.Show([.. shown.Items.Select(i => (i.Path, i.Name))], chosen ? [shown.Chosen] : []);
        AddButton.SetEnabled(state.Project);
        RenameButton.SetEnabled(chosen);
        Uses.style.display = chosen ? DisplayStyle.Flex : DisplayStyle.None;
        Methods.style.display = chosen ? DisplayStyle.Flex : DisplayStyle.None;
        Uses.SetEnabled(state.CanUse);
        if (Uses.value != state.Uses) Uses.SetValueWithoutNotify(state.Uses);
        Methods.Show(shown.Rows, shown.RowTypes, Fresh);
    }

    private void AskNew() =>
        Asked.Ask(EditorWords.Of("logic.interface_ask"), "IInteractable", name => Edits.Call("logic_interface_add", new() { ["name"] = name }));

    private void AskRename()
    {
        var file = shown.Items.FirstOrDefault(i => i.Path == shown.Chosen);
        if (file is null) return;
        Asked.Ask(EditorWords.Of("logic.interface_ask"), file.Name, name => Edits.Call("logic_interface_rename", new() { ["name"] = name }));
    }
}
