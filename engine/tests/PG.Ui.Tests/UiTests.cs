using System.Numerics;
using Xunit;

namespace PG.Pages.Tests;

public sealed class UiTests
{
    /// <summary>Каждая буква шириной в половину размера шрифта, картинка 40 на 20.</summary>
    private sealed class Ruler : IUiMeasure
    {
        public float Advance(char letter, float size, bool bold) => size / 2;

        public Vector2 Picture(string name) => name.Length > 0 ? new(40, 20) : default;
    }

    private static UiDocument Open(string html, string css = "", float w = 800, float h = 600)
    {
        var page = HtmlReader.Read(html, name => name == "a.css" ? css : null);
        var doc = new UiDocument(new UiPage(page.Root, [.. page.Rules, .. CssReader.Read(css)]), new Ruler());
        doc.Draw(new Vector2(w, h));
        return doc;
    }

    private static UiBox Box(UiDocument doc, string who) => doc.Root.Find(who)!.Box;

    [Fact]
    public void BlocksAreStackedAndFillTheWidth()
    {
        var doc = Open("<div id=a style='height:50px'></div><div id=b style='height:30px; margin: 10px'></div>");
        Assert.Equal(new UiBox(0, 0, 800, 50), Box(doc, "#a"));
        Assert.Equal(new UiBox(10, 60, 780, 30), Box(doc, "#b"));
    }

    [Theory]
    [InlineData("start", 0, 100)]
    [InlineData("center", 300, 400)]
    [InlineData("flex-end", 600, 700)]
    [InlineData("space-between", 0, 700)]
    [InlineData("space-evenly", 200, 500)]
    public void RowIsJustified(string how, float a, float b)
    {
        var doc = Open("<div id=row><div id=a class=x></div><div id=b class=x></div></div>", $"#row {{ display: flex; justify-content: {how} }} .x {{ width: 100px; height: 20px }}");
        Assert.Equal(a, Box(doc, "#a").X, 1);
        Assert.Equal(b, Box(doc, "#b").X, 1);
    }

    [Fact]
    public void GrowGapPercentAndPadding()
    {
        var doc = Open("<div id=row><div id=a></div><div id=b></div></div>", "#row { display: flex; gap: 20px; padding: 10px; width: 50%; height: 100px } #a { width: 80px } #b { flex: 1 }");
        Assert.Equal(new UiBox(10, 10, 80, 80), Box(doc, "#a"));
        Assert.Equal(new UiBox(110, 10, 280, 80), Box(doc, "#b"));
    }

    [Fact]
    public void AbsoluteCornersAndCentering()
    {
        var doc = Open("<div id=hp></div><div id=full></div><div id=mid></div>", "#hp { position: absolute; right: 10px; bottom: 5px; width: 100px; height: 20px } #full { position: absolute; left: 0; right: 0; top: 0; bottom: 0 } #mid { width: 200px; height: 10px; margin: 0 auto }");
        Assert.Equal(new UiBox(690, 575, 100, 20), Box(doc, "#hp"));
        Assert.Equal(new UiBox(0, 0, 800, 600), Box(doc, "#full"));
        Assert.Equal(300, Box(doc, "#mid").X, 1);
    }

    [Fact]
    public void WrapMovesToTheNextLine()
    {
        var doc = Open("<div id=row><div class=x id=a></div><div class=x id=b></div><div class=x id=c></div></div>", "#row { display: flex; flex-wrap: wrap; width: 250px; gap: 10px } .x { width: 100px; height: 30px }");
        Assert.Equal(new Vector2(0, 40), new Vector2(Box(doc, "#c").X, Box(doc, "#c").Y));
    }

    [Fact]
    public void TextWrapsByWordsAndLongWordByLetters()
    {
        var doc = Open("<p id=p style='width:100px; font-size:20px; line-height:1'>aaaa bbbb cccc</p><p id=q style='width:100px; font-size:20px'>aaaaaaaaaaaaaaaaaaaaaaaaa</p>");
        var texts = doc.Draw(new(800, 600)).Where(d => d.Text.Length > 0).Select(d => d.Text).ToList();
        Assert.Equal(["aaaa bbbb", "cccc", "aaaaaaaaaa", "aaaaaaaaaa", "aaaaa"], texts);
        Assert.Equal(40, Box(doc, "#p").Height, 1);
    }

    [Fact]
    public void CascadeByWeightOrderAndInheritance()
    {
        var doc = Open("<link href=a.css><div class='box big' id=one><p>текст</p></div>", "#one { color: red } .box { color: blue } div { color: lime } .big { background: #112233 } .box { background: #445566 }");
        var p = doc.Root.Find("p")!;
        Assert.Equal(new Vector4(1, 0, 0, 1), p.Style.Color);
        Assert.Equal(StyleMaker.ColorOf("#445566"), doc.Root.Find("#one")!.Style.Background);
        Assert.Equal(0, p.Style.Background.W);          // фон детям не достаётся
    }

