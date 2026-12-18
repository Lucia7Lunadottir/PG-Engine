using System.Numerics;
using Friflo.Engine.ECS;

namespace PG.Simulation;

/// <summary>
/// Физика на Box3D. Системы игры двигают Transform и Velocity, физика замечает это и отвечает тем же.
/// Считает ровными шагами, поэтому на слабом и мощном компьютере всё падает одинаково.
/// </summary>
public sealed unsafe partial class PhysicsWorld : IPhysics
{
    public const float FixedStep = 1f / 120f;
    private const int SubSteps = 2, MaxStepsPerFrame = 12, MaxThreads = 4, MaxTouches = 4096, MaxInside = 256, MaxHits = 24;
    private const float Earth = -9.81f;

    private readonly nint world;
    private readonly List<Body?> bodies = [];
    // Тела, которые надо сверять с игрой каждый кадр: подвижные и те, что следуют за объектом. Неподвижные стволы леса
    // и куски земли сюда не входят — их сотни тысяч (её Forest 12.12: 500 000 стволов, физика 8,2 мс на кадр из-за обхода)
    private readonly HashSet<int> live = [];
    private readonly List<int> leaving = [];           // кого убрать после обхода: в кадре без нового мусора
    private readonly Stack<int> free = new();           // места убранных тел
    private readonly List<int> freed = [];              // освободятся после шага: физика ещё может о них вспомнить
    private readonly Dictionary<int, int> byEntity = [];
    private readonly List<Entity> touched = [];
    private readonly Solids solids = new();
    private readonly ContactList contacts = new();
    private readonly Native.Touch[] touches = new Native.Touch[MaxTouches];
    private Native.Move[] moves = new Native.Move[256];
    private float rest, clock;

    // список миров у Box3D один на программу: два потока разом занимали в нём одно место, и программа падала
    private static readonly Lock Worlds = new();

    public PhysicsWorld()
    {
        lock (Worlds) world = Native.pg_create(Earth, Math.Clamp(Environment.ProcessorCount / 2, 1, MaxThreads));
    }

    public void Add(Entity entity, BodySetup setup) => Add(entity, setup, setup.Position, setup.Rotation);

    /// <summary>То же тело в другом месте: копии префаба.</summary>
    public void Add(Entity entity, BodySetup setup, Vector3 position, Quaternion rotation)
    {
        Remove(entity);
        if (setup is { Shape: Shape.Land, Heights: not null })
        {
            AddLand(entity, setup, position);
            return;
        }
        int place = byEntity[entity.Id] = NewPlace();
        Make(place, entity, setup, Describe(place, setup, position, rotation));
        if (setup.Motion == Motion.Dynamic && !entity.HasComponent<Velocity>())
            entity.AddComponent(new Velocity());
    }

    private int NewPlace()
    {
        if (free.TryPop(out int place)) return place;
        bodies.Add(null);
        return bodies.Count - 1;
    }

    private Native.BodyDesc Describe(int place, BodySetup setup, Vector3 position, Quaternion rotation)
    {
        var desc = new Native.BodyDesc
        {
            Motion = (int)setup.Motion,
            Shape = (int)setup.Shape,
            Sensor = setup.Sensor ? 1 : 0,
            LockRotation = setup.LockRotation ? 1 : 0,
            Planar = setup.Planar ? 1 : 0,
            User = place,
            Position = position + setup.Offset,
            Rotation = Quaternion.Normalize(rotation),
            // совсем плоское тело проваливается, слишком лёгкое — дрожит
            Size = setup.Shape == Shape.Land ? setup.Size : Vector3.Max(Vector3.Abs(setup.Size), new Vector3(.02f)),
            Center = setup.Center,
            Mass = Math.Max(.001f, setup.Mass),
            Friction = Math.Max(0f, setup.Friction),
            Bounce = Math.Clamp(setup.Bounce, 0f, 1f),
            Gravity = setup.Gravity,
            Layer = setup.Layer, CollidesWith = setup.CollidesWith,
        };
        if (setup.Solid is not { } solid) return desc;
        desc.Solid = solids.Get(solid, setup.Motion == Motion.Static && !setup.Sensor);
        desc.Scale = setup.SolidScale;
        if (desc.Solid == 0) desc.Shape = (int)Shape.Box;
        return desc;
    }

