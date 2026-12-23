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
        Temporal = new("PG.Temporal"),
        MotionBlur = new("PG.MotionBlur"),
        Sky = new("PG.Sky"),
        Clouds = new("PG.Clouds"),
        Gizmos = new("PG.Gizmos"), FogRays = new("PG.FogRays"), Water = new("PG.Water"), Fluid = new("PG.Fluid");

    /// <summary>
    /// Что показывать: замеры Stride вложены друг в друга (кадр → рендерер → тени), поэтому берём только конечные части —
    /// их сумма не считает ничего дважды. total — весь кадр видеокарты, для вывода «упор в видеокарту или в процессор».
    /// </summary>
    private static readonly Dictionary<string, string> Shown = new()
    {
        ["GraphicsCompositor"] = "total", ["ShadowMapRenderer"] = "shadows", ["Compositing.Opaque"] = "opaque",
        ["Compositing.Transparent"] = "transparent", ["Compositing.MSAA Resolve"] = "msaa", ["PostProcessingEffects"] = "post",
        ["PG.Plasma"] = "plasma", ["PG.Grass"] = "grass", ["PG.Particles"] = "particles", ["PG.Vfx"] = "vfx", ["PG.Occlusion"] = "occlusion",
        ["PG.Culling"] = "culling", ["PG.Mirrors"] = "mirrors", ["PG.Upscale"] = "upscale", ["PG.Temporal"] = "taa", ["PG.MotionBlur"] = "motion blur", ["PG.Sky"] = "sky", ["PG.Clouds"] = "clouds", ["PG.Gizmos"] = "gizmos", ["PG.Depth"] = "depth", ["PG.FogRays"] = "fog", ["PG.Water"] = "water", ["PG.Fluid"] = "fluid",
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
            try
            {
                EnableShown();
            }
            catch (Exception e)            // профайлер не должен ронять игру (её 16.12: «при открытии профайлера Play закрывается»)
            {
                Console.Error.WriteLine($"profiler: {e.Message}; measuring everything instead");
                StrideProfiler.EnableAll();
            }
            events = StrideProfiler.Subscribe();
            return;
        }
        foreach (var key in enabled) StrideProfiler.Disable(key);
        enabled.Clear();
        StrideProfiler.Unsubscribe(events!);
        StrideProfiler.DisableAll();
        events = null;
    }

    private readonly HashSet<ProfilingKey> enabled = [];
    private int sinceScan;

    /// <summary>
    /// Включить только то, что профайлер показывает: два верхних уровня Stride, части видеокарты из Shown и наши PG.*.
    /// Раньше включалось всё (EnableAll): каждая мелкая часть рисования на каждом потоке писала событие — 28 МБ мусора
    /// ProfilingEvent[] за отчёт и лишние миллисекунды в тех самых цифрах, по которым ищем ошибки (её 16.12).
    /// Ключи Stride — статические поля; вложенные заводятся по ходу и висят в Children родителя: их подбираем обходом.
    /// </summary>
    private void EnableShown()
    {
        roots ??= FindRoots();
        foreach (var key in roots) Visit(key, 0);
        if (Living?.Invoke() is { } living)          // ключи экземпляров (GraphicsCompositor, PostProcessingEffects): заводятся в конструкторе
            foreach (var key in InstanceKeys(living)) Walk(key);
        foreach (var key in detailed.Values) Walk(key);
    }

    private static List<ProfilingKey>? roots;

    /// <summary>С чего начинать поиск ключей экземпляров: композитор кадра (его даёт HostGame).</summary>
    public static Func<object?>? Living { get; set; }

    /// <summary>Ключи в полях живых объектов рисования Stride и наших: вниз по полям и спискам, без повторов, неглубоко.</summary>
    private static List<ProfilingKey> InstanceKeys(object start)
    {
        var found = new List<ProfilingKey>();
        var seen = new HashSet<object>(ReferenceEqualityComparer.Instance);
        void Look(object? o, int depth)
        {
            if (o is null || depth > 6 || o is string || o.GetType().IsPrimitive || !seen.Add(o)) return;
            if (o is ProfilingKey key)
            {
                found.Add(key);
                return;
            }
            var ns = o.GetType().Namespace ?? "";
            if (o is System.Collections.IEnumerable list && o is not System.Collections.IDictionary)
            {
                int n = 0;
                foreach (var item in list)
                    if (++n > 256 || item is null || !(item.GetType().Namespace ?? "").StartsWith("Stride.Rendering", StringComparison.Ordinal) && item is not ProfilingKey && !(item.GetType().Namespace ?? "").StartsWith("PG", StringComparison.Ordinal)) break;
                    else Look(item, depth + 1);
                return;
            }
            if (!ns.StartsWith("Stride.Rendering", StringComparison.Ordinal) && !ns.StartsWith("PG", StringComparison.Ordinal)) return;
            for (var type = o.GetType(); type is not null && type != typeof(object); type = type.BaseType)
                foreach (var field in type.GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly))
                {
                    if (field.FieldType.IsValueType && field.FieldType != typeof(ProfilingKey)) continue;
                    object? value;
                    try { value = field.GetValue(o); }
                    catch (Exception e) when (e is FieldAccessException or NotSupportedException or ArgumentException) { continue; }
                    Look(value, depth + 1);
                }
        }
        try { Look(start, 0); }
        catch (Exception e) when (e is InvalidOperationException or FileNotFoundException or TypeLoadException) { }        // список поменялся на ходу
        return found;
    }

    private static object? Value(System.Reflection.FieldInfo field)
    {
        try { return field.GetValue(null); }
        catch (Exception e) when (e is TypeInitializationException or NotSupportedException or InvalidOperationException) { return null; }
    }

    /// <summary>Верхние ключи Stride и наши — один раз, отражением: это долго, на каждом обходе нельзя.</summary>
    private static List<ProfilingKey> FindRoots()
    {
        var found = new HashSet<ProfilingKey>();
        foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            string name = assembly.GetName().Name ?? "";
            if (!name.StartsWith("Stride", StringComparison.Ordinal) && !name.StartsWith("PG", StringComparison.Ordinal)) continue;
            Type[] types;
            try { types = assembly.GetTypes(); }
            catch (System.Reflection.ReflectionTypeLoadException e) { types = [.. e.Types.OfType<Type>()]; }
            foreach (var type in types)
            {
                try                 // тип может ссылаться на сборку, которой нет (ImageSharp у Stride): такой пропустить
                {
                    if (type.ContainsGenericParameters) continue;
                    foreach (var field in type.GetFields(System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic))
                        if (field.FieldType == typeof(ProfilingKey) && Value(field) is ProfilingKey key)
                        {
                            var top = key;
                            while (top.Parent is not null) top = top.Parent;
                            found.Add(top);
                        }
                }
                catch (Exception e) when (e is FileNotFoundException or FileLoadException or TypeLoadException or BadImageFormatException or NotSupportedException) { }
            }
        }
        return [.. found];
    }

    private void Walk(ProfilingKey key)
    {
        for (var root = key; root is not null; root = root.Parent) key = root;      // с самого верха: дети вешаются на родителя
        Visit(key, 0);
    }

    private void Visit(ProfilingKey key, int depth)
    {
        bool shown = depth <= 1 || Shown.ContainsKey(key.Name) || key.Name.StartsWith("PG.", StringComparison.Ordinal);
        if (shown && enabled.Add(key)) StrideProfiler.Enable(key);
        List<ProfilingKey> children;
        lock (key.Children) children = [.. key.Children];
        foreach (var child in children) Visit(child, depth + 1);
    }

    /// <summary>Пришедшие замеры видеокарты — в профайлер: «gpu/grass», «gpu/shadows», «gpu/total»…</summary>
    public void Collect(Action<string, double> add)
    {
        if (events is null) return;
        if (++sinceScan >= 120)             // новые вложенные ключи (непрозрачное, тени у новых видов) заводятся по ходу
        {
            sinceScan = 0;
            try { EnableShown(); }
            catch (Exception e) { Console.Error.WriteLine($"profiler: {e.Message}"); }
        }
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
