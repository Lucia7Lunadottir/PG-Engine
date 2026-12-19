using PG.Editor.Inspector;
using PG.UIElements;

namespace PG.Editor.LogicPage;

/// <summary>
/// Свои типы проекта: перечисления и структуры. Сверху — их список, «＋ Перечисление», «＋ Структура» и «Переименовать тип»
/// (двойной щелчок по строке — тоже). Выбрала строку — ниже её значения (перечисление) или поля с типами (структура).
/// Правка сразу пишет файл и его C#.
/// </summary>
public sealed class TypeList : LogicPanel
{
    private static readonly NamedRow FreshValue = new("Value", "");
    private static readonly NamedRow FreshField = new("Field", "float");

    private LogicFiles shown = LogicFiles.Empty;

    public TypeList(ILogicEdits edits) : base(edits, "logic.types")
    {
        Rows.Chosen += path => Edits.Call("logic_type_choose", new() { ["path"] = path });
        Rows.Twice += _ => AskRename();
        AddEnum = new Button(() => AskNew("enum", "State")) { text = EditorWords.Of("logic.add_enum") };
        AddStruct = new Button(() => AskNew("struct", "Stats")) { text = EditorWords.Of("logic.add_struct") };
        AddData = new Button(() => AskNew("data", "EnemyData")) { text = EditorWords.Of("logic.add_data") };
        RenameButton = new Button(AskRename) { text = EditorWords.Of("logic.rename_type") };
        Members.Edited += rows => Edits.Call("logic_type_rows", new() { ["rows"] = Plain(rows, HasFields ? "Type" : "") });
        Add(Rows);
        Add(Buttons(AddEnum, AddStruct, AddData));
        Add(RenameButton);
        Add(Asked);
        Add(Members);
        Add(Hint("logic.types_hint"));
    }

    public ChoiceRows Rows { get; } = new();

    public Button AddEnum { get; }

    public Button AddStruct { get; }

    /// <summary>Новые данные: класс файлов .pgdata (её 19.12).</summary>
    public Button AddData { get; }

    /// <summary>У выбранного типа поля с типами (структура, данные), а не одни имена (перечисление).</summary>
    private bool HasFields => shown.Kind is "struct" or "data";

    public Button RenameButton { get; }

    /// <summary>Вопрос об имени нового или переименованного типа.</summary>
    public NameAsk Asked { get; } = new();

    /// <summary>Значения перечисления или поля структуры.</summary>
    public RowsEditor Members { get; } = new();

    public override void Show(LogicState state)
    {
        shown = state.Types;
        bool chosen = shown.Chosen.Length > 0;
        List<(string, string)> items = [.. shown.Items.Select(i => (i.Path, $"{i.Name}   ·   {EditorWords.Of("logic.kind_" + i.Kind)}"))];
        Rows.Show(items, chosen ? [shown.Chosen] : []);
        AddEnum.SetEnabled(state.Project);
        AddStruct.SetEnabled(state.Project);
        AddData.SetEnabled(state.Project);
        RenameButton.SetEnabled(chosen);
        Members.style.display = chosen ? DisplayStyle.Flex : DisplayStyle.None;
        Members.Show(shown.Rows, shown.RowTypes, HasFields ? FreshField : FreshValue);
    }

    private void AskNew(string kind, string start) =>
        Asked.Ask(EditorWords.Of("logic.type_ask"), start, name => Edits.Call("logic_type_add", new() { ["kind"] = kind, ["name"] = name }));

    private void AskRename()
    {
        var file = shown.Items.FirstOrDefault(i => i.Path == shown.Chosen);
        if (file is null) return;
        Asked.Ask(EditorWords.Of("logic.type_ask"), file.Name, name => Edits.Call("logic_type_rename", new() { ["name"] = name }));
    }
}