    private void Make(int place, Entity entity, BodySetup setup, Native.BodyDesc desc)
    {
        ulong id = Native.pg_body_create(world, &desc);
        // сравнивать будем с тем, что сейчас записано в объекте, иначе первый же кадр «поправит» тело не туда
        var now = entity.GetComponent<Transform>();
        bodies[place] = new Body(id, entity, setup.Motion, setup.Offset, setup.Follows) { CollidesWith = setup.CollidesWith, Home = setup.Home, Position = now.Position, Rotation = now.Rotation, Field = desc.Field };
        if (setup.Follows || setup.Motion != Motion.Static) live.Add(place);
    }

    public void Remove(Entity entity)
    {
        RemoveExtra(entity);
        if (!byEntity.Remove(entity.Id, out int index)) return;
        Forget(index);
    }

    public IReadOnlyList<Entity> Inside(Vector3 center, float radius, ulong layers)
    {
        Span<int> found = stackalloc int[MaxInside];
        int count;
        fixed (int* list = found) count = Native.pg_inside(world, &center, radius, layers, list, MaxInside);
        var result = new List<Entity>(count);
        for (int i = 0; i < count; i++)
            if (BodyOf(found[i]) is { } body && !body.Entity.IsNull) result.Add(body.Entity);
        return result;
    }

    /// <summary>Сколько мест занимают тела, живые и убранные.</summary>
    public int Places => bodies.Count;

    public IReadOnlyList<ContactEvent> Contacts(ContactKind kind, bool trigger) => contacts.Of(kind, trigger);

    public void Slide(Entity self, ref Vector3 position, ref Vector3 velocity, in Capsule shape, float force, float delta)
    {
        var (p, v) = (position, velocity);
        Span<Native.Push> found = stackalloc Native.Push[MaxHits];
        int index = byEntity.GetValueOrDefault(self.Id, -1), count;
        var body = BodyOf(index);
        fixed (Native.Push* list = found)
            count = Native.pg_slide(world, body?.Id ?? 0, &p, &v, shape.Bottom, shape.Top, shape.Radius, force, delta, body?.CollidesWith ?? ulong.MaxValue, list, MaxHits);
        for (int i = 0; body is not null && i < count; i++)
            if (found[i].User != index && BodyOf(found[i].User) is { } other)
                contacts.Push(index, body.Entity, found[i].User, other.Entity, new Spot(found[i].Point, -found[i].Normal, Math.Max(0, -Vector3.Dot(velocity, found[i].Normal))), clock);
        (position, velocity) = (p, v);
    }

    public SweepHit? Sweep(Entity self, Vector3 from, Vector3 way, float radius, ulong layers = ulong.MaxValue)
    {
        var hit = Native.pg_sweep(world, IdOf(self), &from, &way, radius, layers);
        return hit.Found != 0 ? new SweepHit(hit.Point, hit.Normal, hit.Fraction, BodyOf(hit.User)?.Entity ?? default) : null;
    }

    private ulong IdOf(Entity entity) => byEntity.TryGetValue(entity.Id, out int index) && bodies[index] is { } body ? body.Id : 0;

    public void Step(float delta)
    {
        foreach (var entity in touched)
            if (!entity.IsNull) entity.RemoveComponent<Touched>();
        touched.Clear();
        contacts.NextFrame();
        clock += delta;
        contacts.EndPushes(clock);

        rest += delta;
        int steps = Math.Min((int)(rest / FixedStep), MaxStepsPerFrame);
        rest = steps == MaxStepsPerFrame ? 0f : rest - steps * FixedStep;      // не успеваем — замедляемся, а не зависаем
        if (steps == 0) return;

        ReadGame(steps * FixedStep);
        for (int i = 0; i < steps; i++)
        {
            PushWheels(FixedStep);
            Native.pg_step(world, FixedStep, SubSteps);
            ReadMoves();
            ReadTouches();
            ReadBroken();
        }
        WriteGame();
        PoseWheelModels();
        foreach (int place in freed) free.Push(place);
        freed.Clear();
    }

    private void Forget(int index)
    {
        if (bodies[index] is not { } body) return;
        joints.Remove(body.EntityId);       // само соединение физика уберёт вместе с телом
        contacts.Forget(index);
        Destroy(body);
        bodies[index] = null;
        live.Remove(index);
        freed.Add(index);
    }

    private static void Destroy(Body body)
    {
        Native.pg_body_destroy(body.Id);
        if (body.Field != 0) Native.pg_field_destroy(body.Field);
    }

    private Body? BodyOf(int index) => index >= 0 && index < bodies.Count ? bodies[index] : null;

