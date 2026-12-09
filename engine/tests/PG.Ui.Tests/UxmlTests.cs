using System.Numerics;
using PG.UIElements;
using Xunit;

namespace PG.Pages.Tests;

/// <summary>Её UXML и USS из Unity открываются как есть: те же элементы, что из C#.</summary>
public sealed class UxmlTests
{
    private sealed class Ruler : IUiMeasure
    {
        public float Advance(char letter, float size, bool bold, string font) => size / 2;

        public Vector2 Picture(string name) => name.Length > 0 ? new(40, 20) : default;
    }

    private const string Menu = """
        <ui:UXML xmlns:ui="UnityEngine.UIElements" xmlns:uie="UnityEditor.UIElements" editor-extension-mode="False">
            <Style src="project://database/Assets/UI/Menu.uss?fileID=7433441132597879392&amp;guid=abc&amp;type=3#Menu" />
            <ui:Template name="Row" src="project://database/Assets/UI/Row.uxml?fileID=9197481963319205126&amp;guid=def&amp;type=3#Row" />
            <ui:VisualElement name="menu" class="panel" style="flex-direction: column; width: 600px; height: 400px;">
                <ui:Button text="Играть" name="play" class="big" />
                <ui:Label text="Привет" name="title" style="-unity-font-style: bold;" />
                <ui:Toggle label="Музыка" value="true" name="music" />
                <ui:Slider label="Громкость" low-value="0" high-value="1" value="0.5" name="volume" />
                <ui:DropdownField label="Язык" choices="Русский,English" index="1" name="lang" />
                <ui:Instance template="Row" name="row" />
            </ui:VisualElement>
        </ui:UXML>
        """;

    private static string? Files(string path) => path switch
    {
        "UI/Menu.uss" => "Button { width: 200px; } .big:hover { color: red } :root { font-size: 10px; } Label { -unity-text-align: middle-center; -unity-font-definition: url(\"project://database/Assets/Fonts/Noto%20Sans.ttf?fileID=1\"); }",
        "UI/Row.uxml" => "<ui:UXML xmlns:ui=\"UnityEngine.UIElements\"><ui:Label text=\"Строка\" name=\"inner\" /></ui:UXML>",
        _ => null,
    };

    [Fact]
    public void UxmlBecomesTheSameElementsAsCode()
    {
        var lost = new List<string>();
        var page = UxmlReader.Read(Menu, Files, lost);
        var doc = new UiDocument(page, new Ruler());
        doc.Draw(new(800, 600));
        var root = VisualElement.Of(doc.Root);
        var play = root.Q<Button>("play")!;
        Assert.Equal("Играть", play.text);
        Assert.Equal(200, play.layout.width);                          // Button {} из USS -> .unity-button
        Assert.Equal(400, root.Q("menu")!.layout.height);              // атрибут style
        Assert.True(root.Q<Toggle>("music")!.value);
        Assert.Equal(.5f, root.Q<Slider>("volume")!.value);
        Assert.Equal("English", root.Q<DropdownField>("lang")!.value);
        var title = root.Q<Label>("title")!;
        Assert.True(title.Node.Style.Bold);                            // -unity-font-style
        Assert.Equal("Noto Sans", title.Node.Style.Font);              // -unity-font-definition по имени файла
        Assert.Equal("Строка", root.Q<Label>("inner")!.text);          // шаблон
        Assert.Empty(lost);
    }

    [Fact]
    public void HoverRuleFromUssWorks()
    {
        var doc = new UiDocument(UxmlReader.Read(Menu, Files), new Ruler());
        doc.Draw(new(800, 600));
        var play = VisualElement.Of(doc.Root).Q<Button>("play")!;
        doc.Mouse(new(play.layout.x + 5, play.layout.y + 5), false);
        doc.Draw(new(800, 600));
        Assert.Equal(new Vector4(1, 0, 0, 1), play.Node.Style.Color);
    }

    [Fact]
    public void BrokenUxmlIsAnEmptyPage()
    {
        var lost = new List<string>();
        var page = UxmlReader.Read("<ui:UXML><ui:Button", _ => null, lost);
        Assert.Empty(page.Root.Children);
        UxmlReader.Read("<ui:UXML xmlns:ui=\"x\"><ui:Curve /></ui:UXML>", _ => null, lost);
        Assert.Equal(["Curve"], lost);
    }
}
