using System.Numerics;
using System.Text.Json;
using PG.Pages;
using PG.UIElements;
using Xunit;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace PG.Editor.Tests;

public static class Tools
{
    public static int Runs;

    [MenuItem("Мои/Запуск", "Ctrl+Shift+R")] private static void Go() => Runs++;
    [MenuItem("Мои/Падает")] private static void Crash() => throw new InvalidOperationException("ой");
    [MenuItem("Мои/Окно")] private static void Open() => EditorWindow.GetWindow<Counter>("Счётчик");
    [MenuItem("Мои/Закрыть")] private static void Close() => EditorWindow.GetWindow<Counter>().Close();
    [MenuItem("Мои/Сломанное")] private static void Broken() => EditorWindow.GetWindow<Broken>();
    [MenuItem("Мои/Спросить")] private static void Ask() => Scene.Create("cube", "Box " + Scene.Find("Pony")!.Position.X, new(1, 2, 3)).Set("RigidBody", "Mass", 5f);
}

public sealed class Counter : EditorWindow
{
    public static int Built, Destroyed;
    public static Counter? Last;
    private int count;

    public override void CreateGUI()
    {
        Built++;
        Last = this;
        var label = new Label("Нажато: 0") { name = "count" };
        var row = new Row();
        var more = new Button(() => label.text = $"Нажато: {++count}") { text = "Ещё" };
        var speed = new Slider("Скорость", 0, 10) { value = 1 };
        speed.RegisterValueChangedCallback(e => label.text = $"{e.previousValue} → {e.newValue}");
        var crash = new Button { text = "Упасть" };
        crash.clicked += () => throw new InvalidOperationException("бум");
        var grow = new Button(() => rootVisualElement.Add(new HelpBox("новое", HelpBoxMessageType.Info))) { text = "Добавить" };
        var name = new TextField("Имя") { name = "name" };
        name.style.height = 30;
        row.Add(more);
        row.Add(crash);
        foreach (var element in new VisualElement[] { label, row, speed, grow, name }) rootVisualElement.Add(element);
    }

    public override void OnSelectionChange() => rootVisualElement.Q<Label>("count")!.text = "выделили";
    public override void OnDestroy() => Destroyed++;
}

public sealed class Broken : EditorWindow
{
    public override void CreateGUI()
    {
        rootVisualElement.Add(new Label("начало"));
        throw new InvalidOperationException("не построилось");
    }
}

[CustomEditor("Chaser")]
public sealed class ChaserEditor : ComponentEditor
{
    public static FloatField? Last;

    public override VisualElement CreateInspectorGUI()
    {
        var speed = Last = new FloatField("Быстро");
        speed.BindProperty(target, "Chaser", "Speed");
        return speed;
    }
}

public sealed class ExtensionTests
{
    /// <summary>Шрифт в тестах: каждая буква — половина размера. Рисование — только место и текст.</summary>
    private sealed class Painter : IExtensionPainter
    {
        private sealed class Ruler : IUiMeasure
        {
            public float Advance(char letter, float size, bool bold, string font) => size / 2;

            public Vector2 Picture(string name) => default;
        }

        public IUiMeasure Measure { get; } = new Ruler();

        public object Show(UiDraw d) => new { box = new[] { d.Box.X, d.Box.Y, d.Box.Width, d.Box.Height }, text = d.Text };
    }

