using System.Numerics;
using System.Text.Json;
using PG.Editor.LogicPage;
using PG.Pages;
using PG.UIElements;
using Xunit;

namespace PG.Editor.Tests;

/// <summary>Вкладка «Логика» на C#: чтение ответа редактора, полоса «Собрать», переменные, интерфейсы и свои типы.</summary>
public sealed class LogicPageTests
{
    private sealed class Ruler : IUiMeasure
    {
        public float Advance(char letter, float size, bool bold, string font) => size / 2;

        public Vector2 Picture(string name) => default;
    }

    /// <summary>Вместо редактора: помнит просьбы и отвечает заготовленным.</summary>
    private sealed class Asked : ILogicEdits
    {
        public List<string> Said { get; } = [];

        public string Answer { get; set; } = "true";

        public JsonElement? Call(string command, Dictionary<string, object?> with)
        {
            Said.Add($"{command} {JsonSerializer.Serialize(with)}");
            return JsonDocument.Parse(Answer).RootElement;
        }
    }

    private static readonly Vector2 Size = new(272, 900);

    private const string Usual = """
        {"file": "Logic/Door.pglogic", "project": true, "status": "ready",
         "variables": [{"id": "a", "name": "Health", "type": "float", "on": false}, {"id": "b", "name": "Target", "type": "Object", "on": true}],
         "interfaces": {"items": [{"path": "/p/IDamageable.pginterface", "name": "IDamageable"}, {"path": "/p/IInteractable.pginterface", "name": "IInteractable"}],
                        "chosen": "/p/IInteractable.pginterface", "methods": [{"Name": "Interact", "Takes": "none"}, {"Name": "Push", "Takes": "float"}],
                        "takes": ["none", "float", "Object"], "uses": true, "can_use": true},
         "types": {"items": [{"path": "/p/Mood.pgtype", "name": "Mood", "kind": "enum"}, {"path": "/p/Stats.pgtype", "name": "Stats", "kind": "struct"}],
                   "chosen": "/p/Stats.pgtype", "kind": "struct", "rows": [{"Name": "Health", "Type": "float"}], "member_types": ["float", "int", "Mood"]}}
        """;

    private static LogicState State(string json = Usual) => LogicState.Read(JsonDocument.Parse(json).RootElement);

    private static UiDocument Opened(VisualElement element)
    {
        var page = new UiDocument(HtmlReader.Read($"<style>{EditorStyle.Css}</style>", _ => null), new Ruler());
        element.style.width = Size.X;
        VisualElement.Of(page.Root).Add(element);
        page.Draw(Size);
        return page;
    }

    private static void Click(UiDocument page, VisualElement element)
    {
        var box = element.layout;
        var at = new Vector2(box.x + box.width / 2, box.y + box.height / 2);
        page.Mouse(at, false);
        page.Mouse(at, true);
        page.Mouse(at, false);
        page.Draw(Size);
    }

    private static void Answer(UiDocument page, string text, string key = "Enter")
    {
        page.Type(text);
        page.Key(key);
        page.Draw(Size);
    }

    [Fact]
    public void StateReadsEverythingAroundTheGraph()
    {
        var state = State();
        Assert.Equal("Logic/Door.pglogic", state.File);
        Assert.True(state.Project && state.Uses && state.CanUse);
        Assert.Equal("ready", state.Status);
        Assert.Equal(new LogicVariable("b", "Target", "Object", true), state.Variables[1]);
        Assert.Equal(new NamedRow("Push", "float"), state.Interfaces.Rows[1]);
        Assert.Equal(["none", "float", "Object"], state.Interfaces.RowTypes);
        Assert.Equal("struct", state.Types.Kind);
        Assert.Equal(["float", "int", "Mood"], state.Types.RowTypes);
        var asEnum = State(Usual.Replace("\"kind\": \"struct\", \"rows\": [{\"Name\": \"Health\", \"Type\": \"float\"}]", "\"kind\": \"enum\", \"rows\": [{\"Name\": \"Calm\"}]"));
        Assert.Empty(asEnum.Types.RowTypes);                    // у значения перечисления типа нет: только имя
        Assert.Equal(new NamedRow("Calm", ""), asEnum.Types.Rows[0]);
    }

