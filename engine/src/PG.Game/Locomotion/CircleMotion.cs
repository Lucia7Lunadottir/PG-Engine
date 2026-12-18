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

    /// <summary>Стая: сколько метров держать до соседа по кругу. Много зверей — круг сам шире Radius.</summary>
    [Default(1.5f)]
    [Min(0f)]
    [Max(100f)]
    public float Gap;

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
        Gap = Math.Max(0, c.Float("Gap", 1.5f)),
    };
}

/// <summary>
/// Каждый кадр двигает объекты с CircleMotion по их кругу. Всю векторную математику считает сам:
/// стая вокруг одной цели расходится по кругу через равные промежутки, а если зверей много — круг шире, чтобы не толкались.
/// У кого есть NavAgent, тот идёт к своей точке на круге через навигацию: по земле, в обход деревьев и стен.
/// </summary>
public sealed class CircleMotionSystem : ISystem
{
    private const float CatchUp = 2;        // своя точка убежала (цель двинулась) — догонять во столько раз быстрее
    private const float Spread = 45;        // на сколько градусов в секунду звери расходятся к своим местам в стае
    private const float NavAhead = .5f;     // агенту — точку на полсекунды вперёд по кругу: идёт, а не стоит на месте

    private World world = null!;
    private ArchetypeQuery<Transform, CircleMotion> movers = null!;
    private readonly Dictionary<int, List<Entity>> packs = [];
    private readonly List<Entity> alone = [];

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
        foreach (var pack in packs.Values) pack.Clear();
        alone.Clear();
        foreach (var entity in movers.Entities)
        {
            if (!entity.Enabled) continue;
            ref var circle = ref entity.GetComponent<CircleMotion>();
            if (!circle.Started) Begin(ref entity.GetComponent<Transform>(), ref circle);
            if (!circle.Center.Exists)
            {
                alone.Add(entity);
                continue;
            }
            int key = circle.Center.Entity.Id;
            if (!packs.TryGetValue(key, out var pack)) packs[key] = pack = [];
            pack.Add(entity);
        }
        foreach (var entity in alone) Move(entity, entity.GetComponent<CircleMotion>().Radius, delta);
        foreach (var pack in packs.Values)
            if (pack.Count > 0) MovePack(pack, delta);
    }

    /// <summary>Стая вокруг одной цели: равные промежутки и круг, на котором все помещаются.</summary>
    private static void MovePack(List<Entity> pack, float delta)
    {
        // ведущий — всегда один и тот же (меньший номер), остальные — по углу от него: переход через 360° порядок не путает
        var leader = pack[0];
        foreach (var entity in pack)
            if (entity.Id < leader.Id) leader = entity;
        float lead = leader.GetComponent<CircleMotion>().Angle;
        for (int index = 1; index < pack.Count; index++)        // вставками: зверей в стае немного, и мусора в кадре нет
        {
            var entity = pack[index];
            float after = (entity.GetComponent<CircleMotion>().Angle - lead + 720) % 360;
            int place = index - 1;
            while (place >= 0 && (pack[place].GetComponent<CircleMotion>().Angle - lead + 720) % 360 > after)
            {
                pack[place + 1] = pack[place];
                place--;
            }
            pack[place + 1] = entity;
        }
        float share = 360f / pack.Count;
        for (int index = 0; index < pack.Count; index++)
        {
            ref var circle = ref pack[index].GetComponent<CircleMotion>();
            float wanted = lead + index * share;
            float off = ((wanted - circle.Angle) % 360 + 540) % 360 - 180;              // кратчайший поворот к своему месту
            circle.Angle += Math.Clamp(off, -Spread * delta, Spread * delta);
            float fits = pack.Count * circle.Gap / (2 * MathF.PI);                         // такой круг вмещает всех с промежутком Gap
            Move(pack[index], Math.Max(circle.Radius, fits), delta);
        }
    }

    private static void Begin(ref Transform place, ref CircleMotion circle)
    {
        circle.Home = place.Position;
        circle.Angle = circle.Center.Exists ? Circle.Angle(circle.Center.Position, place.Position) : circle.StartAngle;
        circle.Started = true;
    }

    private static void Move(Entity entity, float radius, float delta)
    {
        ref var circle = ref entity.GetComponent<CircleMotion>();
        if (entity.HasComponent<NavAgent>())
        {
            Advance(ref circle, radius, delta);
            var ahead = circle.Angle + (circle.Clockwise ? -1 : 1) * Circle.DegreesFor(circle.Speed * NavAhead, radius);
            entity.GetComponent<NavAgent>().SetDestination(Circle.Point(CenterOf(circle), radius, ahead));     // путь, поворот и ходьбу ведёт навигация
            return;
        }
        Step(ref entity.GetComponent<Transform>(), ref circle, radius, delta);
    }

    private static Vector3 CenterOf(in CircleMotion circle)
    {
        bool target = circle.Center.Exists;
        var center = target ? circle.Center.Position : circle.Home;
        center.Y = (target ? center.Y : circle.Home.Y) + circle.Height;
        return center;
    }

    private static void Advance(ref CircleMotion circle, float radius, float delta)
    {
        float step = Circle.DegreesFor(circle.Speed * delta, radius);
        circle.Angle = (circle.Angle + (circle.Clockwise ? -step : step) + 360) % 360;
    }

    internal static void Step(ref Transform place, ref CircleMotion circle, float delta) => Step(ref place, ref circle, circle.Radius, delta);

    internal static void Step(ref Transform place, ref CircleMotion circle, float radius, float delta)
    {
        if (!circle.Started) Begin(ref place, ref circle);
        Advance(ref circle, radius, delta);
        var goal = Circle.Point(CenterOf(circle), radius, circle.Angle);
        var way = goal - place.Position;
        float reach = MathF.Abs(circle.Speed) * CatchUp * delta;
        var moved = way.Length() <= reach || !circle.Center.Exists ? way : Vector3.Normalize(way) * reach;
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
        var motion = who.Has<CircleMotion>() ? who.Get<CircleMotion>() : new CircleMotion { FaceForward = true, Gap = 1.5f };
        (motion.Center, motion.Radius, motion.Speed, motion.Clockwise) = (target, Math.Max(0, radius), speed, clockwise);
        motion.Started = false;                     // угол — от того места, где стоит сейчас: без рывка
        if (who.Has<CircleMotion>()) who.Set(motion);
        else who.Add<CircleMotion>(motion);
    }

    /// <summary>Перестать кружить: объект остаётся, где был.</summary>
    public static void StopCircling(this ObjectLink who) => who.Remove<CircleMotion>();
}
