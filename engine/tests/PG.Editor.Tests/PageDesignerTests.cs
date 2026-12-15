using System.Numerics;
using System.Text.Json;
using PG.Editor.PageDesigner;
using PG.Pages;
using PG.UIElements;
using Xunit;

namespace PG.Editor.Tests;

/// <summary>Дизайнер страниц HTML на C#: чтение ответа редактора, «что под мышью», куда встанет элемент списка и мышь на поле.</summary>
public sealed class PageDesignerTests
{
    private sealed class Ruler : IUiMeasure
    {
        public float Advance(char letter, float size, bool bold, string font) => size / 2;

        public Vector2 Picture(string name) => default;
    }

    private static readonly Vector2 Size = new(880, 680);       // страница 800×600 с полями по 40 встаёт в такое окно один к одному

    private static string Element(string box, int parent, bool written = true, bool absolute = false, bool row = false, bool hidden = false) =>
        $$"""{"box": {{box}}, "parent": {{parent}}, "hidden": {{(hidden ? "true" : "false")}}, "written": {{(written ? "true" : "false")}}, "absolute": {{(absolute ? "true" : "false")}}, "row": {{(row ? "true" : "false")}}, "bare": false}""";

    /// <summary>
    /// Страница 800×600: 1 — свободная карточка; 2 — список-столбик с пунктами 3, 4 и 5; 6 — кусочек текста внутри пункта 3,
    /// созданный движком (в HTML его нет).
    /// </summary>
    private static PageState State(int selected = -1) => PageState.Read(JsonDocument.Parse($$"""
        {"version": 1, "file": "Pages/m.html", "screen": [800, 600], "draws": [], "selected": {{selected}}, "writes": true, "text": "Раз",
         "elements": [{{Element("[0, 0, 800, 600]", -1)}}, {{Element("[100, 50, 200, 100]", 0, absolute: true)}}, {{Element("[400, 100, 300, 120]", 0)}},
                      {{Element("[400, 100, 300, 40]", 2)}}, {{Element("[400, 140, 300, 40]", 2)}}, {{Element("[400, 180, 300, 40]", 2)}},
                      {{Element("[410, 110, 40, 20]", 3, written: false)}}],
         "rows": [{"index": 1, "parent": 0, "title": "div#free", "hidden": false}, {"index": 2, "parent": 0, "title": "div#list", "hidden": false},
                  {"index": 3, "parent": 2, "title": "div#a  «Раз»", "hidden": false}, {"index": 4, "parent": 2, "title": "div#b", "hidden": true}],
         "snippets": [["div", "Пустышка"], ["button", "Кнопка"]]}
        """).RootElement);

    private static (PageField Field, UiDocument Page, List<string> Said) Field()
    {
        var field = new PageField();
        var page = new UiDocument(HtmlReader.Read($"<style>{EditorStyle.Css}</style>", _ => null), new Ruler());
        field.style.width = Size.X;
        field.style.height = Size.Y;
        VisualElement.Of(page.Root).Add(field);
        page.Draw(Size);
        List<string> said = [];
        field.Picked += index =>
        {
            said.Add($"pick {index}");
            field.Show(State(index));               // выделение сразу «приходит от редактора»
        };
        field.Put += (box, _) => said.Add($"put {box.x},{box.y},{box.width},{box.height}");
        field.Resized += (box, handle) => said.Add(FormattableString.Invariant($"resize {box.x},{box.y},{box.width},{box.height} by {handle.X},{handle.Y}"));
        field.MovedTo += (target, where) => said.Add($"move {where} {target}");
        field.RemoveWanted += () => said.Add("remove");
        field.DuplicateWanted += () => said.Add("duplicate");
        field.TextWanted += () => said.Add("text");
        field.Show(State());
        page.Draw(Size);
        return (field, page, said);
    }

    private static void Drag(PageField field, UiDocument page, Vector2 from, Vector2 to)
    {
        var corner = new Vector2(field.layout.x, field.layout.y);
        var a = corner + field.View.ToScreen(from);
        var b = corner + field.View.ToScreen(to);
        page.Mouse(a, false);
        page.Mouse(a, true);
        page.Mouse((a + b) / 2, true);
        page.Mouse(b, true);
        page.Mouse(b, false);
        page.Draw(Size);
    }

