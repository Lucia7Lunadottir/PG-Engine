using System.Numerics;
using System.Text.Json;
using Xunit;

namespace PG.Game.Tests;

public struct TestInput : IGameInput<TestInput>
{
    public Vector2 Move;
    public Button Jump;

    public static TestInput Read(InputActions a) => new() { Move = a.Vector("Move"), Jump = a.Button("Jump") };
}

public struct Jumper : IComponent { public int Jumps; public float X; }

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
}
