using System.Numerics;
using System.Text.Json;
using PG.Core;
using Xunit;

namespace PG.Simulation.Tests;

/// <summary>Полёт пегаса (FlyController из World without Time, её 10.12): парит медленнее, чем падает, взлетает, пикирует.</summary>
[Collection("World")]
public sealed class FlyTests
{
    private const string Actions = """
        [{"name":"Move","bindings":[{"kind":"keys","up":"Key/W","down":"Key/S","left":"Key/A","right":"Key/D"}]},
         {"name":"Look","bindings":[{"kind":"control","path":"Mouse/Delta"}]},
         {"name":"Jump","bindings":[{"kind":"control","path":"Key/Space"}]},
         {"name":"Glide","bindings":[{"kind":"control","path":"Key/Space"}]},
         {"name":"FlyUp","bindings":[{"kind":"control","path":"Key/R"}]},
         {"name":"FlyDown","bindings":[{"kind":"control","path":"Key/C"}]}]
        """;

    /// <param name="wings">Есть ли у героя FlyController.</param>
    /// <param name="settings">Его поля, как в сцене: «"MaxStamina": 5».</param>
    private static World Load(bool wings = true, string settings = "")
    {
        var scene = new SceneRecords();
        string fly = wings ? ",\"FlyController\":{" + settings + "}" : "";
        scene.Apply(JsonDocument.Parse("""
            {"floor":{"components":{"Transform":{"Position":[0,-0.5,0],"Scale":[400,1,400]},"Collider":{"Shape":"Box"}}},
             "hero":{"components":{"Transform":{"Position":[0,60,0]},"ThirdPersonMovement":{},"JumpController":{}FLY}}}
            """.Replace("FLY", fly)).RootElement);
        var code = new GameCode();
        Characters.AddTo(code);
        var world = new World(code);
        world.Failed += (_, e) => throw new InvalidOperationException("система упала", e);
        world.Input.Load(JsonDocument.Parse(Actions).RootElement);
        world.Load(scene);
        var physics = new PhysicsWorld();
        world.Physics = physics;
        ModelBox? Box(string id) => id == "hero" ? new ModelBox(Vector3.Zero, new(.5f, 1, .5f)) : null;
        foreach (var id in scene.All.Keys)
        {
            var e = world.Find(id)!.Value;
            if (BodyReader.CharacterShape(scene, id, Box) is { } shape) e.AddComponent(shape);
            if (BodyReader.Read(scene, id, Box) is { } setup) physics.Add(e, setup);
        }
        return world;
    }

    private static void Run(World world, float seconds, string keys = "")
    {
        foreach (var key in new[] { "W", "A", "S", "D", "Space", "R", "C" }) world.Input.Now.Set($"Key/{key}", keys.Split(' ').Contains(key) ? 1 : 0);
        for (int i = 0; i < (int)MathF.Round(seconds * 60); i++) world.Step(1 / 60f);
    }

    /// <summary>Наклонить камеру героя: градусы, вверх — больше нуля.</summary>
    private static void Look(World world, float degrees) => world.Find("hero")!.Value.GetComponent<HeroView>().Pitch = degrees * MathF.PI / 180;

    private static Vector3 At(World world) => world.Find("hero")!.Value.GetComponent<Transform>().Position;
    private static FlyController Fly(World world) => world.Find("hero")!.Value.GetComponent<FlyController>();

    /// <summary>
    /// Сколько метров пролетела вниз за секунду: сначала полсекунды падает, потом с этими клавишами.
    /// look — наклон камеры в градусах (ставится после первого кадра: в нём герой сам выбирает, куда смотреть).
    /// </summary>
    private static (float Down, float Ahead) Second(World world, string keys, float? look = null)
    {
        Run(world, .5f);
        if (look is { } degrees) Look(world, degrees);
        Run(world, .1f, "Space");                       // нажала «парить» в воздухе
        var start = At(world);
        Run(world, 1, keys);
        var way = At(world) - start;
        return (-way.Y, new Vector2(way.X, way.Z).Length());
    }

