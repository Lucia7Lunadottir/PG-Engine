using Friflo.Engine.ECS;

namespace PG.Simulation;

/// <summary>Кто с кем соприкасается. Номера — тела в PhysicsWorld.</summary>
internal sealed class ContactList
{
    private const float PushMemory = .1f;       // герой прижался к стене: мелкая дрожь — не повод выходить и входить снова

    private sealed class Pair(Entity a, Entity b)
    {
        public readonly Entity A = a, B = b;
        public bool Solid;                      // касание видит сама физика
        public float Pushed = float.MinValue;   // когда на него последний раз наткнулся герой
    }

    private readonly Dictionary<(int A, int B, bool Trigger), Pair> pairs = [];
    private readonly List<ContactEvent> events = [], late = [];

    /// <summary>Игра прошлые события уже видела.</summary>
    public void NextFrame()
    {
        events.Clear();
        events.AddRange(late);
        late.Clear();
    }

    public void Begin(int a, Entity first, int b, Entity second, bool trigger) => Get(a, first, b, second, trigger, events).Solid = true;

    public void End(int a, int b, bool trigger)
    {
        var key = Key(a, b, trigger);
        if (!pairs.TryGetValue(key, out var pair)) return;
        pair.Solid = false;
        if (pair.Pushed > float.MinValue) return;       // герой ещё стоит вплотную: закончит EndPushes
        pairs.Remove(key);
        Say(events, pair, ContactKind.Exit, trigger);
    }

    /// <summary>Герой упёрся: он ходит сам, без физики, поэтому она таких касаний не видит.</summary>
    public void Push(int a, Entity first, int b, Entity second, float now) => Get(a, first, b, second, false, late).Pushed = now;

    public void EndPushes(float now)
    {
        foreach (var (key, pair) in pairs.Where(p => p.Value.Pushed > float.MinValue && now - p.Value.Pushed > PushMemory).ToList())
        {
            pair.Pushed = float.MinValue;
            if (pair.Solid) continue;
            pairs.Remove(key);
            Say(events, pair, ContactKind.Exit, key.Trigger);
        }
    }

    /// <summary>Тела больше нет: кто его касался, узнает в следующем кадре.</summary>
    public void Forget(int body)
    {
        foreach (var (key, pair) in pairs.Where(p => p.Key.A == body || p.Key.B == body).ToList())
        {
            pairs.Remove(key);
            Say(late, pair, ContactKind.Exit, key.Trigger);
        }
    }

    public IEnumerable<ContactEvent> Of(ContactKind kind, bool trigger)
    {
        if (kind != ContactKind.Stay) return events.Where(e => e.Kind == kind && e.Trigger == trigger);
        return pairs.Where(p => p.Key.Trigger == trigger).SelectMany(p => new[]
        {
            new ContactEvent(p.Value.A, p.Value.B, kind, trigger), new ContactEvent(p.Value.B, p.Value.A, kind, trigger),
        });
    }

    private Pair Get(int a, Entity first, int b, Entity second, bool trigger, List<ContactEvent> list)
    {
        var key = Key(a, b, trigger);
        if (pairs.TryGetValue(key, out var pair)) return pair;
        pair = pairs[key] = new Pair(first, second);
        Say(list, pair, ContactKind.Enter, trigger);
        return pair;
    }

    private static (int, int, bool) Key(int a, int b, bool trigger) => (Math.Min(a, b), Math.Max(a, b), trigger);

    private static void Say(List<ContactEvent> list, Pair pair, ContactKind kind, bool trigger)
    {
        list.Add(new ContactEvent(pair.A, pair.B, kind, trigger));
        list.Add(new ContactEvent(pair.B, pair.A, kind, trigger));
    }
}