    /// <summary>Редактор на бумажке: его сообщения и ответы записаны заранее.</summary>
    private static List<JsonElement> Talk(params object[] messages)
    {
        var input = new StringReader(string.Join('\n', messages.Select(m => JsonSerializer.Serialize(m))));
        var output = new StringWriter();
        new ExtensionHost(typeof(Tools).Assembly, new Bridge(input, output), "/project", new Painter()).Run();
        return output.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => JsonDocument.Parse(l).RootElement).ToList();
    }

    private static IEnumerable<JsonElement> Of(List<JsonElement> all, string type) => all.Where(m => m.GetProperty("type").GetString() == type);

    /// <summary>Все надписи последней присланной картинки окна.</summary>
    private static List<string> Texts(JsonElement draws) =>
        [.. draws.GetProperty("draws").EnumerateArray().Select(d => d.GetProperty("text").GetString() ?? "").Where(t => t.Length > 0)];

    private const string View = "window:PG.Editor.Tests.Counter";

    /// <summary>Окно в живом разговоре: открыть, задать размер, нажимать мышью на элементы.</summary>
    private sealed class Conversation
    {
        public readonly List<JsonElement> All = [];
        private readonly Queue<string> input = new();
        private readonly ExtensionHost host;

        public Conversation() => host = new ExtensionHost(typeof(Tools).Assembly, new Bridge(new Reader(input), new Writer(this)), "/project", new Painter());

        public static Conversation Window()
        {
            var talk = new Conversation();
            talk.Say(new { type = "menu", path = "Мои/Окно" });
            talk.Say(new { type = "size", view = View, width = 400, height = 600 });
            return talk;
        }

        public void Say(object message)
        {
            input.Enqueue(JsonSerializer.Serialize(message));
            host.Run();
        }

        /// <summary>Подвести мышь, нажать и отпустить посередине элемента.</summary>
        public void Click(VisualElement e, string view = View)
        {
            float x = e.layout.x + e.layout.width / 2, y = e.layout.y + e.layout.height / 2;
            Say(new { type = "mouse", view, x, y, held = false });
            Say(new { type = "mouse", view, x, y, held = true });
            Say(new { type = "mouse", view, x, y, held = false });
        }

        public void Click(string text) => Click(Counter.Last!.rootVisualElement.Query<Button>().First(b => b.text == text));

        public List<string> Shown => Texts(Of(All, "draws").Last());

        private void Heard(string line) => All.Add(JsonDocument.Parse(line).RootElement);

        private sealed class Reader(Queue<string> lines) : TextReader
        {
            public override string? ReadLine() => lines.TryDequeue(out var line) ? line : null;
        }

        private sealed class Writer(Conversation owner) : StringWriter
        {
            public override void WriteLine(string? value) => owner.Heard(value!);
        }
    }

    [Fact]
    public void FindsMenusAndEditors()
    {
        var hello = Talk()[0];
        Assert.Contains(hello.GetProperty("menus").EnumerateArray(), m => m.GetProperty("path").GetString() == "Мои/Запуск" && m.GetProperty("shortcut").GetString() == "Ctrl+Shift+R");
        Assert.Equal("Chaser", hello.GetProperty("editors")[0].GetString());
    }

    [Fact]
    public void MenuRunsAndCrashIsTold()
    {
        int before = Tools.Runs;
        var all = Talk(new { type = "menu", path = "Мои/Запуск" }, new { type = "menu", path = "Мои/Падает" }, new { type = "menu", path = "Нет такого" }, new { type = "menu", path = "Мои/Запуск" });
        Assert.Equal(before + 2, Tools.Runs);
        Assert.Contains("ой", Of(all, "error").Single().GetProperty("text").GetString());
        Assert.Equal(4, Of(all, "done").Count());
    }

    [Fact]
    public void WindowIsBuiltOnceAndLivesByMouse()
    {
        int built = Counter.Built;
        var talk = Conversation.Window();
        Assert.Contains("Нажато: 0", talk.Shown);                  // разложено тем же движком и прислано картинкой
        talk.Click("Ещё");
        talk.Click("Ещё");
        Assert.Equal(built + 1, Counter.Built);
        Assert.Contains("Нажато: 2", talk.Shown);
        Counter.Last!.rootVisualElement.Q<Slider>()!.value = 7.5f;   // событие поля
        talk.Say(new { type = "tick", view = View });
        Assert.Contains("1 → 7.5", talk.Shown.Select(s => s.Replace(',', '.')));
    }

    [Fact]
    public void NothingChangedNothingSent()
    {
        var talk = Conversation.Window();
        int before = Of(talk.All, "draws").Count();
        talk.Say(new { type = "tick", view = View });
        talk.Say(new { type = "tick", view = View });
        Assert.Equal(before, Of(talk.All, "draws").Count());
        talk.Click("Добавить");
        Assert.Contains("новое", talk.Shown);
        Assert.DoesNotContain(Of(Talk(new { type = "selection" }, new { type = "changed" }), "draws"), _ => true);
    }

    [Fact]
    public void CrashAndNonsenseKeepWindowAlive()
    {
        var talk = Conversation.Window();
        talk.Click("Упасть");
        talk.Say(new { type = "mouse", view = "нет такого", x = 1, y = 1, held = true });
        talk.Click("Ещё");
        Assert.Contains(Of(talk.All, "error"), e => e.GetProperty("text").GetString()!.Contains("бум"));
        Assert.Contains("Нажато: 1", talk.Shown);
    }

    [Fact]
    public void TypingGoesIntoTheField()
    {
        var talk = Conversation.Window();
        var name = Counter.Last!.rootVisualElement.Q<TextField>("name")!;
        talk.Click(name);
        talk.Say(new { type = "text", view = View, text = "Пони" });
        talk.Say(new { type = "key", view = View, key = "Backspace" });
        Assert.Equal("Лиэри", name.value);
        Assert.True(Of(talk.All, "draws").Last().GetProperty("typing").GetBoolean());
    }

    [Fact]
    public void BrokenWindowExplainsItself()
    {
        var all = Talk(new { type = "menu", path = "Мои/Сломанное" }, new { type = "size", view = "window:PG.Editor.Tests.Broken", width = 400, height = 300 });
        Assert.Equal(["начало", "не построилось"], Texts(Of(all, "draws").Single()));
        Assert.Single(Of(all, "show"));
    }

    [Fact]
    public void SelectionEventAndClosing()
    {
        int before = Counter.Destroyed;
        var all = Talk(new { type = "menu", path = "Мои/Окно" }, new { type = "size", view = View, width = 400, height = 600 }, new { type = "selection" },
            new { type = "menu", path = "Мои/Закрыть" }, new { type = "menu", path = "Мои/Окно" }, new { type = "close", view = View });
        Assert.Contains(Of(all, "draws"), t => Texts(t).Contains("выделили"));
        Assert.Equal(before + 2, Counter.Destroyed);
        Assert.Single(Of(all, "hide"));
    }

    [Fact]
    public void TreeRules()
    {
        var (a, b, c) = (new VisualElement(), new Label("x") { name = "b" }, new Toggle());
        a.Add(b);
        b.Add(c);
        Assert.Throws<ArgumentException>(() => c.Add(a));
        Assert.Same(b, a.Q<Label>("b"));
        Assert.Same(c, a.Q<Toggle>());
        a.Add(c);
        Assert.Equal((0, 2), (b.childCount, a.childCount));
        a.Clear();
        Assert.Null(c.parent);
        int told = 0;
        c.RegisterValueChangedCallback(_ => told++);
        c.value = true;
        c.value = true;
        c.SetValueWithoutNotify(false);
        Assert.Equal(1, told);
    }

    [Fact]
    public void AsksEditorAndWaitsForAnswer()
    {
        var scene = new[] { new { id = "p", name = "Pony", folder = false, components = new[] { "Transform" } } };
        var all = Talk(new { type = "menu", path = "Мои/Спросить" },
            new { type = "repaint", view = "пришло не вовремя" },
            new { type = "reply", id = 1, ok = true, result = scene },
            new { type = "reply", id = 2, ok = true, result = new { name = "Pony", components = new { Transform = new { Position = new[] { 4, 0, 0 } } } } },
            new { type = "reply", id = 3, ok = true, result = "new" },
            new { type = "reply", id = 4, ok = false, error = "нет RigidBody" });
        var calls = Of(all, "call").ToList();
        Assert.Equal(["scene", "get", "create", "set"], calls.Select(c => c.GetProperty("do").GetString()!));
        Assert.Equal("Box 4", calls[2].GetProperty("with").GetProperty("name").GetString());
        Assert.Contains("нет RigidBody", Of(all, "error").Single().GetProperty("text").GetString());
        Assert.Equal(2, Of(all, "done").Count());
    }

    [Fact]
    public void BoundFieldReadsAndWritesComponent()
    {
        object Hero(float speed) => new { name = "H", components = new { Chaser = new { Speed = speed } } };
        var talk = new[]
        {
            (object)new { type = "inspect", view = "i", component = "Chaser", target = "hero" }, new { type = "reply", id = 1, ok = true, result = Hero(4) },
            new { type = "size", view = "i", width = 300, height = 200 },
            new { type = "changed" }, new { type = "reply", id = 2, ok = true, result = Hero(6) },
            new { type = "changed" }, new { type = "reply", id = 3, ok = false, error = "no entity" },
        };
        var all = Talk(talk);
        var shown = Of(all, "draws").Select(Texts).ToList();
        Assert.Contains("4", shown[0]);
        Assert.Contains(shown, t => t.Contains("6"));
        Assert.False(ChaserEditor.Last!.enabledSelf);                // объект удалили — поле погасло
        Assert.Empty(Of(all, "error"));
    }

    [Fact]
    public void ValuesAreTranslated()
    {
        Assert.Equal(new float[] { 1, 2, 3 }, Bridge.Plain(new Vector3(1, 2, 3)));
        Assert.Equal("Friday", Bridge.Plain(DayOfWeek.Friday));
        Assert.Equal("x", Bridge.Plain(new SceneObject("x")));
        Assert.Equal("", Bridge.Plain(null));
    }
}
