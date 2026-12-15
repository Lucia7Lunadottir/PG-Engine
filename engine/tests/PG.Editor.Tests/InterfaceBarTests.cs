using System.Text.Json;
using PG.Editor.UiCanvas;
using Xunit;

namespace PG.Editor.Tests;

/// <summary>Полоса «что открыто / ＋ / экран» над окнами вкладки «Интерфейс»: что показывает и что в меню «＋».</summary>
public sealed class InterfaceBarTests
{
    private const string Answer = """
        {"items": [["canvas:c1", "▭  Canvas"], ["page:Pages/m.html", "<>  Pages/m.html"]], "chosen": "page:Pages/m.html",
         "screens": [["0", "Full HD — 1920×1080"], ["1", "Steam Deck — 1280×800"]], "screen": "1",
         "new": [["canvas", "Холст (Canvas)"], ["page", "Страница HTML"]], "hint": "Что правим"}
        """;

    [Fact]
    public void ShowsWhatIsOpenScreensAndThePlusMenu()
    {
        var bar = new InterfaceBar((_, _) => { });
        bar.Show(JsonDocument.Parse(Answer).RootElement);
        Assert.Equal(["canvas:c1", "page:Pages/m.html"], bar.What.choices);
        Assert.Equal("page:Pages/m.html", bar.What.value);
        Assert.Equal("<>  Pages/m.html", bar.What.formatListItemCallback!("page:Pages/m.html"));
        Assert.Equal("Что правим", bar.What.tooltip);
        Assert.Equal("1", bar.Screens.value);
        Assert.Equal("Steam Deck — 1280×800", bar.Screens.formatListItemCallback!("1"));
        Assert.Equal(["Холст (Canvas)", "Страница HTML"], bar.NewMenu().Texts);         // «＋» — меню, а не одно действие
    }
}