    [Fact]
    public void SelectorsKnowFamilyAndVariables()
    {
        var doc = Open("<div class=a><div class=b><span id=x>1</span></div></div><span id=y>2</span>", ":root { --main: #ff0000 } .a span { color: var(--main) } .a > span { color: blue } .b > #x { font-size: 30px } span:last-child { font-weight: bold }");
        Assert.Equal(new Vector4(1, 0, 0, 1), doc.Root.Find("#x")!.Style.Color);
        Assert.Equal(30, doc.Root.Find("#x")!.Style.FontSize);
        Assert.Equal(Vector4.One, doc.Root.Find("#y")!.Style.Color);
        Assert.True(doc.Root.Find("#y")!.Style.Bold);
    }

    [Fact]
    public void ButtonIsHoveredPressedAndClicked()
    {
        var doc = Open("<button id=b style='width:100px;height:40px'>Играть</button>", "#b:hover { color: red }");
        int clicks = 0;
        doc.Root.Find("#b")!.Clicked += () => clicks++;
        doc.Mouse(new(50, 20), false);
        doc.Draw(new(800, 600));
        Assert.Equal(new Vector4(1, 0, 0, 1), doc.Root.Find("#b")!.Style.Color);
        Assert.True(doc.Busy);
        doc.Mouse(new(50, 20), true);
        Assert.Equal(0, clicks);
        doc.Mouse(new(50, 20), false);
        Assert.Equal(1, clicks);
        doc.Mouse(new(50, 20), true);
        doc.Mouse(new(500, 500), false);                // отпустили мимо: передумали
        Assert.Equal(1, clicks);
        Assert.False(doc.Busy);
        doc.Root.Find("#b")!.Set("disabled", "");
        doc.Mouse(new(50, 20), true);
        doc.Mouse(new(50, 20), false);
        Assert.Equal(1, clicks);
    }

    [Fact]
    public void EmptyWrapperLetsClicksThrough()
    {
        var doc = Open("<div style='width:100%;height:100%'><div id=panel style='width:100px;height:100px;background:#fff'></div></div>");
        doc.Mouse(new(300, 300), false);
        Assert.False(doc.Busy);
        doc.Mouse(new(50, 50), false);
        Assert.True(doc.Busy);
    }

    [Fact]
    public void ChangeFromCodeIsSeen()
    {
        var doc = Open("<div id=hp>100</div><progress id=bar value=0.5></progress>");
        var before = doc.Draw(new(800, 600)).ToList();
        Assert.Contains(before, d => d.Text == "100");
        doc.Root.Find("#hp")!.Text = "7";
        doc.Root.Find("#bar")!.Set("value", "0.25");
        var after = doc.Draw(new(800, 600)).ToList();
        Assert.Contains(after, d => d.Text == "7");
        Assert.Contains(after, d => MathF.Abs(d.Box.Width - 200) < 1);
    }

    [Theory]
    [InlineData("")]
    [InlineData("<<<>>>")]
    [InlineData("<div><p>a</div></p></x><b")]
    [InlineData("<div class= id='>&amp;&bogus;")]
    [InlineData("<style>div { color: ; } } @media x { a { b: c } } p {</style><p style=';;:;a'>x</p>")]
    [InlineData("<p style='width:abc;height:-50px;font-size:1e9px;flex:z;margin:1 2 3 4 5'>x</p>")]
    [InlineData("<style>:root{--a:var(--b);--b:var(--a)} p{color:var(--a);width:var(--a)}</style><p>x</p>")]
    public void BrokenPageIsHarmless(string html)
    {
        var doc = Open(html);
        doc.Mouse(new(5, 5), true);
        doc.Mouse(new(5, 5), false);
        Assert.All(doc.Draw(new(800, 600)), d => Assert.True(float.IsFinite(d.Box.X + d.Box.Y + d.Box.Width + d.Box.Height)));
        doc.Draw(default);
    }

    [Theory]
    [InlineData("#fff", 1, 1, 1, 1)]
    [InlineData("#ff000080", 1, 0, 0, .5f)]
    [InlineData("rgba(255, 0, 0, 0.5)", 1, 0, 0, .5f)]
    [InlineData("rgb(0 255 0)", 0, 1, 0, 1)]
    [InlineData("Lime", 0, 1, 0, 1)]
    public void Colors(string text, float r, float g, float b, float a) => Assert.True((StyleMaker.ColorOf(text)!.Value - new Vector4(r, g, b, a)).Length() < .01f);
}
