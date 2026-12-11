using System.Numerics;
using System.Text.Json;
using Xunit;

namespace PG.Game.Tests;

/// <summary>Скрипт участника: считает начала и концы своих ходов, как OnTurnStart в «Логике».</summary>
public partial struct TurnCounter : IComponent
{
    public static int Starts, Ends;

    public void OnTurnStart(ObjectLink self) => Starts++;

    public void OnTurnEnd(ObjectLink self) => Ends++;
}

/// <summary>Её 11.12: «жене нужна помощь для пошаговки» — ходы и сетка.</summary>
[Collection("Speed")]
public class TurnTests
{
    private static World Make(string manager, params (string Id, string Json)[] objects)
    {
        var code = new GameCode();
        TurnComponents.AddTo(code);
        var world = World.Current = new World(GameCode.Load(typeof(TurnTests).Assembly, code));
        world.Put("manager", PG.Core.EntityRecord.Parse(JsonDocument.Parse("{\"components\":{\"Transform\":{},\"TurnManager\":" + manager + "}}").RootElement));
        foreach (var (id, json) in objects) world.Put(id, PG.Core.EntityRecord.Parse(JsonDocument.Parse(json).RootElement));
        return world;
    }

    private static string Unit(string team, float x, float initiative = 10) =>
        "{\"components\":{\"Transform\":{\"Position\":[" + x.ToString(System.Globalization.CultureInfo.InvariantCulture) + ",0,0.5]},\"TurnUnit\":{\"Team\":\"" + team
        + "\",\"Initiative\":" + initiative.ToString(System.Globalization.CultureInfo.InvariantCulture) + ",\"Actions\":1,\"Moves\":3},\"TurnCounter\":{}}}";

    [Fact]
    public void TeamsTakeTurnsAndRoundsCount()
    {
        TurnCounter.Starts = TurnCounter.Ends = 0;
        using var world = Make("""{"Teams":[{"Value":"Ponies"},{"Value":"Wolves"}]}""", ("a", Unit("Ponies", .5f)), ("b", Unit("Ponies", 1.5f)), ("w", Unit("Wolves", 5.5f)));
        world.Step(.1f);
        var (a, w) = (new ObjectLink(world.Find("a")!.Value), new ObjectLink(world.Find("w")!.Value));
        Assert.Equal(("Ponies", 1), (Turns.Team, Turns.Round));
        Assert.True(Turns.IsTurnOf(a) && !Turns.IsTurnOf(w));
        world.Step(.1f);
        Assert.Equal(2, TurnCounter.Starts);                      // OnTurnStart у обоих пони
        Assert.True(Turns.Spend(a) && !Turns.Spend(a));          // одно действие за ход
        Assert.False(Turns.Spend(w));                            // не его ход
        Assert.True(Turns.SpendMoves(a, 3) && Turns.MovesLeft(a) == 0);
        Turns.End();
        world.Step(.1f);
        world.Step(.1f);
        Assert.Equal(("Wolves", 1), (Turns.Team, Turns.Round));
        Assert.Equal(2, TurnCounter.Ends);
        Turns.End();
        world.Step(.1f);
        world.Step(.1f);
        Assert.Equal(("Ponies", 2), (Turns.Team, Turns.Round));
        Assert.Equal(1, Turns.ActionsLeft(a));                   // новый ход — очки вернулись
    }

    [Fact]
    public void InitiativeAndAutoEnd()
    {
        using var world = Make("""{"Order":"Initiative","AutoEnd":true}""", ("slow", Unit("Player", .5f, 3)), ("fast", Unit("Enemy", 1.5f, 9)));
        world.Step(.1f);
        var (slow, fast) = (new ObjectLink(world.Find("slow")!.Value), new ObjectLink(world.Find("fast")!.Value));
        Assert.True(Turns.IsTurnOf(fast) && !Turns.IsTurnOf(slow));      // у кого инициатива больше — первым
        Assert.True(Turns.Spend(fast));
        world.Step(.1f);                                                  // действий не осталось — ход сам дальше
        Assert.True(Turns.IsTurnOf(slow) && Turns.Round == 1);
        Assert.True(Turns.Spend(slow));
        world.Step(.1f);
        Assert.True(Turns.IsTurnOf(fast) && Turns.Round == 2);
    }

    [Fact]
    public void PathGoesAroundBlockersAndUnits()
    {
        using var world = Make("""{}""",
            ("grid", """{"components":{"Transform":{"Position":[0,0,0]},"GridMap":{"Width":5,"Height":5}}}"""),
            ("wall", """{"components":{"Transform":{"Position":[1.5,0,0.5]},"GridBlocker":{}}}"""),
            ("wall2", """{"components":{"Transform":{"Position":[1.5,0,1.5]},"GridBlocker":{}}}"""),
            ("hero", Unit("Player", .5f)));
        var hero = new ObjectLink(world.Find("hero")!.Value);
        Assert.Equal(new Cell(0, 0), Grid.CellOf(new Vector3(.5f, 0, .5f)));
        Assert.Equal(new Vector3(2.5f, 0, .5f), Grid.Center(new Cell(2, 0)));
        var path = Grid.Path(new Cell(0, 0), new Cell(2, 0), hero);
        Assert.Equal(6, path.Length);                                     // в обход стены из двух клеток: через ряд 2
        Assert.DoesNotContain(new Cell(1, 0), path);
        Assert.Equal(new Cell(2, 0), path[^1]);
        Assert.Empty(Grid.Path(new Cell(0, 0), new Cell(1, 0), hero));    // в стену не дойти
        Assert.Equal([new Cell(0, 1), new Cell(0, 2)], Grid.Reachable(new Cell(0, 0), 2, hero).OrderBy(c => c.Y));   // за стену за 2 шага не попасть
        Assert.Equal(6, Grid.PathTo(new Vector3(.5f, 0, .5f), new Vector3(2.5f, 0, .5f), hero).Length);
    }