    /// <summary>Что код игры изменил с прошлого раза.</summary>
    private void ReadGame(float time)
    {
        ForgetOrphans();
        leaving.Clear();
        foreach (int i in live)
        {
            if (bodies[i] is not { } body) continue;
            if (body.Entity.IsNull || !body.Entity.HasComponent<Transform>())
            {
                leaving.Add(i);                         // убрать после обхода: множество нельзя менять, пока по нему идём
                continue;
            }
            ref var t = ref body.Entity.GetComponent<Transform>();
            bool driven = body.Driven;
            body.Driven = false;
            if (body.Follows && (t.Position != body.Position || t.Rotation != body.Rotation))
            {
                var (p, q) = PoseOf(body);
                if (body.Motion == Motion.Kinematic)
                {
                    Native.pg_body_drive(body.Id, &p, &q, time);
                    body.Driven = true;
                }
                else Native.pg_body_place(body.Id, &p, &q);
                (body.Position, body.Rotation) = (t.Position, t.Rotation);
            }
            else if (driven)
            {
                var (p, q) = PoseOf(body);
                Native.pg_body_drive(body.Id, &p, &q, time);       // доехали: иначе тело поедет дальше само
            }
            if (body.Motion != Motion.Dynamic || !body.Entity.HasComponent<Velocity>()) continue;
            var v = body.Entity.GetComponent<Velocity>().Linear;
            if (v == body.Velocity) continue;
            Native.pg_body_velocity(body.Id, &v);
            body.Velocity = v;
        }
        foreach (int i in leaving)
        {
            if (bodies[i] is not { } body) continue;
            // номер удалённого объекта мог достаться новому
            if (byEntity.TryGetValue(body.EntityId, out int own) && own == i) byEntity.Remove(body.EntityId);
            lands.Remove(body.EntityId);
            groves.Remove(body.EntityId);
            Forget(i);
        }
    }

    private void ReadMoves()
    {
        if (moves.Length < live.Count) moves = new Native.Move[live.Count * 2];      // сдвинуться могут только живые
        int count;
        fixed (Native.Move* list = moves) count = Native.pg_moves(world, list, moves.Length);
        for (int i = 0; i < count; i++)
        {
            ref var move = ref moves[i];
            if (BodyOf(move.User) is not { Motion: Motion.Dynamic } body) continue;
            (body.Position, body.Rotation, body.Velocity) = (body.ToLocal(move.Position), Quaternion.Inverse(body.Home.Rotation) * move.Rotation, move.Velocity);
        }
    }

    /// <summary>Не выдержавшие соединения.</summary>
    private void ReadBroken()
    {
        Span<int> found = stackalloc int[MaxHits];
        int count;
        fixed (int* list = found) count = Native.pg_broken(world, list, MaxHits);
        for (int i = 0; i < count; i++) joints.Remove(found[i]);
    }

    private void ReadTouches()
    {
        int count;
        fixed (Native.Touch* list = touches) count = Native.pg_touches(world, list, touches.Length);
        for (int i = 0; i < count; i++)
        {
            var touch = touches[i];
            if (BodyOf(touch.A) is not { } a || BodyOf(touch.B) is not { } b) continue;
            if (touch.End != 0)
            {
                contacts.End(touch.A, touch.B, touch.Sensor != 0);
                continue;
            }
            contacts.Begin(touch.A, a.Entity, touch.B, b.Entity, new Spot(touch.Point, touch.Normal, touch.Speed), touch.Sensor != 0);
            Mark(a.Entity, b.Entity, touch.Sensor != 0);
            Mark(b.Entity, a.Entity, touch.Sensor != 0);
        }
    }

    private void Mark(Entity entity, Entity other, bool trigger)
    {
        if (entity.IsNull) return;
        entity.AddComponent(new Touched { Other = other, Trigger = trigger });
        touched.Add(entity);
    }

    private void WriteGame()
    {
        foreach (int i in live)
        {
            if (bodies[i] is not { Motion: Motion.Dynamic } body || body.Entity.IsNull) continue;
            ref var t = ref body.Entity.GetComponent<Transform>();
            (t.Position, t.Rotation) = (body.Position, body.Rotation);
            if (body.Entity.HasComponent<Velocity>())
                body.Entity.GetComponent<Velocity>().Linear = body.Velocity;
        }
    }

    public void Dispose()
    {
        lock (Worlds) Native.pg_destroy(world);
        foreach (var body in bodies)
            if (body is { Field: not 0 }) Native.pg_field_destroy(body.Field);
        solids.Free();
    }
}
