using System.Numerics;
using PG.UIElements;
using Xunit;

namespace PG.Pages.Tests;

/// <summary>UI Toolkit в C#: те же элементы для игры и редактора, поверх страниц PG.Pages.</summary>
public sealed class UIElementsTests
{
    private sealed class Ruler : IUiMeasure
    {
        public float Advance(char letter, float size, bool bold, string font) => size / 2;

        public Vector2 Picture(string name) => name.Length > 0 ? new(40, 20) : default;
    }

    /// <summary>Пустая страница: корень, в который собирают из кода, как rootVisualElement.</summary>
    private static (UiDocument Doc, VisualElement Root) Page(string css = "")
    {
        var page = HtmlReader.Read($"<style>{css}</style>", _ => null);
        var doc = new UiDocument(page, new Ruler());
        return (doc, VisualElement.Of(doc.Root));
    }

    [Fact]
    public void BuiltInCodeIsLaidOutLikeAPage()
    {
        var (doc, root) = Page();
        var menu = new VisualElement { name = "menu" };
        menu.style.flexDirection = FlexDirection.Row;
        menu.style.width = 300;
        var play = new Button { name = "play", text = "Играть" };
        play.style.width = 100;
        play.style.height = 40;
        var quit = new Button { name = "quit", text = "Выход" };
        quit.style.flexGrow = 1;
        quit.style.height = Length.Percent(50);
        menu.Add(play);
        menu.Add(quit);
        root.Add(menu);
        menu.style.height = 80;
        doc.Draw(new(800, 600));
        Assert.Equal(new Rect(0, 0, 100, 40), play.layout);
        Assert.Equal(new Rect(100, 0, 200, 40), quit.layout);      // забрал остаток ряда, высота — половина от 80
        Assert.Same(quit, root.Q<Button>("quit"));
        Assert.Equal(2, root.Query<Button>().Count());
        Assert.Null(root.Q<Label>("play"));
    }

    [Fact]
    public void ClickAndHoverEventsAndClasses()
    {
        var (doc, root) = Page(".hot { color: red }");
        int clicks = 0, enters = 0, bubbled = 0;
        var play = new Button(() => clicks++) { text = "Играть" };
        play.style.width = 100;
        play.style.height = 40;
        play.RegisterCallback<PointerEnterEvent>(_ => enters++);
        root.RegisterCallback<ClickEvent>(e => bubbled += e.target == root ? 1 : 0);
        root.Add(play);
        play.AddToClassList("hot");
        doc.Draw(new(800, 600));
        Assert.Equal(new Vector4(1, 0, 0, 1), play.Node.Style.Color);
        doc.Mouse(new(50, 20), false);
        doc.Mouse(new(50, 20), true);
        doc.Mouse(new(50, 20), false);
        Assert.Equal(1, clicks);
        Assert.Equal(1, enters);
        Assert.Equal(1, bubbled);                                  // щелчок всплыл к корню
        play.SetEnabled(false);
        doc.Mouse(new(50, 20), true);
        doc.Mouse(new(50, 20), false);
        Assert.Equal(1, clicks);                                   // выключенная кнопка не нажимается
    }

    [Fact]
    public void FieldsTellTheirNewValues()
    {
        var (doc, root) = Page();
        var volume = new Slider("Громкость", 0, 1) { name = "volume" };
        var music = new Toggle("Музыка") { value = true };
        var language = new DropdownField("Язык", ["Русский", "English"], 0);
        root.Add(volume);
        root.Add(music);
        root.Add(language);
        float heard = -1;
        string? picked = null;
        volume.RegisterValueChangedCallback(e => heard = e.newValue);
        language.RegisterValueChangedCallback(e => picked = e.previousValue + ">" + e.newValue);
        volume.value = .25f;
        Assert.Equal(.25f, heard);
        Assert.True(music.value);
        language.index = 1;
        Assert.Equal("Русский>English", picked);
        volume.SetValueWithoutNotify(.75f);
        Assert.Equal(.25f, heard);                                 // без события
        Assert.Equal(.75f, volume.value);
        doc.Draw(new(800, 600));
        Assert.Same(volume, root.Q<Slider>("volume"));
        Assert.Equal(new[] { "Русский", "English" }, language.choices);
    }

    [Fact]
    public void PageElementsAreWrappedByTheirTags()
    {
        var page = HtmlReader.Read("<div id=menu><button id=play>Играть</button><input id=music type=checkbox checked><input id=v type=range min=0 max=10 value=3><p id=t>Привет</p></div>", _ => null);
        var root = VisualElement.Of(new UiDocument(page, new Ruler()).Root);
        Assert.Equal("Играть", root.Q<Button>("play")!.text);
        Assert.True(root.Q<Toggle>("music")!.value);
        Assert.Equal(3f, root.Q<Slider>("v")!.value);
        Assert.Equal("Привет", root.Q<Label>("t")!.text);
        Assert.Same(root.Q<Button>("play"), root.Q<Button>("play"));   // одна обёртка на узел
    }
}
