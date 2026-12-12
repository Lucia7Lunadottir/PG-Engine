using System.Numerics;
using System.Text.Json;
using Xunit;

namespace PG.Game.Tests;

public struct TestInput : IGameInput<TestInput>
{
    public Vector2 Move;
    public ButtonControl Jump;

    public static TestInput Read(InputActions a) => new() { Move = a.Vector("Move"), Jump = a.Button("Jump") };
}

public struct Jumper : IComponent { public int Jumps; public float X; }

/// <summary>Кнопки как события (её 12.12): методы зовёт движок сам, без Update.</summary>
public partial struct ButtonEvents : IComponent
{
    public int Performed, Started, Canceled;

    void OnJump() => Performed++;

    void OnJumpStarted(ObjectLink self) { if (self.Exists) Started++; }

    void OnJumpCanceled() => Canceled++;
}

public static class InputSystems
{
    [System]
    public static void Run(ref Jumper jumper, in TestInput input)
    {
        if (input.Jump.Pressed) jumper.Jumps++;
        jumper.X = input.Move.X;
    }
}

public class InputTests
{
    private const string Json = """
        [{"name":"Move","bindings":[{"kind":"keys","up":"Key/W","down":"Key/S","left":"Key/A","right":"Key/D"},{"kind":"control","path":"Pad/LeftStick","deadzone":0.2}]},
         {"name":"Jump","bindings":[{"kind":"control","path":"Key/Space"},{"kind":"control","path":"Pad/South"},{"kind":"control","path":"Pad/RightTrigger"}]},
         {"name":"Look","bindings":[{"kind":"control","path":"Mouse/Delta","scale":0.1,"invertY":true}]}]
        """;

    private static InputActions Actions(string json = Json)
    {
        var actions = new InputActions();
        actions.Load(JsonDocument.Parse(json).RootElement);
        return actions;
    }

    [Fact]
    public void ButtonEdgesLastOneFrame()
    {
        var a = Actions();
        a.Update(.1f);
        Assert.False(a.Button("Jump").Held);
        a.Now.Set("Key/Space", 1f);
        a.Update(.1f);
        Assert.True(a.Button("Jump") is { Held: true, Pressed: true, Released: false });
        a.Update(.1f);
        Assert.True(a.Button("Jump") is { Held: true, Pressed: false, Time: > .09f });
        a.Now.Clear("Key/");
        a.Update(.1f);
        Assert.True(a.Button("Jump") is { Held: false, Released: true });
        a.Update(.1f);
        Assert.False(a.Button("Jump").Released);
    }

    [Fact]
    public void KeysMakeStickAndDiagonalIsNotFaster()
    {
        var a = Actions();
        a.Now.Set("Key/W", 1f);
        a.Now.Set("Key/D", 1f);
        a.Update(.1f);
        Assert.Equal(1f, a.Vector("Move").Length(), 4);
        Assert.True(a.Vector("Move") is { X: > .7f, Y: > .7f });
        a.Now.Set("Key/A", 1f);             // обе стороны сразу гасят друг друга
        a.Update(.1f);
        Assert.Equal(new Vector2(0, 1), a.Vector("Move"));
    }

    [Theory]
    [InlineData(.1f, 0f)]
    [InlineData(.2f, 0f)]
    [InlineData(.6f, .5f)]
    [InlineData(1f, 1f)]
    public void DeadZoneStartsSmoothly(float push, float expected)
    {
        var a = Actions();
        a.Now.Set("Pad/LeftStick", new Vector2(0, push));
        a.Update(.1f);
        Assert.Equal(expected, a.Vector("Move").Y, 3);
    }

    [Fact]
    public void MouseHasNoDeadZoneAndCanInvert()
    {
        var a = Actions();
        a.Now.Set("Mouse/Delta", new Vector2(1, 2));
        a.Update(.1f);
        Assert.Equal(new Vector2(.1f, -.2f), a.Vector("Look"));
    }

