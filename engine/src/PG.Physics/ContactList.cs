using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Friflo.Engine.ECS;

namespace PG.Simulation;

/// <summary>Где ударились. Normal смотрит от первого ко второму.</summary>
internal readonly record struct Spot(Vector3 Point, Vector3 Normal, float Speed);

/// <summary>Кто с кем соприкасается. Номера — тела в PhysicsWorld.</summary>
internal sealed class ContactList
{
    private const float PushMemory = .1f;       // герой прижался к стене: мелкая дрожь — не повод выходить и входить снова

    private struct Pair(Entity a, Entity b, Spot spot)
    {
        public readonly Entity A = a, B = b;
        public readonly Spot Spot = spot;
        public bool Solid;                      // касание видит сама физика
        public float Pushed = float.MinValue;   // когда на него последний раз наткнулся герой
    }

    private readonly Dictionary<(int A, int B, bool Trigger), Pair> pairs = [];
    private readonly List<ContactEvent> events = [], late = [];
    private readonly List<ContactEvent>[] answers = [[], [], [], [], [], []];      // по виду касания: списки служат снова и снова
    private readonly List<(int A, int B, bool Trigger)> over = [];

    /// <summary>Игра прошлые события уже видела.</summary>
    public void NextFrame()
    {
        events.Clear();
        events.AddRange(late);
        late.Clear();
    }

    public void Begin(int a, Entity first, int b, Entity second, Spot spot, bool trigger) => Get(a, first, b, second, spot, trigger, events).Solid = true;

    public void End(int a, int b, bool trigger)
    {
        var key = Key(a, b, trigger);
        ref var pair = ref CollectionsMarshal.GetValueRefOrNullRef(pairs, key);
        if (Unsafe.IsNullRef(ref pair)) return;
        pair.Solid = false;
        if (pair.Pushed > float.MinValue) return;       // герой ещё стоит вплотную: закончит EndPushes
        Finish(key, events);
    }

    /// <summary>Герой упёрся: он ходит сам, без физики, поэтому она таких касаний не видит.</summary>
    public void Push(int a, Entity first, int b, Entity second, Spot spot, float now) => Get(a, first, b, second, spot, false, late).Pushed = now;

    public void EndPushes(float now)
    {
        over.Clear();
        foreach (var (key, pair) in pairs)
            if (pair.Pushed > float.MinValue && now - pair.Pushed > PushMemory) over.Add(key);
        foreach (var key in over)
        {
            ref var pair = ref CollectionsMarshal.GetValueRefOrNullRef(pairs, key);
            pair.Pushed = float.MinValue;
            if (!pair.Solid) Finish(key, events);
        }
    }

    /// <summary>Тела больше нет: кто его касался, узнает в следующем кадре.</summary>
    public void Forget(int body)
    {
        over.Clear();
        foreach (var key in pairs.Keys)
            if (key.A == body || key.B == body) over.Add(key);
        foreach (var key in over) Finish(key, late);
    }

    public IReadOnlyList<ContactEvent> Of(ContactKind kind, bool trigger)
    {
        var answer = answers[(int)kind * 2 + (trigger ? 1 : 0)];
        answer.Clear();
        if (kind != ContactKind.Stay)
        {
            foreach (var e in events)
                if (e.Kind == kind && e.Trigger == trigger) answer.Add(e);
            return answer;
        }
        foreach (var (key, pair) in pairs)
            if (key.Trigger == trigger) Say(answer, pair, kind, trigger);
        return answer;
    }

    private void Finish((int A, int B, bool Trigger) key, List<ContactEvent> list)
    {
        if (pairs.Remove(key, out var pair)) Say(list, pair, ContactKind.Exit, key.Trigger);
    }

    private ref Pair Get(int a, Entity first, int b, Entity second, Spot spot, bool trigger, List<ContactEvent> list)
    {
        ref var pair = ref CollectionsMarshal.GetValueRefOrAddDefault(pairs, Key(a, b, trigger), out bool known);
        if (known) return ref pair;
        pair = new Pair(first, second, spot);
        Say(list, pair, ContactKind.Enter, trigger);
        return ref pair;
    }

    private static (int, int, bool) Key(int a, int b, bool trigger) => (Math.Min(a, b), Math.Max(a, b), trigger);

    private static void Say(List<ContactEvent> list, in Pair pair, ContactKind kind, bool trigger)
    {
        list.Add(new ContactEvent(pair.A, pair.B, kind, trigger) { Point = pair.Spot.Point, Normal = -pair.Spot.Normal, Speed = pair.Spot.Speed });
        list.Add(new ContactEvent(pair.B, pair.A, kind, trigger) { Point = pair.Spot.Point, Normal = pair.Spot.Normal, Speed = pair.Spot.Speed });
    }
}
