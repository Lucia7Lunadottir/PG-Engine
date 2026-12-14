using System.Diagnostics.Tracing;

namespace PG.EditorHost;

/// <summary>
/// «Кто сорит» в профайлере (её 14.12: мусор 4–6 МБ за кадр, а откуда — не видно), как колонка GC Alloc в Unity.
/// .NET сам сообщает о выделениях памяти событием AllocationTick — примерно раз на каждые 100 КБ, с именем типа.
/// Мы складываем их по типам; по именам видно, чей код сорит: <c>List`1[Stride.Rendering.RenderNode]</c> — отрисовка,
/// <c>PG.Logic…</c> — «Логика» и так далее. Работает, только пока профайлер открыт: сами события тоже чего-то стоят.
/// </summary>
public sealed class GarbageTypes : EventListener
{
    private const int AllocationTick = 10;          // номер события GCAllocationTick в «Microsoft-Windows-DotNETRuntime»
    private const long GcKeyword = 0x1;
    private readonly Dictionary<string, long> bytes = [];
    private readonly Lock guard = new();
    private bool on;

    /// <summary>Включить или выключить подсчёт (вместе с профайлером).</summary>
    public void Turn(bool value)
    {
        on = value;
        if (!value)
            lock (guard) bytes.Clear();
    }

    protected override void OnEventSourceCreated(EventSource source)
    {
        if (source.Name == "Microsoft-Windows-DotNETRuntime")
            EnableEvents(source, EventLevel.Verbose, (EventKeywords)GcKeyword);
    }

    protected override void OnEventWritten(EventWrittenEventArgs e)
    {
        if (!on || e.EventId != AllocationTick || e.Payload is null)
            return;
        int nameAt = e.PayloadNames?.IndexOf("TypeName") ?? -1;
        int amountAt = e.PayloadNames?.IndexOf("AllocationAmount64") ?? -1;
        if (nameAt < 0)
            return;
        string type = e.Payload[nameAt] as string ?? "?";
        long amount = amountAt >= 0 && e.Payload[amountAt] is ulong big ? (long)big : 100_000;
        lock (guard)
            bytes[type] = bytes.GetValueOrDefault(type) + amount;
    }

    /// <summary>Самые «сорящие» типы с прошлого раза: [имя, КБ] по убыванию. Счёт после этого начинается заново.</summary>
    public object[] Take(int most = 8)
    {
        KeyValuePair<string, long>[] found;
        lock (guard)
        {
            found = [.. bytes];
            bytes.Clear();
        }
        return [.. found.OrderByDescending(p => p.Value).Take(most).Select(p => new object[] { Short(p.Key), p.Value / 1024 })];
    }

    /// <summary>Имя типа без длинных пространств имён: «System.Collections.Generic.List`1[…]» → «List`1[…]».</summary>
    private static string Short(string type)
    {
        int bracket = type.IndexOf('[');
        string head = bracket < 0 ? type : type[..bracket];
        string tail = bracket < 0 ? "" : type[bracket..];
        int dot = head.LastIndexOf('.');
        return (dot < 0 ? head : head[(dot + 1)..]) + tail;
    }
}