    [Fact]
    public void RebindingOnTheFly()
    {
        var a = Actions();
        a.Load(JsonDocument.Parse("""[{"name":"Jump","bindings":[{"kind":"control","path":"Key/J"}]}]""").RootElement);
        a.Now.Set("Key/Space", 1f);
        a.Update(.1f);
        Assert.False(a.Button("Jump").Held);
        a.Now.Set("Key/J", 1f);
        a.Update(.1f);
        Assert.True(a.Button("Jump").Pressed);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("""[1,null,{"name":"Jump"},{"name":"X","bindings":[7,{},{"kind":"?"},{"kind":"control"}]}]""")]
    public void BadDataIsIgnored(string json)
    {
        var a = Actions(json);
        a.Update(.1f);
        Assert.Equal(Vector2.Zero, a.Vector("Jump"));
        Assert.False(a.Button("X").Held);
    }

    [Fact]
    public void SystemGetsInput()
    {
        var code = GameCode.Load(typeof(InputTests).Assembly);
        using var world = new World(code);
        world.Input.Load(JsonDocument.Parse(Json).RootElement);
        world.Put("a", PG.Core.EntityRecord.Parse(JsonDocument.Parse("""{"components":{"Transform":{},"Jumper":{}}}""").RootElement));
        world.Input.Now.Set("Key/Space", 1f);
        world.Input.Now.Set("Key/D", 1f);
        for (int i = 0; i < 5; i++) world.Step(.1f);
        var jumper = world.Find("a")!.Value.GetComponent<Jumper>();
        Assert.Equal(1, jumper.Jumps);      // держали пять кадров, а прыжок один
        Assert.Equal(1f, jumper.X);
    }

    [Theory]
    [InlineData("01110", 0, 1, 1)]                  // не додержали: начался и сорвался
    [InlineData("01111111100", 1, 1, 1)]            // додержали: сработал один раз, отпустили — конец жеста
    public void ButtonMethodsAreCalledLikeEvents(string pattern, int performed, int started, int canceled)
    {
        var code = GameCode.Load(typeof(InputTests).Assembly);
        using var world = World.Current = new World(code);
        world.Input.Load(JsonDocument.Parse("""[{"name":"Jump","interaction":"Hold","time":0.25,"bindings":[{"kind":"control","path":"Key/Space"}]}]""").RootElement);
        world.Put("a", PG.Core.EntityRecord.Parse(JsonDocument.Parse("""{"components":{"Transform":{},"ButtonEvents":{}}}""").RootElement));
        foreach (var c in pattern)
        {
            world.Input.Now.Set("Key/Space", c == '1' ? 1f : 0f);
            world.Step(.1f);
        }
        var got = world.Find("a")!.Value.GetComponent<ButtonEvents>();
        Assert.Equal((performed, started, canceled), (got.Performed, got.Started, got.Canceled));
        World.Current = null;
    }

    private static string Frames(InputActions a, string action, string pattern)
    {
        var log = "";
        foreach (var c in pattern)
        {
            a.Now.Set("Key/E", c == '1' ? 1f : 0f);
            a.Update(.1f);
            var b = a.Button(action);
            log += b.Performed ? 'P' : b.Canceled ? 'C' : b.Started ? 'S' : '.';
        }
        return log;
    }

    [Theory]
    [InlineData("Press", "0111100", ".P...C.")]
    [InlineData("Hold", "01110", ".S..C")]                   // не додержали
    [InlineData("Hold", "01111111100", ".S..P....C.")]
    [InlineData("Tap", "0110000", ".S.P...")]
    [InlineData("Tap", "01111100", ".S....C.")]
    [InlineData("MultiTap", "0101000000", ".S.P......")]
    [InlineData("MultiTap", "0100000100000", ".S..C..S..C..")]
    public void Gestures(string interaction, string pattern, string expected)
    {
        float time = interaction == "Tap" ? .25f : interaction == "Hold" ? .25f : .25f;
        var a = Actions($$"""[{"name":"Use","interaction":"{{interaction}}","time":{{time.ToString(System.Globalization.CultureInfo.InvariantCulture)}},"bindings":[{"kind":"control","path":"Key/E"}]}]""");
        Assert.Equal(expected, Frames(a, "Use", pattern));
    }

    [Fact]
    public void ModifierIsRequired()
    {
        var a = Actions("""[{"name":"Save","bindings":[{"kind":"control","path":"Key/E","with":"Key/Shift"}]}]""");
        Assert.Equal("..", Frames(a, "Save", "01"));
        a.Now.Set("Key/Shift", 1f);
        Assert.Equal("P", Frames(a, "Save", "1"));
    }