    [Fact]
    public void BarAsksANameOnlyWhenItIsNeeded()
    {
        var editor = new Asked();
        var bar = new LogicBar(editor);
        var page = Opened(bar);
        bar.Show(State());
        Assert.Equal("ready", bar.Status);
        Click(page, bar.BuildButton);                           // у графа есть файл: собирается сразу
        Assert.Equal(["logic_build {}"], editor.Said);
        Assert.False(bar.Asked.Asking);
        editor.Answer = "\"name\"";                             // графа без файла не собрать: редактор просит имя
        Click(page, bar.BuildButton);
        Assert.True(bar.Asked.Asking);
        Assert.Equal("Logic", bar.Asked.Field.value);
        Answer(page, "2");
        Assert.Equal("logic_build {\"name\":\"Logic2\"}", editor.Said[^1]);
        Assert.False(bar.Asked.Asking);
        Click(page, bar.NewButton);
        Answer(page, "x", "Escape");                            // передумали — просьбы нет
        Assert.Equal(3, editor.Said.Count);
        Click(page, bar.CollapseButton);
        Assert.Equal("Method", bar.Asked.Field.value);
        Answer(page, "");
        Assert.Equal("logic_collapse {\"name\":\"Method\"}", editor.Said[^1]);
    }

    [Fact]
    public void VariablesAreChosenAndAdded()
    {
        var editor = new Asked();
        var list = new VariableList(editor);
        var page = Opened(list);
        list.Show(State());
        page.Draw(Size);
        Assert.Equal(["a", "b"], list.Rows.Keys);
        Assert.Equal("Health   ·   float", list.Rows.RowOf("a").text);
        Assert.True(list.Rows.RowOf("b").ClassListContains("lg-on") && !list.Rows.RowOf("a").ClassListContains("lg-on"));
        var row = list.Rows.RowOf("a");
        Click(page, row);
        Assert.Equal(["logic_variable_pick {\"id\":\"a\",\"show\":false}"], editor.Said);
        Click(page, row);                                       // второй щелчок сразу — двойной: показать узел в графе
        Assert.Equal("logic_variable_pick {\"id\":\"a\",\"show\":true}", editor.Said[^1]);
        list.Show(State());
        Assert.Same(row, list.Rows.RowOf("a"));                 // те же переменные: строки не перестраиваются
        Click(page, list.AddButton);
        Assert.Equal("logic_variable_add {}", editor.Said[^1]);
    }

    [Fact]
    public void InterfacesShowMethodsOfTheChosenOne()
    {
        var editor = new Asked();
        var list = new InterfaceList(editor);
        var page = Opened(list);
        list.Show(State());
        page.Draw(Size);
        Assert.True(list.Rows.RowOf("/p/IInteractable.pginterface").ClassListContains("lg-on"));
        Assert.True(list.Uses.value);
        Assert.Equal(["Interact", "Push"], list.Methods.Names.Select(n => n.value));
        Assert.Equal("float", list.Methods.Kinds[1].value);
        Click(page, list.Rows.RowOf("/p/IDamageable.pginterface"));
        Assert.Equal(["logic_interface_choose {\"path\":\"/p/IDamageable.pginterface\"}"], editor.Said);
        Click(page, list.Uses);
        Assert.Equal("logic_interface_use {\"on\":false}", editor.Said[^1]);
        Click(page, list.RenameButton);                         // в поле — нынешнее имя
        Assert.Equal("IInteractable", list.Asked.Field.value);
        Answer(page, "2");
        Assert.Equal("logic_interface_rename {\"name\":\"IInteractable2\"}", editor.Said[^1]);
        Click(page, list.AddButton);
        Answer(page, "");
        Assert.Equal("logic_interface_add {\"name\":\"IInteractable\"}", editor.Said[^1]);
        Click(page, list.Methods.AddButton);                    // «＋»: ещё один метод
        Assert.EndsWith("{\"Name\":\"Interact\",\"Takes\":\"none\"}]}", editor.Said[^1]);
        Assert.StartsWith("logic_interface_methods", editor.Said[^1]);
        list.Show(State(Usual.Replace("\"chosen\": \"/p/IInteractable.pginterface\"", "\"chosen\": \"\"")));
        Assert.Equal(DisplayStyle.None, list.Methods.style.display);       // ничего не выбрано — методов и галочки нет
        Assert.False(list.RenameButton.enabledSelf);
    }

