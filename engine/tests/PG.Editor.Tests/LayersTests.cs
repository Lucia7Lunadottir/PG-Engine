using System.Numerics;
using System.Text.Json;
using PG.Editor.Layers;
using PG.Pages;
using PG.UIElements;
using Xunit;

namespace PG.Editor.Tests;

/// <summary>Окно «Слои и теги» на C#: чтение ответа редактора, список имён («＋», выбор, «✕») и таблица столкновений.</summary>
public sealed class LayersTests
{
    private sealed class Ruler : IUiMeasure
    {
        public float Advance(char letter, float size, bool bold, string font) => size / 2;

        public Vector2 Picture(string name) => default;
    }

    private static readonly Vector2 Size = new(600, 500);

    private static LayersState State(string layers = """["Enemy", "Wall"]""", string ignore = """[["Wall", "Enemy"]]""") => LayersState.Read(JsonDocument.Parse(
        $$"""{"project": true, "fixed": ["Default"], "layers": {{layers}}, "tags": ["Player"], "ignore": {{ignore}} }""").RootElement);

    private static UiDocument Opened(VisualElement element)
    {
        var page = new UiDocument(HtmlReader.Read($"<style>{EditorStyle.Css}</style>", _ => null), new Ruler());
        element.style.width = Size.X;
        element.style.height = Size.Y;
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

    [Fact]
    public void StateKnowsWhoCollides()
    {
        var state = State();
        Assert.Equal(["Default", "Enemy", "Wall"], state.AllLayers);
        Assert.False(state.Collides("Enemy", "Wall"));          // порядок в паре не важен
        Assert.False(state.Collides("Wall", "Enemy"));
        Assert.True(state.Collides("Default", "Wall"));
        Assert.True(state.Project);
        Assert.Equal(["Player"], state.Tags);
    }

    [Fact]
    public void ListChoosesAsksAndRemoves()
    {
        var list = new NameList("layers.layers", "layers.layers_hint");
        var page = Opened(list);
        var said = new List<string>();
        list.Added += name => said.Add($"+{name}");
        list.Removed += name => said.Add($"-{name}");
        list.Show(["Enemy", "Wall"], ["Default"], active: true);
        page.Draw(Size);
        Assert.Equal(["Enemy", "Wall"], list.Names);
        Assert.False(list.RemoveButton.enabledSelf);            // ничего не выбрано — убирать нечего
        var rows = list.Query<Button>(className: "ly-row").ToList();
        Assert.Equal(2, rows.Count);                            // встроенный слой — надпись, а не кнопка: его не выбрать
        Click(page, rows[1]);
        Assert.Equal("Wall", list.Chosen);
        Assert.True(rows[1].ClassListContains("ly-on") && list.RemoveButton.enabledSelf);
        Click(page, list.RemoveButton);
        Assert.Equal(["-Wall"], said);
        Click(page, list.AddButton);                            // «＋»: поле имени
        Assert.Equal(DisplayStyle.Flex, list.NameField.style.display);
        page.Type("Water");
        page.Key("Enter");
        page.Draw(Size);
        Assert.Equal(["-Wall", "+Water"], said);
        Assert.Equal(DisplayStyle.None, list.NameField.style.display);
        Click(page, list.AddButton);
        page.Type("Lava");
        page.Key("Escape");                                     // передумали
        page.Draw(Size);
        Assert.Equal(2, said.Count);
        list.Show(["Enemy"], ["Default"], active: true);        // выбранное имя убрали — выбора нет
        Assert.Equal("", list.Chosen);
        list.Show(["Enemy"], ["Default"], active: false);       // проекта нет
        Assert.False(list.AddButton.enabledSelf);
    }

    [Fact]
    public void TableIsATriangleAndKeepsItsBoxes()
    {
        var table = new CollisionTable();
        var page = Opened(table);
        var said = new List<string>();
        table.Toggled += (a, b, on) => said.Add($"{a}+{b}={on}");
        table.Show(State());
        page.Draw(Size);
        // три слоя: 3 + 2 + 1 клетка, у каждой пары одна
        Assert.Equal(6, table.Boxes.Count);
        Assert.True(table.Boxes.ContainsKey(("Default", "Wall")) && !table.Boxes.ContainsKey(("Wall", "Default")));
        Assert.False(table.Boxes[("Enemy", "Wall")].value);
        Assert.True(table.Boxes[("Default", "Default")].value);
        var box = table.Boxes[("Default", "Enemy")];
        Click(page, box);
        Assert.Equal(["Default+Enemy=False"], said);
        table.Show(State(ignore: """[["Default", "Enemy"], ["Wall", "Enemy"]]"""));
        Assert.Same(box, table.Boxes[("Default", "Enemy")]);    // те же слои: клетки те же, только галочки
        Assert.False(box.value);
        Assert.Single(said);                                    // показ нового состояния — не правка
        table.Show(State(layers: """["Enemy"]""", ignore: "[]"));
        Assert.Equal(3, table.Boxes.Count);
        Assert.NotSame(box, table.Boxes[("Default", "Enemy")]);
    }
}