    [Fact]
    public void GlideFallsSlowerAndGoesAhead()
    {
        using var falls = Load(wings: false);
        using var glides = Load();
        var (fall, _) = Second(falls, "Space");
        var (glide, ahead) = Second(glides, "Space W");               // как в WWT: без Move пегас почти зависает
        Assert.True(Fly(glides).IsGliding);
        Assert.True(glide < fall / 2, $"{glide} vs {fall}");
        Assert.True(ahead > 5, ahead.ToString());                         // набирает GlideSpeed вперёд
    }

    [Fact]
    public void FlyUpRisesAndDiveFallsFaster()
    {
        using var up = Load();
        using var down = Load();
        using var plain = Load();
        Assert.True(Second(up, "Space R").Down < -3);                    // поднялась
        Assert.True(Second(down, "Space C").Down > Second(plain, "Space").Down + 3);
        Assert.True(Fly(down).IsDiving);
    }

    [Fact]
    public void LetGoKeepsGoingThenLands()
    {
        using var world = Load();
        Second(world, "Space");
        Run(world, .2f);                                                // отпустила
        Assert.False(Fly(world).IsGliding);
        Run(world, 8);
        Assert.True(world.Find("hero")!.Value.GetComponent<CharacterController>().IsGrounded);
    }

    /// <summary>Аниматор узнаёт о полёте: Fly, Jump Fly, Dash Down — имена её контроллера Пони из WWT.</summary>
    [Fact]
    public void AnimatorHearsAboutFlight()
    {
        using var world = Load();
        Second(world, "Space W");
        float Of(string name) => Fly(world).Animation.First(a => a.Names.Contains(name)).Value;
        Assert.Equal(1, Of("Fly"));
        Assert.True(Of("Move") > .5f);
        Run(world, .3f, "Space R");
        Assert.Equal(1, Of("Jump Fly"));
        Run(world, .3f, "Space C");
        Assert.Equal((0f, 1f), (Of("Jump Fly"), Of("Dash Down")));
        Run(world, .3f);
        Assert.Equal(0, Of("Fly"));
    }

    // --- как в World without Time на 15.12.2026 ----------------------------------------------------------

    /// <summary>Летим вперёд — высоту задаёт наклон камеры: выше — поднимается, ровно — плавно снижается, круто вниз — пикирует.</summary>
    [Fact]
    public void FlyingAheadTheCameraSetsTheHeight()
    {
        using var up = Load();
        using var level = Load();
        using var down = Load();
        var rises = Second(up, "Space W", look: 40);
        var sinks = Second(level, "Space W");
        var dives = Second(down, "Space W", look: -65);
        Assert.True(rises.Down < -2, $"вверх: {rises.Down}");
        Assert.InRange(sinks.Down, 1.5f, 5);                              // около GlideSink = 3.3 м/с
        Assert.True(dives.Down > sinks.Down + 5, $"пике: {dives.Down}");
        Assert.True(dives.Ahead > sinks.Ahead + .5f, "пике разгоняет");
        Assert.True(Fly(up).Vertical > .3f && Fly(down).Vertical < -.3f);  // поза идёт за камерой
        Assert.Equal(0, Fly(level).Vertical);
    }

    /// <summary>На месте камера высотой не правит: вверх и вниз — только клавиши. И когда игра просит (захват цели) — тоже.</summary>
    [Fact]
    public void StandingStillOrAimingOnlyKeysChangeTheHeight()
    {
        using var still = Load();
        using var keys = Load();
        using var aiming = Load();
        Assert.True(Second(still, "Space", look: 40).Down > 0, "без Move камера не поднимает");
        Assert.True(Second(keys, "Space R").Down < -3);                   // клавиша — поднимает, и строго вверх
        Run(aiming, .1f);
        world_set(aiming);
        var locked = Second(aiming, "Space W", look: 40);
        Assert.True(locked.Down > 0, $"в захвате цели камера не поднимает: {locked.Down}");

        static void world_set(World world) => world.Find("hero")!.Value.GetComponent<FlyController>().AltitudeByKeys = true;
    }

