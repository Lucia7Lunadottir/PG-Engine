using System.Collections;
using Friflo.Engine.ECS;

namespace PG;

/// <summary>yield return new WaitForSeconds(1): ждать секунду игрового времени (Time.Scale замедляет).</summary>
public sealed class WaitForSeconds(float seconds)
{
    public float Seconds { get; } = seconds;
}

/// <summary>Ждать настоящие секунды: пауза через Time.Scale = 0 не останавливает.</summary>
public sealed class WaitForSecondsRealtime(float seconds)
{
    public float Seconds { get; } = seconds;
}

/// <summary>Ждать, пока условие станет правдой.</summary>
public sealed class WaitUntil(Func<bool> ready)
{
    public Func<bool> Ready { get; } = ready;
}

/// <summary>Ждать, пока условие правда.</summary>
public sealed class WaitWhile(Func<bool> busy)
{
    public Func<bool> Busy { get; } = busy;
}

/// <summary>Идущая корутина: её можно остановить или подождать (yield return корутина).</summary>
public sealed class Coroutine
{
    internal Coroutine(Entity owner) => Owner = owner;

    internal Entity Owner { get; }

    /// <summary>Закончилась сама или её остановили.</summary>
    public bool Done { get; internal set; }
}

/// <summary>
/// Корутины мира: идут после Update, в главном потоке. Начинаются сразу, до первого yield. Объект выключили
/// или удалили — его корутины кончаются. yield return: null — до следующего кадра; WaitForSeconds, WaitForSecondsRealtime,
/// WaitUntil, WaitWhile; другая корутина (IEnumerator) — выполнить её и вернуться; Coroutine — дождаться её.
/// </summary>
internal sealed class Coroutines(Action<string, Exception> failed)
{
    private sealed class Running(Coroutine handle, IEnumerator routine)
    {
        public Coroutine Handle { get; } = handle;
        public Stack<IEnumerator> Stack { get; } = new([routine]);
        public float Wait, RealWait;
        public object? Until;
    }

    private readonly List<Running> all = [];
    private readonly List<Running> fresh = [];          // начаты за кадр, возможно из нескольких потоков
    private readonly object guard = new();

    public int Count => all.Count + fresh.Count;

    public Coroutine Start(Entity owner, IEnumerator routine)
    {
        var running = new Running(new Coroutine(owner), routine);
        if (Advance(running, 0, 0))
            lock (guard) fresh.Add(running);
        return running.Handle;
    }

    public void Stop(Coroutine coroutine) => coroutine.Done = true;

    /// <summary>Все корутины объекта: его выключили, удалили, или так попросил код.</summary>
    public void Stop(Entity owner)
    {
        lock (guard)
        {
            foreach (var r in all) if (r.Handle.Owner == owner) r.Handle.Done = true;
            foreach (var r in fresh) if (r.Handle.Owner == owner) r.Handle.Done = true;
        }
    }

    /// <summary>Раз в кадр, после систем.</summary>
    public void Step(float delta, float unscaled)
    {
        lock (guard)
        {
            all.AddRange(fresh);
            fresh.Clear();
        }
        for (int i = 0; i < all.Count; i++)
            if (!Advance(all[i], delta, unscaled)) all[i].Handle.Done = true;
        all.RemoveAll(r => r.Handle.Done);
    }

    /// <summary>Довести корутину до следующего ожидания. false — кончилась.</summary>
    private bool Advance(Running r, float delta, float unscaled)
    {
        if (r.Handle.Done || r.Handle.Owner.IsNull) return false;
        if ((r.Wait -= delta) > 0 || (r.RealWait -= unscaled) > 0) return true;
        if (r.Until is WaitUntil until && !until.Ready() || r.Until is WaitWhile busy && busy.Busy() || r.Until is Coroutine other && !other.Done)
            return true;
        r.Until = null;
        try
        {
            while (r.Stack.Count > 0)
            {
                var top = r.Stack.Peek();
                if (!top.MoveNext())
                {
                    r.Stack.Pop();          // вложенная кончилась — дальше идёт та, что её позвала
                    continue;
                }
                switch (top.Current)
                {
                    case IEnumerator inner: r.Stack.Push(inner); continue;
                    case WaitForSeconds wait: r.Wait = wait.Seconds; break;
                    case WaitForSecondsRealtime wait: r.RealWait = wait.Seconds; break;
                    case WaitUntil or WaitWhile or Coroutine: r.Until = top.Current; break;
                }
                return true;
            }
        }
        catch (Exception e)
        {
            failed("Coroutine", e);
        }
        return false;
    }
}