    [Fact]
    public void HexCellsHaveSixNeighbours()
    {
        using var world = Make("""{}""", ("grid", """{"components":{"Transform":{},"GridMap":{"Width":9,"Height":9,"Shape":"Hex"}}}"""));
        Assert.Equal(6, Grid.Neighbors(new Cell(4, 4)).Count());
        Assert.Equal(6, Grid.Neighbors(new Cell(4, 3)).Count());
        Assert.Equal(1, Grid.Distance(new Cell(4, 4), new Cell(3, 5)));
        Assert.Equal(3, Grid.Distance(new Cell(4, 4), new Cell(7, 4)));
        Assert.Equal(new Cell(3, 5), Grid.CellOf(Grid.Center(new Cell(3, 5))));
    }

    [Fact]
    public void PointerRayFindsTheCellUnderTheCursor()
    {
        using var world = Make("""{}""", ("grid", """{"components":{"Transform":{},"GridMap":{"Width":20,"Height":20}}}"""));
        var down = Quaternion.CreateFromAxisAngle(Vector3.UnitX, -MathF.PI / 2);          // камера над полем, смотрит вниз
        world.View = new PG.Cameras.CameraPose(new Vector3(5.5f, 10, 5.5f), down, 90);
        world.ViewAspect = 1;
        world.Input.Now.Set("Mouse/Position", Vector2.Zero);
        Assert.True(Pointer.Ray(out var from, out var direction));
        Assert.True(Vector3.Distance(direction, -Vector3.UnitY) < 1e-4f);
        Assert.True(Pointer.Ground(out var place));
        Assert.True(Vector3.Distance(place, new Vector3(5.5f, 0, 5.5f)) < 1e-3f);
        world.Input.Now.Set("Mouse/Position", new Vector2(.5f, 0));                         // правее на полкадра: при 90° — на полвысоты
        Assert.Equal(new Vector3(10.5f, 0, 5.5f), Pointer.Cell);
    }

    [Fact]
    public void SwampCostsMoreAndPathGoesAroundIt()
    {
        // её 11.12: болото дороже. Прямо через болото (цена 3) — 2 + 3 = 5 шагов, в обход по ряду 1 — 4: путь идёт в обход
        using var world = Make("""{}""",
            ("grid", """{"components":{"Transform":{},"GridMap":{"Width":5,"Height":3}}}"""),
            ("swamp", """{"components":{"Transform":{"Position":[1.5,0,0.5]},"GridCost":{"Cost":3}}}"""),
            ("hero", Unit("Player", .5f)));
        var hero = new ObjectLink(world.Find("hero")!.Value);
        var path = Grid.Path(new Cell(0, 0), new Cell(2, 0), hero);
        Assert.DoesNotContain(new Cell(1, 0), path);
        Assert.Equal(4, Grid.PathCost(new Vector3(.5f, 0, .5f), new Vector3(2.5f, 0, .5f), hero));
        Assert.DoesNotContain(new Cell(1, 0), Grid.Reachable(new Cell(0, 0), 2, hero));     // в болото за 2 шага не войти
        Assert.Contains(new Cell(1, 0), Grid.Reachable(new Cell(0, 0), 3, hero));           // за 3 — можно
    }

    [Fact]
    public void WallsBlockSightLowFencesDoNot()
    {
        using var world = Make("""{}""",
            ("grid", """{"components":{"Transform":{},"GridMap":{"Width":7,"Height":3}}}"""),
            ("wall", """{"components":{"Transform":{"Position":[2.5,0,0.5]},"GridBlocker":{}}}"""),
            ("fence", """{"components":{"Transform":{"Position":[2.5,0,2.5]},"GridBlocker":{"SeeThrough":true}}}"""));
        Assert.False(Grid.CanSee(new Cell(0, 0), new Cell(5, 0)));                         // за стеной
        Assert.True(Grid.CanSee(new Cell(0, 2), new Cell(5, 2)));                          // через забор видно
        Assert.True(Grid.InRange(new Cell(0, 2), new Cell(4, 2), 4));
        Assert.False(Grid.InRange(new Cell(0, 2), new Cell(5, 2), 4));                     // далеко
        Assert.False(Grid.InRange(new Cell(0, 0), new Cell(4, 0), 6));                     // близко, но не видно
        var seen = Grid.Visible(new Cell(0, 0), 6);
        Assert.Contains(new Cell(2, 0), seen);                                              // саму стену видно
        Assert.DoesNotContain(new Cell(4, 0), seen);                                        // что за ней — нет
        Assert.Contains(new Cell(4, 2), seen);                                              // в обход стены — видно
    }

    [Fact]
    public void HexLineIsUnbrokenAndAsLongAsDistance()
    {
        using var world = Make("""{}""", ("grid", """{"components":{"Transform":{},"GridMap":{"Width":12,"Height":12,"Shape":"Hex"}}}"""));
        foreach (var (a, b) in new[] { (new Cell(1, 1), new Cell(8, 6)), (new Cell(5, 0), new Cell(2, 9)), (new Cell(0, 4), new Cell(10, 4)) })
        {
            var line = Grid.Line(a, b);
            Assert.Equal(Grid.Distance(a, b) + 1, line.Count);
            Assert.Equal(a, line[0]);
            Assert.Equal(b, line[^1]);
            for (int i = 1; i < line.Count; i++) Assert.Equal(1, Grid.Distance(line[i - 1], line[i]));    // соседи, без дыр
        }
    }
}
