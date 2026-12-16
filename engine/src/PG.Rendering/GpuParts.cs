using System.Threading.Channels;
using Stride.Core.Diagnostics;
using Stride.Core.Mathematics;
using Stride.Rendering;
using StrideProfiler = Stride.Core.Diagnostics.Profiler;

namespace PG.Rendering;

/// <summary>
/// Сколько видеокарта тратит на каждую часть кадра. Свои части Stride размечает сам (тени, непрозрачное, прозрачное,
/// эффекты), наши — через <see cref="Measure"/>. Видеокарта отвечает с опозданием на пару кадров: для средних это не важно.
/// Пока профайлер закрыт, ничего не меряется и не стоит.
/// </summary>
public sealed class GpuParts
{
    public const string Prefix = "gpu/";

    /// <summary>Части рисования на процессоре: «draw/RenderSystem.Prepare» — строки внутри «Рисование: процессор».</summary>
    public const string CpuPrefix = "draw/";

    public static readonly ProfilingKey Plasma = new("PG.Plasma"), Grass = new("PG.Grass"), Particles = new("PG.Particles"), Vfx = new("PG.Vfx"),
        Occlusion = new("PG.Occlusion"),
        Culling = new("PG.Culling"),
        Mirrors = new("PG.Mirrors"),
        Upscale = new("PG.Upscale"),
        Gizmos = new("PG.Gizmos"), FogRays = new("PG.FogRays");

    /// <summary>
    /// Что показывать: замеры Stride вложены друг в друга (кадр → рендерер → тени), поэтому берём только конечные части —
    /// их сумма не считает ничего дважды. total — весь кадр видеокарты, для вывода «упор в видеокарту или в процессор».
    /// </summary>
    private static readonly Dictionary<string, string> Shown = new()
    {
        ["GraphicsCompositor"] = "total", ["ShadowMapRenderer"] = "shadows", ["Compositing.Opaque"] = "opaque",
        ["Compositing.Transparent"] = "transparent", ["Compositing.MSAA Resolve"] = "msaa", ["PostProcessingEffects"] = "post",
        ["PG.Plasma"] = "plasma", ["PG.Grass"] = "grass", ["PG.Particles"] = "particles", ["PG.Vfx"] = "vfx", ["PG.Occlusion"] = "occlusion",
        ["PG.Culling"] = "culling", ["PG.Mirrors"] = "mirrors", ["PG.Upscale"] = "upscale", ["PG.Gizmos"] = "gizmos", ["PG.Depth"] = "depth", ["PG.FogRays"] = "fog",
    };

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Stride.Engine.ModelComponent, string> names = [];
    private static readonly Dictionary<(string Part, string Name), ProfilingKey> detailed = [];

    /// <summary>Профайлер открыт: стоит делить непрозрачное и тени на модели.</summary>
    public static bool Detailed { get; private set; }

    /// <summary>Как звать эту модель в профайлере: «непрозрачное → Pine_Tree_2».</summary>
    public static void Name(Stride.Engine.ModelComponent model, string name) => names.AddOrUpdate(model, name);

    public static string NameOf(RenderObject item) => item.Source is Stride.Engine.ModelComponent model && names.TryGetValue(model, out var name) ? name : "other";

    /// <summary>Замер одной модели внутри части part («opaque», «shadows»): ключ вида «PG.In/opaque/имя».</summary>
    public static ProfilingKey Inside(string part, string name) =>
        detailed.TryGetValue((part, name), out var key) ? key : detailed[(part, name)] = new ProfilingKey($"{Nested}{part}/{name}");

    private const string Nested = "PG.In/";

    private ChannelReader<ProfilingEvent>? events;
    private int mainThread;

    public bool On => events is not null;

    /// <summary>Замерить часть кадра на видеокарте: using (GpuParts.Measure(context, GpuParts.Grass)) { … }.</summary>
    public static QueryManager.Scope Measure(RenderDrawContext context, ProfilingKey key) => context.QueryManager.BeginProfile(Color4.White, key);

    public void Turn(bool on)
    {
        if (on == On) return;
        Detailed = on;
        if (on)
        {
            mainThread = Environment.CurrentManagedThreadId;
            StrideProfiler.EnableAll();
            events = StrideProfiler.Subscribe();
            return;
        }
        StrideProfiler.Unsubscribe(events!);
        StrideProfiler.DisableAll();
        events = null;
    }

    /// <summary>Пришедшие замеры видеокарты — в профайлер: «gpu/grass», «gpu/shadows», «gpu/total»…</summary>
    public void Collect(Action<string, double> add)
    {
        if (events is null) return;
        while (events.TryRead(out var e))
        {
            if (e.Type != ProfilingMessageType.End) continue;
            if (!e.IsGPUEvent())
            {
                // процессор: из чего состоит «Рисование» (её 16.12: 274 мс одной строкой — не понять, что резать).
                // Только два верхних уровня Stride: глубже — те же миллисекунды, посчитанные ещё раз
                // только главный поток: рабочие потоки (ThreadPool, Dispatcher) идут параллельно, их время к кадру не прибавляется
                if (e.ThreadId == mainThread && e.Key.Parent?.Parent is null && !e.Key.Name.StartsWith("PG.", StringComparison.Ordinal)
                    && !e.Key.Name.StartsWith("ThreadPool", StringComparison.Ordinal) && !e.Key.Name.StartsWith("Dispatcher", StringComparison.Ordinal))
                    add(CpuPrefix + e.Key.Name, e.ElapsedTime.TotalMilliseconds);
                continue;
            }
            if (Shown.TryGetValue(e.Key.Name, out var name))
                add(Prefix + name, e.ElapsedTime.TotalMilliseconds);
            else if (e.Key.Name.StartsWith(Nested, StringComparison.Ordinal))
                add(Prefix + e.Key.Name[Nested.Length..], e.ElapsedTime.TotalMilliseconds);
        }
    }
}