    /// <summary>Скорость за высоту: пике даёт разгон, подъём его съедает — и бесконечно разгоняться нельзя.</summary>
    [Fact]
    public void DiveGivesSpeedAndClimbSpendsIt()
    {
        using var world = Load();
        Run(world, .5f);
        Run(world, .1f, "Space");
        Look(world, -65);
        Run(world, 1.2f, "Space W");                                     // недолго: герой начинает на высоте 60 метров
        Assert.True(Fly(world).HasMomentum, "после пике есть разгон");
        Look(world, 50);
        Run(world, 1.2f, "Space W");                                     // выход из пике: вниз ещё несёт, полёт плавно выравнивается
        float before = At(world).Y;
        Run(world, 1, "Space W");
        Assert.True(At(world).Y > before + 5, $"разгон уносит вверх: {At(world).Y - before}");
        Run(world, 6, "Space W");
        Assert.False(Fly(world).HasMomentum);                            // подъём его съел
    }

    /// <summary>Запас сил: без разгона подъём их тратит; кончились — не подняться, пока не отдохнёт на земле. 0 — сил не считать.</summary>
    [Fact]
    public void ClimbingWithoutSpeedSpendsStamina()
    {
        using var world = Load(settings: "\"MaxStamina\": 5");
        Second(world, "Space R");
        Assert.True(Fly(world).IsTired, $"сил осталось {Fly(world).Stamina}");
        Assert.False(Fly(world).IsFlyingUp);                             // держит клавишу, а подняться не может
        Run(world, 2, "Space R");                                        // набранная скорость ещё несёт вверх — даём ей погаснуть
        var tired = At(world).Y;
        Run(world, 1, "Space R");
        Assert.True(At(world).Y < tired, "без сил снижается");
        Run(world, 12);                                                  // приземлилась и отдохнула
        Assert.False(Fly(world).IsTired);
        using var endless = Load();                                      // отрицательная проверка: без запаса сил подъём не кончается
        Run(endless, .6f, "Space");
        Run(endless, 3, "Space R");
        Assert.True(Fly(endless).IsFlyingUp && !Fly(endless).IsTired);
    }

    /// <summary>Геймпад: парение переключается нажатием. Клавиатура: парит, пока держат.</summary>
    [Fact]
    public void GamepadTogglesGlideKeyboardHoldsIt()
    {
        using var pad = Load();
        pad.Input.Now.Device = DeviceKind.Xbox;
        Run(pad, .5f);
        Run(pad, .1f, "Space");
        Run(pad, .5f);                                                   // отпустила — на геймпаде всё ещё парит
        Assert.True(Fly(pad).IsGliding);
        Run(pad, .1f, "Space");                                          // нажала ещё раз — перестала
        Assert.False(Fly(pad).IsGliding);
        using var keys = Load();
        Run(keys, .5f);
        Run(keys, .1f, "Space");
        Run(keys, .1f);
        Assert.False(Fly(keys).IsGliding);
    }

    /// <summary>Запрет полёта (цепи на крыльях, зона): парение прерывается и не начинается; запреты складываются.</summary>
    [Fact]
    public void BlockedHeroCannotGlide()
    {
        using var world = Load();
        Second(world, "Space W");
        ref var fly = ref world.Find("hero")!.Value.GetComponent<FlyController>();
        fly.Block(true);
        fly.Block(true);
        Run(world, .1f, "Space W");
        Assert.False(Fly(world).IsGliding);
        fly.Block(false);
        Run(world, .1f);
        Run(world, .1f, "Space");
        Assert.False(Fly(world).IsGliding);                              // один запрет ещё остался
        fly.Block(false);
        Run(world, .1f);
        Run(world, .1f, "Space");
        Assert.True(Fly(world).IsGliding);
    }

    /// <summary>Вверх и вниз вместе не бывает: главнее клавиша, которую нажали последней.</summary>
    [Fact]
    public void LastPressedOfUpAndDownWins()
    {
        using var world = Load();
        Run(world, .5f);
        Run(world, .1f, "Space");
        Run(world, .3f, "Space R");
        Run(world, .3f, "Space R C");
        Assert.True(Fly(world).IsDiving && !Fly(world).IsFlyingUp);
        Assert.Equal(-1, Fly(world).Vertical);
        float vertical = Fly(world).Animation.First(a => a.Names.Contains("Fly Vertical")).Value;
        Assert.Equal(0, vertical);                                       // «Fly Vertical» аниматора — только наклон за камерой
    }
}