    /// <summary>Её снимки 10.12: «с двумя модификаторами» и обработка Clamp, Normalize, мёртвая зона у мыши.</summary>
    [Fact]
    public void TwoModifiersAndProcessors()
    {
        var a = Actions("""[{"name":"Save","bindings":[{"kind":"control","path":"Key/E","with":"Key/Control","with2":"Key/Shift","composite":"mod2"}]}]""");
        a.Now.Set("Key/Control", 1f);
        Assert.Equal("..", Frames(a, "Save", "01"));                // одного мало
        a.Now.Set("Key/Shift", 1f);
        Assert.Equal("P", Frames(a, "Save", "1"));
        var b = Actions("""[{"name":"Look","bindings":[{"kind":"control","path":"Mouse/Delta","scale":3,"clampMin":-1,"clampMax":2,"deadzone":0.5}]},{"name":"Move","bindings":[{"kind":"control","path":"Pad/LeftStick","deadzone":0,"normalize":true}]}]""");
        b.Now.Set("Mouse/Delta", new Vector2(.2f, 0));               // в мёртвой зоне, которую поставили сами
        b.Now.Set("Pad/LeftStick", new Vector2(.3f, .4f));
        b.Update(.016f);
        Assert.Equal(Vector2.Zero, b.Vector("Look"));
        Assert.Equal(1f, b.Vector("Move").Length(), 3);
        b.Now.Set("Mouse/Delta", new Vector2(1, -1));
        b.Update(.016f);
        Assert.Equal(new Vector2(2, -1), b.Vector("Look"));          // ×3 и в пределах от −1 до 2
    }

    /// <summary>«Настройки проекта» → «Управление: настройки»: общая мёртвая зона стиков и порог нажатия.</summary>
    [Fact]
    public void ProjectDefaultsApply()
    {
        try
        {
            InputDefaults.Now = InputDefaults.Read(new PG.Core.ComponentReader(JsonDocument.Parse("""{"DefaultDeadzone":0.5,"PressPoint":0.9}""").RootElement));
            var a = Actions("""[{"name":"Move","bindings":[{"kind":"control","path":"Pad/LeftStick"}]},{"name":"Fire","bindings":[{"kind":"control","path":"Pad/RightTrigger"}]}]""");
            a.Now.Set("Pad/LeftStick", new Vector2(.4f, 0));
            a.Now.Set("Pad/RightTrigger", .8f);
            a.Update(.016f);
            Assert.Equal(Vector2.Zero, a.Vector("Move"));             // 0.4 — внутри зоны 0.5
            Assert.False(a.Button("Fire").Held);                       // 0.8 — ещё не нажато при пороге 0.9
            InputDefaults.Now = new();
            a.Update(.016f);
            Assert.True(a.Vector("Move").X > 0 && a.Button("Fire").Held);
        }
        finally
        {
            InputDefaults.Now = new();
        }
    }

    /// <summary>Как в документации Input System: обработка списком по порядку, параметры составных, все жесты (её просьба 10.12).</summary>
    [Fact]
    public void ProcessorsCompositesAndInteractionsLikeTheDocs()
    {
        var a = Actions("""[{"name":"Look","processors":[{"name":"ScaleVector2","x":2,"y":3},{"name":"InvertVector2","invertX":false,"invertY":true}],"bindings":[{"kind":"control","path":"Mouse/Delta","processors":[{"name":"Scale","factor":10},{"name":"Clamp","min":-1,"max":4}]}]},{"name":"Turn","bindings":[{"kind":"keys","left":"Key/A","right":"Key/D","minValue":-2,"maxValue":3,"whichSideWins":"Positive"}]},{"name":"Move","bindings":[{"kind":"keys","up":"Key/W","down":"Key/S","left":"Key/A","right":"Key/D","mode":"Digital"}]}]""");
        a.Now.Set("Mouse/Delta", new Vector2(1, 1));
        a.Now.Set("Key/A", 1f);
        a.Now.Set("Key/D", 1f);
        a.Now.Set("Key/W", 1f);
        a.Update(.016f);
        Assert.Equal(new Vector2(8, -3), a.Vector("Look"));          // ×10 → X до 4, Y остался 1 (Clamp только X) → ×(2, 3) → Y наоборот
        Assert.Equal(3f, a.Vector("Turn").X);                         // обе стороны — побеждает положительная
        Assert.Equal(new Vector2(0, 1), a.Vector("Move"));            // Digital: A и D гасят друг друга
        Assert.Equal(".S..P", Frames(Actions("""[{"name":"Slow","interactions":[{"name":"SlowTap","duration":0.25}],"bindings":[{"kind":"control","path":"Key/E"}]}]"""), "Slow", "01110"));
        Assert.Equal("...P", Frames(Actions("""[{"name":"Up","interactions":[{"name":"Press","behavior":"ReleaseOnly"}],"bindings":[{"kind":"control","path":"Key/E"}]}]"""), "Up", "0110").Replace("S", ".").Replace("C", "."));
    }