    [Fact]
    public void StateIsRead()
    {
        var state = State(3);
        Assert.Equal("Pages/m.html", state.File);
        Assert.Equal(new Vector2(800, 600), state.Screen);
        Assert.Equal(new PageElement(new Rect(100, 50, 200, 100), 0, false, true, true, false, false), state.Elements[1]);
        Assert.Equal(state.Elements[3], state.Chosen);
        Assert.Equal(["1", "2", "3", "4"], state.Rows.Select(r => r.Id));
        Assert.Equal("2", state.Rows[2].Parent);                // пункт лежит в списке
        Assert.Equal("", state.Rows[0].Parent);                 // у верхних родитель — сама страница
        Assert.False(state.Rows[3].Working);                    // спрятанный элемент — бледной строкой
        Assert.Equal(("button", "Кнопка"), state.Snippets[1]);
        Assert.Null(State().Chosen);
    }

    [Fact]
    public void SceneFindsWhatIsUnderThePointAndWhereItDrops()
    {
        var scene = new PageScene();
        scene.Show(State(3));
        Assert.Equal(1, scene.At(new Vector2(150, 80)));
        Assert.Equal(3, scene.At(new Vector2(420, 115)));       // кусочек текста, созданный движком, — это его пункт
        Assert.Equal(5, scene.At(new Vector2(500, 200)));
        Assert.Equal(-1, scene.At(new Vector2(50, 500)));       // мимо всего
        Assert.Equal([4, 5], scene.Siblings(3));
        var low = scene.DropAt(new Vector2(500, 215));          // у нижней половины пункта 5 — после него
        Assert.Equal(new PageDrop(new Rect(400, 219, 300, 2), 5, "below"), low);
        var high = scene.DropAt(new Vector2(500, 145));         // у верхней половины пункта 4 — перед ним
        Assert.Equal(new PageDrop(new Rect(400, 139, 300, 2), 4, "above"), high);
    }

    [Fact]
    public void FreeElementIsMovedStretchedAndNudged()
    {
        var (field, page, said) = Field();
        Assert.Equal(1, field.View.Zoom, 3);
        Drag(field, page, new Vector2(150, 80), new Vector2(210, 110));
        Assert.Equal(["pick 1", "put 160,80,200,100"], said);   // нажали — выделен, и сразу тащится; встал, где отпустили
        said.Clear();
        Drag(field, page, new Vector2(300, 150), new Vector2(340, 170));        // правая нижняя ручка
        Assert.Equal(["resize 100,50,240,120 by 1,1"], said);
        said.Clear();
        Drag(field, page, new Vector2(100, 100), new Vector2(400, 100));        // левая ручка не уходит за правый край
        Assert.Equal(["resize 296,50,4,100 by 0,0.5"], said);
        said.Clear();
        var over = new Vector2(field.layout.x, field.layout.y) + field.View.ToScreen(new Vector2(150, 80));
        page.Mouse(over, false);
        page.Key("Right");
        Assert.Equal("put 101,50,200,100", said[^1]);
        page.Modifiers(false, true, false, false);
        page.Key("Up");
        Assert.Equal("put 100,40,200,100", said[^1]);
        page.Modifiers(false, false, false, false);
        page.Key("Delete");
        Assert.Equal("remove", said[^1]);
        page.Key("Escape");                                     // у верхнего элемента родитель — сама страница: выделение снято
        Assert.Equal("pick -1", said[^1]);
    }

    [Fact]
    public void ListItemIsReorderedNotMoved()
    {
        var (field, page, said) = Field();
        Drag(field, page, new Vector2(500, 120), new Vector2(500, 215));        // пункт 3 — под пункт 5
        Assert.Equal(["pick 3", "move below 5"], said);
        said.Clear();
        Drag(field, page, new Vector2(500, 120), new Vector2(500, 121));        // почти не сдвинули — это щелчок
        Assert.Empty(said);
        Drag(field, page, new Vector2(500, 120), new Vector2(500, 120));        // второй щелчок подряд — двойной: править надпись
        Assert.Equal(["text"], said);
        said.Clear();
        Drag(field, page, new Vector2(500, 120), new Vector2(500, 215));        // а перетаскивание сразу после щелчка — не двойной щелчок
        Assert.Equal(["move below 5"], said);
        said.Clear();
        page.Key("Right");                                      // стрелки двигают только свободный элемент
        Assert.Empty(said);
        page.Key("Escape");                                     // Esc — родитель: сам список
        Assert.Equal(["pick 2"], said);
    }
}
