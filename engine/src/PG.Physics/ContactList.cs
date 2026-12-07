using Friflo.Engine.ECS;

namespace PG.Simulation;

/// <summary>Кто с кем соприкасается. Номера — тела в PhysicsWorld.</summary>
internal sealed class ContactList
{
    private readonly Dictionary<(int A, int B, bool Trigger), (Entity A, Entity B)> pairs = [];
    private readonly List<ContactEvent> events = [], late = [];

    /// <summary>Игра прошлые события уже видела.</summary>
    public void NextFrame()
    {
        events.Clear();
        events.AddRange(late);
        late.Clear();
    }

    public void Begin(int a, Entity first, int b, Entity second, bool trigger)
    {
        if (pairs.TryAdd((a, b, trigger), (first, second))) Say(events, first, second, ContactKind.Enter, trigger);
    }

    public void End(int a, int b, bool trigger)
    {
        if (pairs.Remove((a, b, trigger), out var pair)) Say(events, pair.A, pair.B, ContactKind.Exit, trigger);
    }

    /// <summary>Тела больше нет: кто его касался, узнает в следующем кадре.</summary>
    public void Forget(int body)
    {
        foreach (var (key, pair) in pairs.Where(p => p.Key.A == body || p.Key.B == body).ToList())
        {
            pairs.Remove(key);
            Say(late, pair.A, pair.B, ContactKind.Exit, key.Trigger);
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

    private static void Say(List<ContactEvent> list, Entity a, Entity b, ContactKind kind, bool trigger)
    {
        list.Add(new ContactEvent(a, b, kind, trigger));
        list.Add(new ContactEvent(b, a, kind, trigger));
    }
}