    [Fact]
    public void InitialStateCheckAndReleaseThreshold()
    {
        const string Fire = """[{"name":"Fire","initial":INITIAL,"map":"Game","bindings":[{"kind":"control","path":"Pad/RightTrigger"}]}]""";
        foreach (bool initial in (bool[])[false, true])
        {
            var a = Actions(Fire.Replace("INITIAL", initial ? "true" : "false"));
            a.Enable("Game", false);
            a.Now.Set("Pad/RightTrigger", 1f);
            a.Update(.016f);
            a.Enable("Game", true);
            a.Update(.016f);
            Assert.Equal(initial, a.Button("Fire").Held);             // кнопку держали, когда набор включили
        }
        var b = Actions(Fire.Replace("INITIAL", "true"));
        b.Now.Set("Pad/RightTrigger", .6f);
        b.Update(.016f);
        b.Now.Set("Pad/RightTrigger", .45f);                          // ниже нажатия (0.5), но выше отпускания (0.5 × 0.75)
        b.Update(.016f);
        Assert.True(b.Button("Fire").Held);
        b.Now.Set("Pad/RightTrigger", .3f);
        b.Update(.016f);
        Assert.False(b.Button("Fire").Held);
    }

    /// <summary>Её 10.12: «у Unity типов значения куда больше» — Vector3, Quaternion, Integer и обработка Vector3.</summary>
    [Fact]
    public void Vector3QuaternionAndInteger()
    {
        var a = Actions("""[{"name":"Shake","type":"Vector3","bindings":[{"kind":"control","path":"Pad/Accel","processors":[{"name":"ScaleVector3","x":2,"y":2,"z":2},{"name":"InvertVector3","invertX":false,"invertY":false,"invertZ":true}]}]},{"name":"Aim","type":"Quaternion","bindings":[{"kind":"control","path":"Pad/Attitude"}]},{"name":"Phase","type":"Integer","bindings":[{"kind":"control","path":"Touch/Phase"}]}]""");
        Assert.Equal(Quaternion.Identity, a.Rotation("Aim"));           // ничего не пришло — без поворота
        var turned = Quaternion.CreateFromAxisAngle(Vector3.UnitY, .5f);
        a.Now.Set("Pad/Accel", new Vector3(.1f, -1, .25f));
        a.Now.Set("Pad/Attitude", turned);
        a.Now.Set("Touch/Phase", 2);
        a.Update(.016f);
        Assert.Equal(new Vector3(.2f, -2, -.5f), a.Vector3("Shake"));
        Assert.Equal(turned, a.Rotation("Aim"));
        Assert.Equal(2, a.Integer("Phase"));
    }

    private const string TwoMaps = """
        [{"name":"Use","map":"Game","bindings":[{"kind":"control","path":"Key/E"}]},
         {"name":"Look","map":"Game","bindings":[{"kind":"control","path":"Mouse/Delta"}]},
         {"name":"Close","map":"Menu","bindings":[{"kind":"control","path":"Key/E"}]}]
        """;

