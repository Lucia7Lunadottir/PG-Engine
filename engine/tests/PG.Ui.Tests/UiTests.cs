using System.Numerics;
using Xunit;

namespace PG.Pages.Tests;

public sealed class UiTests
{
    /// <summary>Каждая буква шириной в половину размера шрифта, картинка 40 на 20.</summary>
    private sealed class Ruler : IUiMeasure
    {
        public float Advance(char letter, float size, bool bold, string font) => size / 2;

        public Vector2 Picture(string name) => name.Length > 0 ? new(40, 20) : default;
    }

    private static UiDocument Open(string html, string css = "", float w = 800, float h = 600)
    {
        var page = HtmlReader.Read($"<style>{css}</style>{html}", name => name == "a.css" ? css : null);
        var doc = new UiDocument(page, new Ruler());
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
        Assert.Equal(CssColor.Parse("#445566"), doc.Root.Find("#one")!.Style.Background);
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
    public void Colors(string text, float r, float g, float b, float a) => Assert.True((CssColor.Parse(text)!.Value - new Vector4(r, g, b, a)).Length() < .01f);

    // --- прокрутка, поля, анимация, геймпад ------------------------------------------------------------
    private static IReadOnlyList<UiDraw> See(UiDocument doc, float delta = 0) => doc.Draw(new Vector2(800, 600), delta);

    private static void Click(UiDocument doc, float x, float y)
    {
        doc.Mouse(new(x, y), false);
        doc.Mouse(new(x, y), true);
        doc.Mouse(new(x, y), false);
        See(doc);
    }

    private const string Rows = "<div id=list style='height:100px;overflow:auto'>" + "<div class=r style='height:50px;background:red'></div><div class=r style='height:50px'></div><div class=r style='height:50px'></div><button id=last style='height:50px'></button></div>";

    [Fact]
    public void WheelScrollsAndStopsAtTheEnd()
    {
        var doc = Open(Rows);
        var list = doc.Root.Find("#list")!;
        Assert.Equal(100, list.Room);
        doc.Wheel(new(50, 50), -1);
        See(doc);
        Assert.Equal(60, list.Scroll);
        Assert.Equal(90, Box(doc, "#last").Y);
        doc.Wheel(new(50, 50), -9);
        See(doc);
        Assert.Equal(100, list.Scroll);
        Assert.All(See(doc).Where(d => d.Box.Width < 20), d => Assert.InRange(d.Box.Bottom, 0, 100.1f));        // полоска внутри
        doc.Wheel(new(50, 300), 5);             // мышь не над списком
        Assert.Equal(100, list.Scroll);
    }

    [Fact]
    public void ScrollInsideColumnTakesOnlyFreePlace()
    {
        var doc = Open("<div style='height:300px;display:flex;flex-direction:column'><div style='height:100px'></div><div id=list style='flex:1;overflow:auto'><div style='height:900px'></div></div></div>");
        Assert.Equal(new UiBox(0, 100, 800, 200), Box(doc, "#list"));
        Assert.Equal(700, doc.Root.Find("#list")!.Room);
    }

    [Fact]
    public void BarIsDragged()
    {
        var doc = Open(Rows);
        doc.Mouse(new(795, 10), true);
        doc.Mouse(new(795, 35), true);
        See(doc);
        Assert.Equal(50, doc.Root.Find("#list")!.Scroll, 1);
    }

    [Fact]
    public void TextIsTyped()
    {
        var doc = Open("<input id=name placeholder=Имя maxlength=5>");
        var field = doc.Root.Find("#name")!;
        var said = new List<string>();
        field.Changed += said.Add;
        Assert.Contains(See(doc), d => d.Text == "Имя");
        doc.Type("нет");
        Assert.Equal("", field.Get("value"));   // ещё не выбрано
        Click(doc, 20, 15);
        Assert.True(doc.Typing);
        doc.Type("Лира и ещё");
        Assert.Equal("Лира ", field.Get("value"));
        doc.Key("Backspace");
        doc.Key("Home");
        doc.Key("Delete");
        doc.Type("М\n");
        Assert.Equal("Мира", field.Get("value"));
        Assert.Equal(["Лира ", "Лира", "ира", "Мира"], said);
        doc.Key("Enter");
        Assert.False(doc.Typing);
    }

    [Fact]
    public void CheckRangeAndListChange()
    {
        var doc = Open("<input id=c type=checkbox><input id=r type=range min=0 max=10 step=1 value=5 style='width:218px'><select id=s><option>Низко</option><option selected>Средне</option><option>Высоко</option></select>");
        var said = new List<string>();
        doc.Changed += (e, v) => said.Add($"{e.Id}={v}");
        var r = Box(doc, "#r");
        Click(doc, Box(doc, "#c").X + 5, Box(doc, "#c").Y + 5);
        Click(doc, r.X + 9 + 160, r.Y + 5);
        var s = Box(doc, "#s");
        Click(doc, s.Right - 10, s.Y + 10);
        Click(doc, s.X + 10, s.Y + 10);
        Assert.Equal(["c=true", "r=8", "s=Высоко", "s=Средне"], said);
        Assert.Contains(See(doc), d => d.Text.Contains("Средне"));
    }

    [Fact]
    public void GamepadMovesToNearestAndPresses()
    {
        var doc = Open("<div style='display:flex'><button id=a></button><button id=b autofocus></button></div><div><button id=c disabled></button><button id=d></button></div>", "button { width: 100px; height: 40px }");
        var pressed = new List<string>();
        doc.Clicked += e => pressed.Add(e.Id);
        doc.FocusFirst();
        Assert.Equal("b", doc.Focused!.Id);
        doc.Navigate(new(-1, 0));
        Assert.Equal("a", doc.Focused!.Id);
        doc.Navigate(new(0, 1));
        Assert.Equal("d", doc.Focused!.Id);             // выключенная кнопка пропущена
        doc.Navigate(new(0, 1));
        Assert.Equal("d", doc.Focused!.Id);
        doc.Submit();
        Assert.Contains("d", pressed);
        doc.Focused.SetStyle("display", "none");
        See(doc);
        Assert.Null(doc.Focused);
    }

    [Fact]
    public void FocusScrollsIntoView()
    {
        var doc = Open("<button id=top style='height:10px'></button>" + Rows);
        doc.FocusFirst();
        doc.Navigate(new(0, 1));
        See(doc);
        Assert.Equal("last", doc.Focused!.Id);
        Assert.True(Box(doc, "#last").Bottom <= Box(doc, "#list").Bottom + .1f);
    }

    [Fact]
    public void TransitionIsSmooth()
    {
        var doc = Open("<button id=a>x</button>", "#a { background: #000000; transition: all .2s; width: 100px; height: 40px } #a:hover { background: #ffffff }");
        float Light() => See(doc, .1f).First(d => d.Text.Length == 0).Color.X;
        Assert.Equal(0, Light());
        doc.Mouse(new(10, 10), false);
        See(doc);
        Assert.Equal(.5f, Light(), 2);
        Assert.Equal(1f, Light(), 2);
        Assert.Equal(1f, Light(), 2);
    }

    [Fact]
    public void KeyframesPlay()
    {
        var doc = Open("<div id=a></div>", "@keyframes go { from { opacity: 0; transform: translate(0, 0) } to { opacity: 1; transform: translate(100px, 0) } } #a { width: 10px; height: 10px; background: red; animation: go 1s infinite alternate }");
        See(doc);
        var d = See(doc, .5f).Single();
        Assert.Equal(50, d.Box.X, 1);
        Assert.Equal(.5f, d.Color.W, 2);
        Assert.Equal(100, See(doc, .4999f).Single().Box.X, 0);
        Assert.Equal(50, See(doc, .5f).Single().Box.X, 0);      // идёт обратно
    }

    [Fact]
    public void PseudoElementsDecorate()
    {
        var doc = Open("<div class=card>Текст</div><div class=plain></div>", ".card { width: 100px; height: 40px } .card:before { content: ''; position: absolute; inset: 5px; background: red } .card::after { content: '★' }");
        var draws = See(doc);
        Assert.Equal(new UiBox(5, 5, 90, 30), draws.Single(d => d.Text.Length == 0).Box);
        Assert.Equal(["Текст", "★"], draws.Where(d => d.Text.Length > 0).Select(d => d.Text));
        Assert.Empty(doc.Root.Find(".plain")!.Children);
    }

    [Theory]
    [InlineData("linear-gradient(90deg, red, blue)", 0, .5f, 0)]
    [InlineData("linear-gradient(90deg, red, blue)", 1, .5f, 1)]
    [InlineData("linear-gradient(red 0%, lime 50%, blue 100%)", .5f, .5f, .5f)]
    [InlineData("linear-gradient(to left, red, blue)", 0, .5f, 1)]
    [InlineData("radial-gradient(ellipse at 70% 40%, #2d4a46 0%, #14201f 45%, #07090a 100%)", .7f, .4f, 0)]
    public void GradientKnowsWhereItIs(string css, float x, float y, float part)
    {
        var g = UiGradient.Parse(css)!;
        Assert.Equal(part, g.Part(new(x, y), new(200, 100)), 3);
    }

    [Fact]
    public void GradientOfThreeColorsAndFont()
    {
        var g = UiGradient.Parse("linear-gradient(90deg, rgba(0,0,0,0), rgba(255,0,0,.7), rgba(0,0,0,0))")!;
        Assert.Equal(new Vector4(1, 0, 0, .7f), g.Color(.5f));
        var page = HtmlReader.Read("<style>@font-face { font-family: 'My'; src: url(a.ttf) } p { font-family: \"My\", serif; letter-spacing: 2px; text-transform: uppercase }</style><p id=p>абв</p>", _ => null);
        Assert.Equal("a.ttf", page.Fonts["my"]);
        var doc = new UiDocument(page, new Ruler());
        var d = See(doc).Single();
        Assert.Equal(("АБВ", "My", 2f), (d.Text, d.Font, d.Spacing));
        Assert.Equal(3 * 8 + 2 * 2, d.Box.Width);
    }

    [Fact]
    public void OneSidedBorderAndShadow()
    {
        var doc = Open("<div id=a></div>", "#a { width: 100px; height: 40px; border-left: 3px solid red; background: blue; box-shadow: 0 4px 10px rgba(0,0,0,.5) }");
        var d = See(doc);
        Assert.Equal((10f, 4f), (d[0].Soft, d[0].Box.Y));
        Assert.Equal((3f, new Vector4(1, 0, 0, 1)), (d[2].Box.Width, d[2].Color));
    }

    [Fact]
    public void MouseFindsButtonWhereTransformMovedIt()
    {
        // 18.12 её пауза: .box { left: 50%; transform: translate(-210px, 0) } — кнопки видно по центру, а мышь искала их
        // на 210 пикселей правее, и hover не работал
        var doc = Open("<div id=box><button id=b>Продолжить</button></div>",
            "#box { position: absolute; left: 300px; top: 0; width: 200px; transform: translate(-200px, 0) } #b { width: 200px; height: 40px }");
        Assert.Equal("b", doc.At(new(150, 20))!.Id);              // там, где её видно
        Assert.Null(doc.At(new(450, 20)));                        // там, где она была бы без transform
    }

    [Fact]
    public void ListOptionGivesItsValueAndShowsItsTranslatedWords()
    {
        // 18.12 шаблон настроек: <option value="2">Среднее</option> — в настройки уходит номер, игрок видит слово на своём языке
        var page = HtmlReader.Read("<select id=water><option value=0 data-key=quality.low>Низкое</option><option value=2 data-key=quality.high selected>Высокое</option></select>", _ => null);
        var list = page.Root.Find("#water")!;
        Assert.Equal("0\n2", list.Get("options"));
        Assert.Equal("2", list.Get("value"));
        Assert.Equal("Низкое\nВысокое", list.Get("labels"));
        page.TranslateLists((key, before) => key == "quality.high" ? "High" : before);
        Assert.Equal("Низкое\nHigh", list.Get("labels"));
        var plain = HtmlReader.Read("<select id=plain><option>Один</option><option>Два</option></select>", _ => null).Root.Find("#plain")!;
        Assert.Equal("Один", plain.Get("value"));                  // без value — как раньше: значение и есть текст
        Assert.Equal("Один\nДва", plain.Get("labels"));
    }

    [Fact]
    public void TabsShowTheirPanelsWithoutCode()
    {
        // 18.12 шаблон настроек: <button data-show="#sound"> в ряду tabs — вкладка без единой строчки кода
        var doc = Open("<div tabs style='display: flex'><button id=a class=selected data-show='#one' style='width:100px;height:40px'>1</button>" +
                       "<button id=b data-show='#two' style='width:100px;height:40px'>2</button></div>" +
                       "<div id=one>Графика</div><div id=two style='display: none'>Звук</div>");
        doc.Mouse(new(150, 20), false);
        doc.Mouse(new(150, 20), true);
        doc.Mouse(new(150, 20), false);
        doc.Draw(new Vector2(800, 600));
        Assert.True(doc.Root.Find("#one")!.Style.Hidden);
        Assert.False(doc.Root.Find("#two")!.Style.Hidden);
        Assert.True(doc.Root.Find("#b")!.HasClass("selected") && !doc.Root.Find("#a")!.HasClass("selected"));
        Assert.True(doc.SwitchTab(-1));                                   // бампер влево — снова первая
        doc.Draw(new Vector2(800, 600));
        Assert.False(doc.Root.Find("#one")!.Style.Hidden);
        Assert.True(doc.Root.Find("#two")!.Style.Hidden);
    }

    [Fact]
    public void GhostLetsClicksThrough()
    {
        var doc = Open("<button id=b style='width:100px;height:40px'></button><div style='position:absolute;inset:0;background:#0008;pointer-events:none'></div>");
        Assert.Equal("b", doc.At(new(10, 10))!.Id);
    }

    // --- холст -----------------------------------------------------------------------------------------
    private static UiElement Rect(UiElement parent, float w, float h, Action<UiRect>? set = null, string text = "")
    {
        var e = new UiElement("div") { Rect = new UiRect { Size = new(w, h) }, Text = text, Restyle = _ => UiStyle.Usual with { FontSize = 20, LineHeight = 1 } };
        set?.Invoke(e.Rect);
        parent.Add(e);
        return e;
    }

    private static UiDocument Canvas(Action<UiElement> fill, float w = 1920, float h = 1080, float scale = 1)
    {
        var root = new UiElement("body") { Rect = new UiRect() };
        fill(root);
        var doc = new UiDocument(new UiPage(root, []) { Scaler = _ => scale }, new Ruler());
        doc.Draw(new(w, h));
        return doc;
    }

    [Theory]
    [InlineData(.5f, .5f, .5f, .5f, 0, 0, 860, 515)]        // середина
    [InlineData(0, 1, 0, 1, 10, -20, 10, 20)]               // верхний левый угол, точка — он же
    [InlineData(1, 0, 1, 0, -10, 20, 1710, 1010)]           // нижний правый
    public void AnchorsAndPivot(float ax, float ay, float px, float py, float x, float y, float left, float top)
    {
        UiElement? e = null;
        Canvas(root => e = Rect(root, 200, 50, r => (r.AnchorMin, r.AnchorMax, r.Pivot, r.Position) = (new(ax, ay), new(ax, ay), new(px, py), new(x, y))));
        Assert.Equal(new UiBox(left, top, 200, 50), e!.Box);
    }

    [Fact]
    public void StretchedFollowsParentAndScreenScales()
    {
        UiElement? e = null;
        Canvas(root => e = Rect(root, -40, -60, r => (r.AnchorMin, r.AnchorMax) = (Vector2.Zero, Vector2.One)), 960, 540, .5f);
        Assert.Equal(new UiBox(20, 30, 1880, 1020), e!.Box);
    }

    [Fact]
    public void ColumnControlsAndExpands()
    {
        UiElement? a = null, b = null, column = null;
        Canvas(root =>
        {
            column = Rect(root, 400, 500, r => (r.AnchorMin, r.AnchorMax, r.Pivot, r.Group, r.Padding, r.Spacing, r.ControlWidth, r.ExpandWidth, r.ControlHeight) = (new(0, 1), new(0, 1), new(0, 1), UiGroup.Column, new UiEdges(10, 20, 30, 40), new(5), true, true, true));
            a = Rect(column, 1, 1, text: "абв");
            b = Rect(column, 1, 1, r => r.Flexible = new(-1, 1));
        });
        Assert.Equal(new UiBox(10, 20, 360, 20), a!.Box);
        Assert.Equal(new UiBox(10, 45, 360, 415), b!.Box);          // занял всё, что осталось
    }

    [Fact]
    public void FitterHugsContentAndGridWraps()
    {
        UiElement? grid = null, text = null;
        var cells = new List<UiElement>();
        Canvas(root =>
        {
            text = Rect(root, 5, 5, r => (r.FitWidth, r.FitHeight) = (true, true), "слово");
            grid = Rect(root, 320, 10, r => (r.AnchorMin, r.AnchorMax, r.Pivot, r.Group, r.Cell, r.Spacing, r.FitHeight) = (new(0, 1), new(0, 1), new(0, 1), UiGroup.Grid, new(100, 50), new(10), true));
            for (int i = 0; i < 4; i++) cells.Add(Rect(grid, 1, 1));
        });
        Assert.Equal((51, 20), (text!.Box.Width, text.Box.Height));
        Assert.Equal(new UiBox(0, 0, 320, 110), grid!.Box);
        Assert.Equal(new UiBox(0, 60, 100, 50), cells[3].Box);
    }

    [Fact]
    public void HiddenIsSkippedByGroupAndMouse()
    {
        UiElement? a = null, b = null;
        var doc = Canvas(root =>
        {
            var row = Rect(root, 400, 100, r => (r.AnchorMin, r.AnchorMax, r.Pivot, r.Group) = (new(0, 1), new(0, 1), new(0, 1), UiGroup.Row));
            a = Rect(row, 100, 100);
            a.Restyle = _ => UiStyle.Usual with { Hidden = true, Solid = true };
            b = Rect(row, 100, 100);
            b.Restyle = _ => UiStyle.Usual with { Solid = true };
        });
        Assert.Equal(0, b!.Box.X);
        Assert.Equal(b, doc.At(new(50, 50)));
    }

    [Fact]
    public void ElementsKnowTheirPlaceInText()
    {
        const string Html = "<html><body class=x><div id=a>Текст</div><p id=p>раз<p id=q>два</body></html>";
        var root = HtmlReader.Read(Html, _ => null).Root;
        string Whole(string who) => root.Find(who)!.Source is var s ? Html[s.Start..s.End] : "";
        Assert.Equal("<div id=a>Текст</div>", Whole("#a"));
        var a = root.Find("#a")!.Source;
        Assert.Equal("Текст", Html[a.Open..a.Close]);
        Assert.Equal("<p id=q>два", Whole("#q"));
        Assert.Equal("<div id=a>Текст</div><p id=p>раз<p id=q>два", Html[root.Source.Open..root.Source.Close]);
    }

    private const string Column = "button { display: block; width: 100px; height: 40px; margin: 4px }";

    [Fact]
    public void GamepadSelectionIsRememberedWhenTheMouseIsUsed()
    {
        // её 11.12: «запоминал Selectable для геймпада, если перейти на курсор» — как lastSelected у EventSystem
        var doc = Open("<button id=a></button><button id=b></button><button id=c></button>", Column);
        doc.FocusFirst();
        doc.Navigate(new(0, 1));
        Assert.Equal("b", doc.Focused!.Id);
        var c = Box(doc, "#c");
        doc.Mouse(new(c.X + 5, c.Y + 5), false);                   // взяли мышь
        See(doc);
        Assert.Null(doc.Focused);                                  // подсветки выбора нет
        doc.Navigate(new(0, 1));                                   // вернулись к геймпаду — выбор там же, где был
        Assert.Equal("b", doc.Focused!.Id);
        Click(doc, c.X + 5, c.Y + 5);                              // щёлкнули мышью по c
        Assert.Null(doc.Focused);
        doc.FocusFirst();
        Assert.Equal("c", doc.Focused!.Id);                        // геймпад продолжает с того, по чему щёлкнули
    }

    [Fact]
    public void ModalKeepsFocusInsideAndGivesItBack()
    {
        var doc = Open("<button id=x></button><button id=y></button><div id=dialog modal style='display:none'><button id=m1></button><button id=m2></button></div>", Column);
        doc.FocusFirst();
        doc.Navigate(new(0, 1));
        Assert.Equal("y", doc.Focused!.Id);
        doc.Root.Find("#dialog")!.SetStyle("display", "block");
        See(doc);
        Assert.Equal("m1", doc.Focused!.Id);                       // открылось окно — выбор в нём
        doc.Navigate(new(0, -1));
        Assert.Equal("m1", doc.Focused!.Id);                       // вверх, к x и y, из окна не выйти
        doc.Navigate(new(0, 1));
        Assert.Equal("m2", doc.Focused!.Id);
        doc.Root.Find("#dialog")!.SetStyle("display", "none");
        See(doc);
        Assert.Equal("y", doc.Focused!.Id);                        // закрылось — выбор вернулся
    }

    [Fact]
    public void ExplicitNeighboursBackAndTabs()
    {
        var doc = Open("<div onback='Close'><button id=a nav-down='c'></button><button id=b></button><button id=c></button></div>"
                       + "<div tabs style='display:flex'><button id=t1></button><button id=t2 class=selected></button><button id=t3></button></div>", Column);
        var back = new List<string>();
        var clicked = new List<string>();
        doc.BackPressed += e => back.Add(e.Get("onback"));
        doc.Clicked += e => clicked.Add(e.Id);
        doc.FocusFirst();
        doc.Navigate(new(0, 1));
        Assert.Equal("c", doc.Focused!.Id);                        // nav-down="c": мимо b
        Assert.True(doc.Back());
        Assert.Equal(["Close"], back);
        Assert.True(doc.SwitchTab(1));
        Assert.Contains("t3", clicked);                            // от выбранной вкладки (selected) — вправо
        Assert.True(doc.SwitchTab(-1) && clicked.Contains("t2"));                 // текущая теперь t3 — влево к t2
        Assert.False(Open("<button id=z></button>").Back());       // «Назад» некому принять — пусть услышит игра
    }

    [Fact]
    public void ClickedTabBecomesTheCurrentOne()
    {
        // её 19.12: «E/Q не показывают, какая панель открыта» — текущая вкладка помечена (class selected), кнопка холста рисуется выбранной
        var doc = Open("<div tabs style='display:flex'><button id=t1 class=selected></button><button id=t2></button><button id=t3></button></div>"
                       + "<button id=other></button>", Column);
        UiElement Tab(string id) => doc.Root.Everyone().First(e => e.Id == id);
        var clicked = new List<string>();
        doc.Clicked += e => clicked.Add(e.Id);
        doc.Press(Tab("t3"));                                                     // мышью
        Assert.Equal([false, false, true], new[] { "t1", "t2", "t3" }.Select(id => Tab(id).HasClass("selected")));
        Assert.True(doc.SwitchTab(1));                                            // E — от неё, по кругу к первой
        Assert.Equal("t1", clicked.Last(id => id.Length > 0));
        Assert.True(Tab("t1").HasClass("selected") && !Tab("t3").HasClass("selected"));
        doc.Press(Tab("other"));                                                  // кнопка не из ряда — текущая вкладка та же
        Assert.True(Tab("t1").HasClass("selected"));
    }

    [Fact]
    public void TabListSkipsOtherButtonsOfThePanel()
    {
        // её холст настроек: вкладки лежат на панели вместе с «Назад», порядок в списке — не порядок детей
        var doc = Open("<div tabs tab-list='e3 e1'><button id=back data-entity=e0></button><button id=t1 data-entity=e1 class=selected></button>"
                       + "<button id=other data-entity=e2></button><button id=t3 data-entity=e3></button></div>");
        var clicked = new List<string>();
        doc.Clicked += e => clicked.Add(e.Id);
        Assert.True(doc.SwitchTab(1));
        Assert.True(doc.SwitchTab(1));
        Assert.Equal(["t3", "t1"], clicked.Where(id => id.Length > 0));          // по кругу из двух — «Назад» и other не листаются
        Assert.Equal(("", "Next"), Open("<div tabs tab-next=Next><button></button></div>").TabActions());
    }

    [Fact]
    public void RotateNeighboursByEntityHighlightOnceAndTabMark()
    {
        var doc = Open("<button id=a data-entity=e1 nav-down='@e3'>a<span id=inner>x</span></button><button id=b data-entity=e2></button><button id=c data-entity=e3></button>"
                       + "<div tabs style='display:flex'><button id=t1 class=selected></button><button id=t2></button></div>"
                       + "<div id=spin style='width:20px;height:20px;background:#ff0000;transform: rotate(.25turn)'></div>", Column);
        Assert.Contains(See(doc), d => d.Turn is not null);                         // rotate(.25turn) — повёрнут
        var lit = new List<string>();
        doc.Highlighted += e => lit.Add(e.Id);
        doc.FocusFirst();
        doc.Navigate(new(0, 1));
        Assert.Equal("c", doc.Focused!.Id);                                         // nav-down='@e3' — по data-entity
        var a = Box(doc, "#a");
        doc.Mouse(new(a.X + 2, a.Y + 2), false);
        See(doc);
        var inner = Box(doc, "#inner");
        doc.Mouse(new(inner.X + 1, inner.Y + 1), false);                          // на надпись внутри той же кнопки
        See(doc);
        Assert.Equal(["c", "a"], lit);                                               // подсветка a — один раз
        doc.SwitchTab(1);
        Assert.True(doc.Root.Find("#t2")!.HasClass("selected") && !doc.Root.Find("#t1")!.HasClass("selected"));
    }
}
