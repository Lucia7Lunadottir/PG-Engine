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

    private static void Click(UiDocument doc, Vector2 at)
    {
        doc.Mouse(at, false);
        doc.Mouse(at, true);
        doc.Mouse(at, false);
    }

    private static List<string> Texts(UiDocument doc) => [.. doc.Draw(new(400, 600)).Where(d => d.Text.Length > 0).Select(d => d.Text)];

    [Fact]
    public void DropdownOpensPicksAndCloses()
    {
        var (doc, root) = Page();
        var quality = new DropdownField("Качество", ["low", "mid", "high"], 0) { formatListItemCallback = v => v.ToUpperInvariant() };
        quality.style.width = 300;
        root.Add(quality);
        var other = new Button { text = "Другое" };
        other.style.height = 30;
        root.Add(other);
        string? picked = null;
        quality.RegisterValueChangedCallback(e => picked = e.newValue);
        doc.Draw(new(400, 600));
        Assert.Contains("LOW", Texts(doc));                                // в поле — подпись, а не значение
        Assert.DoesNotContain("HIGH", Texts(doc));
        var box = quality.Node.Children.Last().Box;                         // сам список — после подписи
        var at = new Vector2(box.X + box.Width - 30, box.Y + box.Height / 2);
        Click(doc, at);
        Assert.NotNull(doc.OpenList);
        var high = doc.Draw(new(400, 600)).Last(d => d.Text == "HIGH").Box;     // строки — поверх страницы
        Click(doc, new Vector2(high.X + 5, high.Y + high.Height / 2));
        Assert.Equal("high", quality.value);
        Assert.Equal("high", picked);
        Assert.Null(doc.OpenList);
        int clicks = 0;
        other.clicked += () => clicks++;
        Click(doc, at);                                                    // снова открыть
        var o = other.layout;
        Click(doc, new Vector2(o.x + 5, o.y + 5));                         // мимо: только закрыть, кнопку не нажимать
        Assert.Null(doc.OpenList);
        Assert.Equal(0, clicks);
        Click(doc, new Vector2(o.x + 5, o.y + 5));
        Assert.Equal(1, clicks);
    }

    [Fact]
    public void CheckedToggleShowsACheckMark()
    {
        var (doc, root) = Page();
        var move = new Toggle("Move");
        root.Add(move);
        Assert.DoesNotContain("✓", Texts(doc));                           // не отмечено — галочки нет
        move.value = true;
        Assert.Contains("✓", Texts(doc));
    }

    [Fact]
    public void DropdownRowsShowNamesAndIcons()
    {
        var (doc, root) = Page();
        var who = new DropdownField("To Object", ["—", "Camera  #e73", "Pony  #b35"], 0);
        who.Node.Children.Last().Set("labels", "—\nCamera\nPony");        // в списке — имя, а не значение с номером
        who.Node.Children.Last().Set("icons", "\n/icons/camera.png\n/icons/mesh.png");
        root.Add(who);
        doc.Draw(new(400, 600));
        var box = who.Node.Children.Last().Box;
        Click(doc, new Vector2(box.X + box.Width / 2, box.Y + box.Height / 2));
        var draws = doc.Draw(new(400, 600));
        Assert.Contains("Pony", Texts(doc));
        Assert.DoesNotContain("Pony  #b35", Texts(doc));
        var icons = draws.Where(d => d.Image.Length > 0).ToList();
        Assert.Equal(["/icons/camera.png", "/icons/mesh.png"], icons.Select(d => d.Image));       // у «—» значка нет
        var name = draws.First(d => d.Text == "Pony");
        Assert.True(icons[1].Box.X + icons[1].Box.Width <= name.Box.X);    // значок — слева от имени, не под ним
        doc.Key("Escape");
        who.Node.Children.Last().Set("icons", "");                         // отрицательная проверка: значков не дали — их и нет
        Click(doc, new Vector2(box.X + box.Width / 2, box.Y + box.Height / 2));
        Assert.Contains("Pony", Texts(doc));
        Assert.DoesNotContain(doc.Draw(new(400, 600)), d => d.Image.Length > 0);
    }

    [Fact]
    public void LongValueStaysInsideTheFieldAndChosenRowShowsItsIcon()
    {
        var (doc, root) = Page();
        var clip = new DropdownField("Clip", ["Animations/V3/A very long folder name/Walking v3.anim", "b"], 0);
        clip.style.width = 300;
        var list = clip.Node.Children.Last();
        list.Set("icons", "/icons/clip.png\n");
        root.Add(clip);
        var draws = doc.Draw(new(400, 600));
        var words = draws.First(d => d.Text.StartsWith("Animations/"));
        Assert.True(words.Box.X >= list.Box.X, "надпись начинается не левее поля");
        Assert.True(words.Clip.X >= list.Box.X && words.Clip.X + words.Clip.Width <= list.Box.X + list.Box.Width, "и обрезана по полю");
        var icon = draws.Single(d => d.Image.Length > 0);
        Assert.Equal("/icons/clip.png", icon.Image);                       // значок выбранного — в самом поле, слева от надписи
        Assert.True(icon.Box.X + icon.Box.Width <= words.Box.X);
        clip.value = "b";                                                  // у этой строки значка нет
        Assert.DoesNotContain(doc.Draw(new(400, 600)), d => d.Image.Length > 0);
    }

    [Fact]
    public void MultilineFieldWrapsTakesEnterAndPlacesTheCaretByClick()
    {
        var (doc, root) = Page();
        var words = new TextField { multiline = true };
        words.style.width = 120;
        root.Add(words);
        doc.Draw(new(400, 600));
        var box = words.Node.Children.Last().Box;
        Click(doc, new Vector2(box.X + 20, box.Y + 10));
        foreach (char letter in "Привет") doc.Type(letter.ToString());
        doc.Key("Enter");                                                  // Enter — новая строка, а не «закончить ввод»
        Assert.True(doc.Typing);
        foreach (char letter in "мир") doc.Type(letter.ToString());
        Assert.Equal("Привет\nмир", words.value);
        var lines = doc.Draw(new(400, 600)).Where(d => d.Text is "Привет" or "мир").OrderBy(d => d.Box.Y).ToList();
        Assert.Equal(["Привет", "мир"], lines.Select(d => d.Text));
        Assert.True(lines[1].Box.Y > lines[0].Box.Y + 10);                 // вторая строка — ниже первой
        doc.Key("Up");                                                     // вверх — на ту же букву строки выше
        doc.Type("!");
        Assert.Equal("При!вет\nмир", words.value);
        doc.Key("End");
        doc.Type("?");
        Assert.Equal("При!вет?\nмир", words.value);
        doc.Key("Down");
        doc.Key("Backspace");
        Assert.Equal("При!вет?\nми", words.value);                         // вниз: конец короткой строки
        Click(doc, new Vector2(box.X + 400, box.Y + 500));                 // щелчок мимо — ввод закончен
        Assert.False(doc.Typing);
        words.value = "one two three four five six";                       // длинная строка переносится по словам
        var wrapped = doc.Draw(new(400, 600)).Where(d => d.Text.StartsWith("one") || d.Text.Contains("six")).ToList();
        Assert.True(wrapped.Count >= 2 && wrapped.All(d => d.Box.X + d.Box.Width <= box.X + box.Width + 1));
        float second = wrapped.Max(d => d.Box.Y);
        Click(doc, new Vector2(box.X + 6, second + 4));                    // щелчок по началу нижней строки — курсор там, а не в конце
        doc.Type("#");
        Assert.DoesNotContain("six#", words.value);
        Assert.Contains("#", words.value);
        var single = new TextField();                                      // отрицательная проверка: обычное поле Enter закрывает
        root.Add(single);
        doc.Draw(new(400, 600));
        var one = single.Node.Children.Last().Box;
        Click(doc, new Vector2(one.X + 5, one.Y + 5));
        doc.Type("a");
        doc.Key("Enter");
        Assert.False(doc.Typing);
        Assert.Equal("a", single.value);
    }

    [Fact]
    public void LongDropdownSearchesScrollsAndTakesKeys()
    {
        var (doc, root) = Page();
        var files = new DropdownField("Файл", [.. Enumerable.Range(0, 40).Select(i => $"file{i:00}.png")], 0);
        root.Add(files);
        doc.Draw(new(400, 600));
        var box = files.Node.Children.Last().Box;
        Click(doc, new Vector2(box.X + box.Width / 2, box.Y + box.Height / 2));
        Assert.True(doc.Typing);                                           // буквы идут в поиск списка
        Assert.Contains("⌕  Поиск", Texts(doc));
        UiDraw Caret() => doc.Draw(new(400, 600)).Single(d => d.Text.Length == 0 && d.Box.Width == 2 && d.Box.Height > 10);
        float empty = Caret().Box.X;                                       // курсор ввода в строке поиска: сразу после лупы
        Assert.DoesNotContain("file30.png", Texts(doc));                   // за краем: 12 строк
        doc.Wheel(new Vector2(box.X + 20, box.Bottom + 60), -10);
        Assert.Contains("file30.png", Texts(doc));
        doc.Type("3");
        Assert.True(Caret().Box.X > empty);                                // напечатали — курсор уехал за букву
        Assert.Equal(["file03.png", "file13.png", "file23.png", "file30.png"], Texts(doc).Where(t => t.StartsWith("file") && t != files.value).Take(4));
        doc.Key("Down");
        doc.Key("Enter");
        Assert.Equal("file13.png", files.value);
        Assert.False(doc.Typing);
        Click(doc, new Vector2(box.X + box.Width / 2, box.Y + box.Height / 2));
        doc.Key("Escape");
        Assert.Null(doc.OpenList);
        Assert.Equal("file13.png", files.value);
        Assert.DoesNotContain(doc.Draw(new(400, 600)), d => d.Text.Length == 0 && d.Box.Width == 2 && d.Box.Height > 10);     // список закрыт — курсора нет
    }

    [Fact]
    public void HtmlSelectStillTurnsLikeOnAGamepad()
    {
        var page = HtmlReader.Read("<select id=s><option>a</option><option>b</option></select>", _ => null);
        var doc = new UiDocument(page, new Ruler());
        doc.Draw(new(400, 600));
        var s = page.Root.Everyone().First(e => e.Tag == "select");
        Click(doc, new Vector2(s.Box.X + s.Box.Width - 3, s.Box.Y + s.Box.Height / 2));
        Assert.Null(doc.OpenList);
        Assert.Equal("b", s.Get("value"));
    }

    [Fact]
    public void PointerEventsFollowTheDragOutsideTheElement()
    {
        var (doc, root) = Page();
        var pad = new VisualElement();
        pad.style.width = 100;
        pad.style.height = 50;
        pad.style.backgroundColor = "white";
        var below = new Button { text = "Ниже" };
        root.Add(pad);
        root.Add(below);
        var seen = new List<string>();
        pad.RegisterCallback<PointerDownEvent>(e => seen.Add($"down {e.localPosition.X},{e.localPosition.Y}"));
        pad.RegisterCallback<PointerMoveEvent>(e => seen.Add($"move {e.localPosition.X},{e.localPosition.Y} {e.pressed}"));
        pad.RegisterCallback<PointerUpEvent>(e => seen.Add($"up {e.localPosition.X}"));
        doc.Draw(new(400, 300));
        doc.Mouse(new Vector2(10, 20), false);
        doc.Mouse(new Vector2(10, 20), true);
        doc.Mouse(new Vector2(30, 120), true);                              // тянем за край, над другой кнопкой
        doc.Mouse(new Vector2(40, 120), false);
        doc.Mouse(new Vector2(50, 120), false);                             // отпустили: мимо — больше не наше
        Assert.Equal(["move 10,20 False", "down 10,20", "move 30,120 True", "up 40"], seen);
    }

    [Fact]
    public void SliderShowsItsNumber()
    {
        var (doc, root) = Page();
        var size = new Slider("Размер", 0, 100) { showInputField = true };
        size.style.width = 300;
        root.Add(size);
        float? told = null;
        size.RegisterValueChangedCallback(e => told = e.newValue);
        size.value = 40;
        var number = size.Q<FloatField>()!;
        Assert.Equal(40, number.value);                                  // полоска -> число
        number.value = 75;
        Assert.Equal(75, size.value);                                    // вписали число -> полоска и событие
        Assert.Equal(75, told);
        number.value = 500;
        Assert.Equal(100, size.value);                                   // за край — до края
        Assert.Equal(100, number.value);
        size.showInputField = false;
        Assert.Null(size.Q<FloatField>());
    }

    [Fact]
    public void MixedValueShowsDashUntilTyped()
    {
        var (doc, root) = Page();
        var power = new FloatField("Сила") { value = 7, showMixedValue = true };
        power.style.width = 300;
        var on = new Toggle("Вкл") { showMixedValue = true };
        root.Add(power);
        root.Add(on);
        Assert.Contains("—", Texts(doc));
        Assert.DoesNotContain("7", Texts(doc));
        var input = power.Node.Children.Last().Box;
        Click(doc, new Vector2(input.X + 5, input.Y + input.Height / 2));
        doc.Type("3");
        doc.Key("Enter");
        Assert.Equal(3, power.value);                                   // «—» стёрлось, вписали новое
        Assert.False(power.showMixedValue);
        var box = on.Node.Children.Last().Box;
        Click(doc, new Vector2(box.X + 3, box.Y + 3));
        Assert.True(on.value);                                          // галочка с чертой: щелчок ставит её
        Assert.False(on.showMixedValue);
    }

    [Fact]
    public void RightButtonWheelAndKeysReachTheElement()
    {
        // для окон вроде Timeline: меню по правой кнопке, масштаб колесом с Ctrl, Delete и буквы — элементу под мышью
        var (doc, root) = Page();
        var lane = new VisualElement { name = "lane" };
        lane.style.width = 400;
        lane.style.height = 100;
        lane.style.backgroundColor = "#202020";
        var clip = new VisualElement { name = "clip" };
        clip.style.width = 100;
        clip.style.height = 40;
        clip.style.backgroundColor = "#808080";
        lane.Add(clip);
        root.Add(lane);
        doc.Draw(new(800, 600));
        var heard = new List<string>();
        clip.RegisterCallback<ContextClickEvent>(e => heard.Add($"menu clip {e.localPosition.X} {e.button}"));
        lane.RegisterCallback<ContextClickEvent>(e => heard.Add("menu lane"));
        lane.RegisterCallback<WheelEvent>(e => heard.Add($"wheel {e.delta} ctrl={e.ctrlKey}"));
        lane.RegisterCallback<KeyDownEvent>(e => heard.Add($"key {e.key} shift={e.shiftKey}"));

        doc.Context(new(30, 20));                       // правая кнопка по клипу: ему и родителям
        Assert.Equal(["menu clip 30 1", "menu lane"], heard);
        heard.Clear();
        doc.Context(new(300, 80));                      // мимо клипа — только дорожке
        Assert.Equal(["menu lane"], heard);

        heard.Clear();
        doc.Modifiers(ctrl: true, shift: false, alt: false);
        doc.Wheel(new(30, 20), 2);                      // колесо над клипом: слушает дорожка — она его и получает
        Assert.Equal(["wheel 2 ctrl=True"], heard);

        heard.Clear();
        doc.Modifiers(false, true, false);
        doc.Mouse(new Vector2(30, 20), false);          // мышь над клипом
        doc.Key("Delete");
        doc.Type("s");
        Assert.Equal(["key Delete shift=True", "key s shift=True"], heard);

        heard.Clear();
        doc.Mouse(new Vector2(700, 500), false);        // мышь ушла с дорожки — клавиши ей не идут
        doc.Key("Delete");
        doc.Wheel(new(700, 500), 1);
        Assert.Empty(heard);
    }

    [Fact]
    public void TypingInAFieldKeepsItsKeys()
    {
        // в поле печатают: буквы и Delete идут в поле, а не элементу, который слушает клавиши
        var (doc, root) = Page();
        var panel = new VisualElement();
        panel.style.width = 300;
        panel.style.height = 60;
        var name = new TextField { value = "ab" };
        name.style.width = 200;
        name.style.height = 30;
        panel.Add(name);
        root.Add(panel);
        var heard = new List<string>();
        panel.RegisterCallback<KeyDownEvent>(e => heard.Add(e.key));
        doc.Draw(new(800, 600));
        doc.Mouse(new Vector2(50, 15), true);
        doc.Mouse(new Vector2(50, 15), false);          // щёлкнули в поле: теперь в него печатают
        doc.Type("c");
        Assert.True(doc.Typing);
        Assert.Empty(heard);
        Assert.Contains("c", name.value);
    }
}