    [Fact]
    public void MapsSwitchAndHeldKeyDoesNotLeak()
    {
        var a = Actions(TwoMaps);
        Assert.Equal(".P", Frames(a, "Use", "01"));
        a.Enable("Menu", true);
        a.Enable("Game", false);
        Assert.Equal("....", Frames(a, "Close", "1111"));       // той же клавишей открыли меню: закрыть его она не должна
        Assert.Equal(".P", Frames(a, "Close", "01"));
        Assert.Equal("..", Frames(a, "Use", "01"));
        a.Load(JsonDocument.Parse(TwoMaps).RootElement);        // правка на ходу набор не переключает
        Assert.Equal(["Menu"], a.Maps);
        a.Enable("Опечатка", true);
        Assert.Equal(["Menu"], a.Maps);
        a.Enable("Game", true);
        a.Now.Set("Mouse/Delta", new Vector2(5, 0));            // а мышь «отпускать» не нужно
        a.Update(.1f);
        Assert.Equal(5, a.Vector("Look").X);
    }

    [Fact]
    public void PlayerRebindsSavesAndResets()
    {
        var a = Actions();
        int saves = 0;
        a.Rebinds.Changed += () => saves++;
        a.Now.Set("Key/Enter", 1f);                             // ею нажали «переназначить»
        a.Rebinds.Start("Jump", false, "");
        a.Update(.1f);
        Assert.True(a.Rebinds.Waiting);
        a.Now.Set("Pad/South", 1f);                             // не то устройство
        a.Update(.1f);
        Assert.True(a.Rebinds.Waiting);
        a.Now.Clear("");
        a.Now.Set("Key/F", 1f);
        a.Update(.1f);
        Assert.False(a.Rebinds.Waiting);
        a.Update(.1f);
        Assert.False(a.Button("Jump").Pressed);                 // выбор кнопки — ещё не прыжок
        a.Now.Clear("");
        a.Update(.1f);
        a.Now.Set("Key/F", 1f);
        a.Update(.1f);
        Assert.True(a.Button("Jump").Pressed);
        Assert.Equal("F", a.Label("Jump"));

        var next = Actions();                                   // игру закрыли и открыли
        next.Rebinds.Text = a.Rebinds.Text;
        Assert.Equal("F", next.Label("Jump"));
        next.Rebinds.Reset();
        Assert.Equal("Space", next.Label("Jump"));
        Assert.Equal(1, saves);
        next.Rebinds.Start("Move", false, "up");
        next.Now.Set("Key/I", 1f);
        next.Update(.1f);
        Assert.Equal("I A S D", next.Label("Move"));
        next.Rebinds.Start("Jump", false, "");
        next.Now.Set("Key/Escape", 1f);
        next.Update(.1f);
        Assert.False(next.Rebinds.Waiting);
        Assert.Equal("Space", next.Label("Jump"));
    }

    [Theory]
    [InlineData("мусор")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("""{"Jump|Key/Space":null,"Jump|Pad/South":"Mouse/Delta"}""")]
    public void BadSavedButtonsAreIgnored(string text)
    {
        var a = Actions();
        a.Rebinds.Text = text;
        Assert.Equal("Space", a.Label("Jump"));
    }

    [Theory]
    [InlineData(DeviceKind.Xbox, "A")]
    [InlineData(DeviceKind.PlayStation, "✕")]
    [InlineData(DeviceKind.Nintendo, "B")]
    [InlineData(DeviceKind.Keyboard, "Space")]
    public void LabelFitsDevice(DeviceKind device, string expected)
    {
        var a = Actions();
        a.Now.Device = device;
        Assert.Equal(expected, a.Label("Jump"));
        Assert.Equal("", a.Label("Нет такого"));
    }

    [Fact]
    public void CodeControlsWorld()
    {
        using var world = World.Current = new World(new GameCode());
        world.Input.Load(JsonDocument.Parse(TwoMaps).RootElement);
        Controls.Use("Menu");
        Assert.True(Controls.IsEnabled("Game"));                // посреди кадра ничего не меняется
        world.Step(.1f);
        Assert.True(Controls.IsEnabled("Menu") && !Controls.IsEnabled("Game"));
        Controls.Use("Опечатка");
        Controls.Rumble(1, 0, .2f);
        world.Step(.1f);
        Assert.True(Controls.IsEnabled("Menu") && world.Input.Rumble is { Low: 1 });
        World.Current = null;
        Controls.Use("Game");
    }
}
