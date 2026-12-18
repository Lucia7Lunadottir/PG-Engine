using System.Numerics;
using Friflo.Engine.ECS;
using PG.Core;

namespace PG;

/// <summary>
/// Обход по кругу, как волки вокруг добычи: объект ходит или летает по кругу вокруг цели и смотрит, куда идёт.
/// Center — вокруг кого (герой, костёр); цель может двигаться — зверь догоняет свою точку на круге, а не прыгает к ней.
/// Начинает с того места, где стоит относительно цели: несколько волков сами расходятся по кругу.
/// Центр не задан — круг вокруг места, где объект стоял при запуске (с угла StartAngle).
/// Из кода: <c>Circle.Point(center, radius, angle)</c>; в «Логике» — узлы «Point On Circle» и «Angle On Circle».
/// </summary>
[AddComponentMenu("hero")]
public struct CircleMotion : IComponent
{
    /// <summary>Вокруг кого. Пусто — вокруг места, где объект стоял при запуске.</summary>
    public ObjectLink Center;

    /// <summary>Радиус круга, в метрах.</summary>
    [Default(3f)]
    [Min(0f)]
    [Max(10000f)]
    public float Radius;

    /// <summary>Скорость по кругу, метров в секунду.</summary>
    [Default(2f)]
    [Min(-1000f)]
    [Max(1000f)]
    public float Speed;

    /// <summary>По часовой стрелке, если смотреть сверху.</summary>
    public bool Clockwise;

    /// <summary>Смотреть туда, куда идёт.</summary>
    [Default(true)]
    public bool FaceForward;

    /// <summary>На сколько метров выше центра (полёт): с целью — выше цели, без неё — выше места запуска.</summary>
    [Min(-10000f)]
    [Max(10000f)]
    public float Height;

    /// <summary>Без цели: с какого угла начать, в градусах (0 — справа, вдоль +X). С целью — там, где стоит.</summary>
    [Min(-360f)]
    [Max(360f)]
    public float StartAngle;

    /// <summary>Где объект на круге сейчас, в градусах. Можно читать и менять из кода.</summary>
    public float Angle;

    internal Vector3 Home;
    internal bool Started;

    internal static CircleMotion Read(ComponentReader c) => new()
    {
        Center = new ObjectLink(c.Text("Center", "")),
        Radius = Math.Max(0, c.Float("Radius", 3)),
        Speed = c.Float("Speed", 2),
        Clockwise = c.Bool("Clockwise", false),
        FaceForward = c.Bool("FaceForward", true),
        Height = c.Float("Height", 0),
        StartAngle = c.Float("StartAngle", 0),
    };
}

/// <summary>Каждый кадр двигает объекты с CircleMotion по их кругу.</summary>
public sealed class CircleMotionSystem : ISystem
{
    private World world = null!;
    private ArchetypeQuery<Transform, CircleMotion> movers = null!;

    public string Name => nameof(CircleMotionSystem);

    public int Order => 950;

    public void Start(World w)
    {
        world = w;
        movers = w.Store.Query<Transform, CircleMotion>();
    }

    public void Run()
    {
        float delta = world.Time.Delta;
        if (delta <= 0) return;
        foreach (var entity in movers.Entities)
        {
            if (!entity.Enabled) continue;
            ref var place = ref entity.GetComponent<Transform>();
            Step(ref place, ref entity.GetComponent<CircleMotion>(), delta);
        }
    }

    private const float CatchUp = 2;        // своя точка убежала (цель двинулась) — догонять во столько раз быстрее

    internal static void Step(ref Transform place, ref CircleMotion circle, float delta)
    {
        bool target = circle.Center.Exists;
        if (!circle.Started)
        {
            circle.Home = place.Position;
            circle.Angle = target ? Circle.Angle(circle.Center.Position, place.Position) : circle.StartAngle;
            circle.Started = true;
        }
        var center = target ? circle.Center.Position : circle.Home;
        center.Y = (target ? center.Y : circle.Home.Y) + circle.Height;
        float step = Circle.DegreesFor(circle.Speed * delta, circle.Radius);
        circle.Angle = (circle.Angle + (circle.Clockwise ? -step : step) + 360) % 360;
        var goal = Circle.Point(center, circle.Radius, circle.Angle);
        var way = goal - place.Position;
        float reach = MathF.Abs(circle.Speed) * CatchUp * delta;
        var moved = way.Length() <= reach || !target ? way : Vector3.Normalize(way) * reach;
        place.Position += moved;
        if (!circle.FaceForward) return;
        var flat = new Vector3(moved.X, 0, moved.Z);
        var ahead = flat.LengthSquared() > 1e-8f ? Vector3.Normalize(flat) : Circle.Direction(circle.Angle, circle.Clockwise ^ circle.Speed < 0);
        place.Rotation = Quaternion.LookRotation(ahead, Vector3.UnitY);
    }
}

/// <summary>
/// Обход по кругу одной строкой из кода: <c>wolf.CircleAround(hero, 4, 3);</c> — кружить вокруг героя на 4 метрах
/// со скоростью 3 м/с; <c>wolf.StopCircling();</c> — перестать. В «Логике» — узлы «Circle Around» и «Stop Circling».
/// </summary>
public static class CircleMotions
{
    /// <summary>Кружить вокруг цели: радиус в метрах, скорость в метрах в секунду, по часовой стрелке или нет (сверху).</summary>
    public static void CircleAround(this ObjectLink who, ObjectLink target, float radius = 3, float speed = 2, bool clockwise = false)
    {
        var motion = who.Has<CircleMotion>() ? who.Get<CircleMotion>() : new CircleMotion { FaceForward = true };
        (motion.Center, motion.Radius, motion.Speed, motion.Clockwise) = (target, Math.Max(0, radius), speed, clockwise);
        motion.Started = false;                     // угол — от того места, где стоит сейчас: без рывка
        if (who.Has<CircleMotion>()) who.Set(motion);
        else who.Add<CircleMotion>(motion);
    }

    /// <summary>Перестать кружить: объект остаётся, где был.</summary>
    public static void StopCircling(this ObjectLink who) => who.Remove<CircleMotion>();
}