    [Fact]
    public void RowsAreRenamedMovedAndRemoved()
    {
        var rows = new RowsEditor();
        var page = Opened(rows);
        List<string> said = [];
        rows.Edited += changed => said.Add(string.Join(",", changed.Select(r => $"{r.Name}:{r.Type}")));
        List<NamedRow> shown = [new("Health", "float"), new("Speed", "int")];
        rows.Show(shown, ["float", "int"], new NamedRow("Field", "float"));
        page.Draw(Size);
        var first = rows.Names[0];
        Click(page, first);
        Answer(page, "Max");
        Assert.Equal(["HealthMax:float,Speed:int"], said);
        Click(page, first);
        Answer(page, "zzz", "Escape");                          // Escape: имя прежнее, правки нет
        Assert.Equal("Health", first.value);
        Assert.Single(said);
        var buttons = rows.Query<Button>(className: "in-small").ToList();      // у строки: ↑ ↓ ✕, в конце — «＋»
        Click(page, buttons[1]);                                // первую строку — ниже
        Assert.Equal("Speed:int,Health:float", said[^1]);
        Click(page, buttons[0]);                                // выше первой некуда
        Assert.Equal(2, said.Count);
        Click(page, buttons[5]);                                // «✕» второй строки
        Assert.Equal("Health:float", said[^1]);
        rows.Show(shown, ["float", "int"], new NamedRow("Field", "float"));
        Assert.Same(first, rows.Names[0]);                      // столько же строк: поля те же
        rows.Show([new("Calm", "")], [], new NamedRow("Value", ""));
        Assert.Empty(rows.Kinds);                               // перечисление: у строки только имя
        Click(page, rows.AddButton);
        Assert.Equal("Calm:,Value:", said[^1]);
    }

    [Fact]
    public void TypesAskKindAndWriteRows()
    {
        var editor = new Asked();
        var list = new TypeList(editor);
        var page = Opened(list);
        list.Show(State());
        page.Draw(Size);
        // название вида — слово редактора: в тесте оно бывает и ключом, и переводом (слова общие на все тесты), поэтому сверяем начало
        Assert.StartsWith("Mood   ·   ", list.Rows.RowOf("/p/Mood.pgtype").text);
        Assert.Equal("float", list.Members.Kinds[0].value);
        Click(page, list.AddEnum);
        Assert.Equal("State", list.Asked.Field.value);
        Answer(page, "");
        Assert.Equal("logic_type_add {\"kind\":\"enum\",\"name\":\"State\"}", editor.Said[^1]);
        Click(page, list.AddStruct);
        Answer(page, "2");
        Assert.Equal("logic_type_add {\"kind\":\"struct\",\"name\":\"Stats2\"}", editor.Said[^1]);
        Click(page, list.AddData);                                  // её 19.12: данные .pgdata из «Логики»
        Answer(page, "");
        Assert.Equal("logic_type_add {\"kind\":\"data\",\"name\":\"EnemyData\"}", editor.Said[^1]);
        Click(page, list.Members.AddButton);
        Assert.Equal("logic_type_rows {\"rows\":[{\"Name\":\"Health\",\"Type\":\"float\"},{\"Name\":\"Field\",\"Type\":\"float\"}]}", editor.Said[^1]);
        Click(page, list.RenameButton);
        Answer(page, "X");
        Assert.Equal("logic_type_rename {\"name\":\"StatsX\"}", editor.Said[^1]);
    }

    /// <summary>Её 20.12: «вёрстка поплыла» — четыре кнопки типов не помещались в ряд, подписи вылезали и налезали на соседей.</summary>
    [Fact]
    public void TypeButtonsWrapToTheNextRowAndKeepTheirWordsInside()
    {
        var list = new TypeList(new Asked());
        var page = Opened(list);
        string types = Usual[Usual.IndexOf("\"types\"", StringComparison.Ordinal)..];
        list.Show(State(Usual.Replace(types, """
            "types": {"items": [], "chosen": "", "kind": "", "rows": [], "member_types": []}}
            """)));
        page.Draw(Size);
        Button[] buttons = [list.AddEnum, list.AddStruct, list.AddData, list.RenameButton];
        float oneLine = buttons.Min(b => b.layout.height);
        foreach (var button in buttons)
        {
            float words = button.text.Length * 7;                        // Ruler: буква — половина размера шрифта (14)
            Assert.True(button.layout.width >= words, $"{button.text}: {button.layout.width} < {words}");
            Assert.True(button.layout.xMax <= Size.X + 1 && button.layout.height < oneLine + 1);
        }
        foreach (var one in buttons)
            foreach (var other in buttons.Where(b => b != one))
                Assert.True(one.layout.xMax <= other.layout.x || other.layout.xMax <= one.layout.x || one.layout.yMax <= other.layout.y || other.layout.yMax <= one.layout.y);
        Assert.Equal(DisplayStyle.None, list.Rows.style.display.value);      // типов нет: пустая рамка была похожа на поле ввода
        list.Show(State());
        page.Draw(Size);
        Assert.Equal(DisplayStyle.Flex, list.Rows.style.display.value);
        Assert.True(list.Rows.layout.height > 30);
    }
}
