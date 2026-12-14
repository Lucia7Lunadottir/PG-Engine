using System.Diagnostics;
using System.Numerics;
using System.Text.Json;
using Xunit;
using Xunit.Abstractions;

namespace PG.Game.Tests;

// Что собирает «Логика» для OnUpdate → Turn (editor/pg_editor/core/logic/component.py) — слово в слово.
public partial struct BenchLogicTurn : IComponent
{
    private const string PgGraph = "Bench";
    private static readonly bool[] PgTrace = LogicTrace.Register(PgGraph, ["a", "b"]);
    private static readonly bool[] PgBreak = LogicTrace.Breaks(PgGraph, ["a", "b"]);

    void Update(ref Transform transform, in Time time)
    {
        if (!PgTrace[1]) PgTrace[1] = true; if (PgBreak[1]) LogicTrace.Stop(PgGraph, "b");
        if (!PgTrace[0]) PgTrace[0] = true; if (PgBreak[0]) LogicTrace.Stop(PgGraph, "a");
        transform.Rotate(new Vector3(0f, 90f, 0f) * time.Delta);
    }
}

// То же, написанное руками.
public partial struct BenchHandTurn : IComponent
{
    void Update(ref Transform transform, in Time time) => transform.Rotate(new Vector3(0f, 90f, 0f) * time.Delta);
}

[CollectionDefinition("Speed", DisableParallelization = true)]
public class SpeedCollection;

/// <summary>Её 10.12: «частые работы с Update ударят по fps». Замер: логика против кода руками, 10 000 объектов.</summary>
[Collection("Speed")]
public class LogicSpeedTests(ITestOutputHelper output)
{
    private double Frame(string component, int count = 10_000, int frames = 300)
    {
        var code = GameCode.Load(typeof(LogicSpeedTests).Assembly);
        using var world = World.Current = new World(code);
        var record = JsonDocument.Parse("{\"components\":{\"Transform\":{},\"" + component + "\":{}}}").RootElement;
        for (int i = 0; i < count; i++) world.Put($"e{i}", PG.Core.EntityRecord.Parse(record));
        for (int i = 0; i < 30; i++) world.Step(1 / 60f);          // прогрев: JIT, потоки
        var watch = Stopwatch.StartNew();
        for (int i = 0; i < frames; i++) world.Step(1 / 60f);
        return watch.Elapsed.TotalMilliseconds / frames;
    }

    [Fact]
    public void LogicIsAsFastAsHandWritten()
    {
        double empty = double.MaxValue, hand = double.MaxValue, logic = double.MaxValue;
        for (int round = 0; round < 5; round++)            // попеременно, лучший из пяти: соседние тесты и потоки шумят
        {
            empty = Math.Min(empty, Frame("Transform"));
            hand = Math.Min(hand, Frame("BenchHandTurn"));
            logic = Math.Min(logic, Frame("BenchLogicTurn"));
        }
        output.WriteLine($"10000 объектов, мс на кадр: пусто {empty:F3}, руками {hand:F3}, логика {logic:F3}");
        Assert.True(logic < hand * 1.5 + 0.2, $"логика {logic:F3} мс, руками {hand:F3} мс");
    }
}
