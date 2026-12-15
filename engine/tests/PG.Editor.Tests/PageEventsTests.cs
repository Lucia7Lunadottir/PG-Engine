using PG.Editor.Inspector;
using Xunit;

namespace PG.Editor.Tests;

/// <summary>События элемента страницы HTML: строка атрибута ↔ метод и его значение. Разбор — тот же, что в игре (PlayUi.Call).</summary>
public sealed class PageEventsTests
{
    [Theory]
    [InlineData("Menu.Play", "Menu.Play", "")]
    [InlineData("Menu.Buy(5)", "Menu.Buy", "5")]
    [InlineData(" Menu.Name('Пони') ; ", "Menu.Name", "Пони")]
    [InlineData("Settings.Music(true);", "Settings.Music", "true")]
    [InlineData("Close;", "Close", "")]
    [InlineData("", "", "")]
    public void CallIsParsedLikeTheGameDoes(string text, string method, string argument)
    {
        Assert.Equal(new PageCall(method, argument), PageCall.Parse(text));
    }

    [Theory]
    [InlineData("Menu.Play", "", "", "Menu.Play")]              // методу ничего не нужно — скобок нет
    [InlineData("Menu.Buy", "5", "int", "Menu.Buy(5)")]
    [InlineData("Menu.Volume", "0.5", "float", "Menu.Volume(0.5)")]
    [InlineData("Menu.Music", "true", "bool", "Menu.Music(true)")]
    [InlineData("Menu.Name", "Пони", "str", "Menu.Name('Пони')")]   // текст — в кавычках
    [InlineData("", "5", "int", "")]                            // «Ничего» — атрибут пустой
    public void CallIsWrittenForItsKind(string method, string argument, string kind, string text)
    {
        Assert.Equal(text, new PageCall(method, argument).ToText(kind));
        if (text.Length > 0) Assert.Equal(new PageCall(method, argument), PageCall.Parse(text));      // и читается обратно тем же
    }

    [Theory]
    [InlineData("float", " 0,5 ", "0.5")]                       // запятая вместо точки — тоже число
    [InlineData("float", "2", "2")]
    [InlineData("int", "2.6", "3")]
    [InlineData("int", "abc", null)]                            // не число — не записывается
    [InlineData("float", "", null)]
    [InlineData("str", " Пони ", "Пони")]
    public void TypedValueBecomesWhatGoesIntoBrackets(string kind, string typed, string? plain)
    {
        Assert.Equal(plain, PageEvents.Plain(kind, typed));
    }

    [Fact]
    public void ChangeEventIsOnlyForFieldsAndLists()
    {
        Assert.True(PageEvents.Fits("onchange", "input") && PageEvents.Fits("onchange", "select"));
        Assert.False(PageEvents.Fits("onchange", "button"));
        Assert.True(PageEvents.Fits("onclick", "div") && PageEvents.Fits("onback", "div"));
    }
}
