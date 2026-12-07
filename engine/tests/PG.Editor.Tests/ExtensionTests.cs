using System.Numerics;
using System.Text.Json;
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
    private int count;

    public override void CreateGUI()
    {
        Built++;
        var label = new Label("Нажато: 0") { name = "count" };
        var row = new Row();
        var more = new Button(() => label.text = $"Нажато: {++count}") { text = "Ещё" };
        var speed = new Slider("Скорость", 0, 10) { value = 1 };
        speed.RegisterValueChangedCallback(e => label.text = $"{e.previousValue} → {e.newValue}");
        var crash = new Button { text = "Упасть" };
        crash.clicked += () => throw new InvalidOperationException("бум");
        var grow = new Button(() => rootVisualElement.Add(new HelpBox("новое"))) { text = "Добавить" };
        row.Add(more);
        row.Add(crash);
        foreach (var element in new VisualElement[] { label, row, speed, grow }) rootVisualElement.Add(element);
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
    public override VisualElement CreateInspectorGUI()
    {
        var speed = new FloatField("Быстро");
        speed.BindProperty(target, "Chaser", "Speed");
        return speed;
    }
}

public sealed class ExtensionTests
{
    /// <summary>Редактор на бумажке: его сообщения и ответы записаны заранее.</summary>
    private static List<JsonElement> Talk(params object[] messages)
    {
        var input = new StringReader(string.Join('\n', messages.Select(m => JsonSerializer.Serialize(m))));
        var output = new StringWriter();
        new ExtensionHost(typeof(Tools).Assembly, new Bridge(input, output), "/project").Run();
        return output.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => JsonDocument.Parse(l).RootElement).ToList();
    }

    private static IEnumerable<JsonElement> Of(List<JsonElement> all, string type) => all.Where(m => m.GetProperty("type").GetString() == type);

    private static IEnumerable<JsonElement> Flat(JsonElement e) => e.GetProperty("children").EnumerateArray().SelectMany(Flat).Prepend(e);

    private static List<string> Labels(JsonElement tree) =>
        Flat(tree.GetProperty("root")).Where(e => e.TryGetProperty("label", out _)).Select(e => e.GetProperty("label").GetString()!).ToList();

    private const string View = "window:PG.Editor.Tests.Counter";

    /// <summary>Открыть окно в живом разговоре и нажимать на элементы по их надписи.</summary>
    private static List<JsonElement> Press(params (string Label, object Value)[] presses)
    {
        var talk = new Conversation();
        talk.Say(new { type = "menu", path = "Мои/Окно" });
        foreach (var (label, value) in presses) talk.Say(new { type = "event", view = View, element = talk.IdOf(label), value });
        return talk.All;
    }

    private sealed class Conversation
    {
        public readonly List<JsonElement> All = [];
        private readonly Queue<string> input = new();
        private readonly ExtensionHost host;
        private JsonElement tree;

        public Conversation() => host = new ExtensionHost(typeof(Tools).Assembly, new Bridge(new Reader(input), new Writer(this)), "/project");

        public void Say(object message)
        {
            input.Enqueue(JsonSerializer.Serialize(message));
            host.Run();
        }

        public int IdOf(string label) => Flat(tree.GetProperty("root")).First(e => e.TryGetProperty("label", out var l) && l.GetString() == label).GetProperty("id").GetInt32();

        private void Heard(string line)
        {
            var message = JsonDocument.Parse(line).RootElement;
            All.Add(message);
            if (message.GetProperty("type").GetString() == "tree") tree = message;
        }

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
    public void WindowIsBuiltOnceAndLivesByEvents()
    {
        int built = Counter.Built;
        var all = Press(("Ещё", true), ("Ещё", true), ("Скорость", 7.5), ("Скорость", 99));
        Assert.Equal(built + 1, Counter.Built);
        Assert.Equal(["Нажато: 0", "Нажато: 1", "Нажато: 2", "1 → 7.5", "7.5 → 10"], Of(all, "tree").Select(t => Labels(t)[0].Replace(',', '.')));
    }

    [Fact]
    public void NothingChangedNothingSent()
    {
        var all = Press(("Ещё", true));
        Assert.Equal(2, Of(all, "tree").Count());
        Assert.Equal(3, Press(("Добавить", true), ("Добавить", true)).Count(m => m.GetProperty("type").GetString() == "tree"));
        Assert.DoesNotContain(Of(Talk(new { type = "selection" }, new { type = "changed" }), "tree"), _ => true);
    }

    [Fact]
    public void CrashAndNonsenseKeepWindowAlive()
    {
        var all = Press(("Упасть", true), ("Скорость", "чепуха"), ("Ещё", true));
        Assert.Contains(Of(all, "error"), e => e.GetProperty("text").GetString()!.Contains("бум"));
        Assert.Equal("Нажато: 1", Labels(Of(all, "tree").Last())[0]);
        Talk(new { type = "event", view = "нет", element = 1, value = 1 });
    }

    [Fact]
    public void BrokenWindowExplainsItself()
    {
        var all = Talk(new { type = "menu", path = "Мои/Сломанное" });
        Assert.Equal(["начало", "не построилось"], Labels(Of(all, "tree").Single()));
        Assert.Single(Of(all, "show"));
    }

    [Fact]
    public void SelectionEventAndClosing()
    {
        int before = Counter.Destroyed;
        var all = Talk(new { type = "menu", path = "Мои/Окно" }, new { type = "selection" }, new { type = "menu", path = "Мои/Закрыть" }, new { type = "menu", path = "Мои/Окно" }, new { type = "close", view = View });
        Assert.Contains(Of(all, "tree"), t => Labels(t)[0] == "выделили");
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
            new { type = "changed" }, new { type = "reply", id = 2, ok = true, result = Hero(6) },
            new { type = "changed" }, new { type = "reply", id = 3, ok = false, error = "no entity" },
        };
        var all = Talk(talk);
        Assert.Equal([4f, 6f], Of(all, "tree").Take(2).Select(t => Flat(t.GetProperty("root")).Last().GetProperty("value").GetSingle()));
        Assert.False(Flat(Of(all, "tree").Last().GetProperty("root")).Last().GetProperty("enabled").GetBoolean());       // объект удалили — поле погасло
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
