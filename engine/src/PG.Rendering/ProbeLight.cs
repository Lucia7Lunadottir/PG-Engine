using PG.Core.Baking;
using Stride.Core.Storage;
using Stride.Graphics;
using Stride.Rendering;
using Buffer = Stride.Graphics.Buffer;
using Vector4 = System.Numerics.Vector4;
using Vector2 = Stride.Core.Mathematics.Vector2;

namespace PG.Rendering;

/// <summary>
/// Отражённый свет в памяти видеокарты: его читает шейдер LightSimpleAmbient, а живой (Plasma) пишет PgLive.
/// Строки: 0 — сколько слоёв и сила, откуда начинается туман; 1 — цвет тумана и густота (0 — тумана нет); 2…4 — небо: верх (w — есть ли), горизонт, земля; с 5 — по три на слой: начало и шаг,
/// число точек и первая строка, первый узел решётки. Дальше сами точки, по четыре строки: красный, зелёный, синий и узел, чей это свет, с возрастом точки.
/// </summary>
/// <summary>Запечённая коробка света: сетка, её точки и сила.</summary>
public sealed record BakedBox(ProbeGrid Grid, Probe[] Probes, float Strength);

public sealed class ProbeLight(GraphicsDevice device)
{
    /// <summary>Сколько запечённых коробок светят сразу; лишние (самые большие) ждут.</summary>
    public const int MostBoxes = 6;

    public const int RowsPerProbe = 4;

    /// <summary>Сколько зон света и темноты (LightZone) применяет шейдер сразу; по столько строк на зону.</summary>
    public const int MostZones = 8, RowsPerZone = 6;

    /// <summary>Вторая таблица, по две строки на точку: свободно до стены по +X+Y+Z и −X−Y−Z (w = 1 — известно). Её пишет свет по кластерам.</summary>
    public const int SightPerProbe = 2;
    // номера строк повторены в шейдерах PgLive, LightSimpleAmbient и MaterialSurfacePixelStageCompositor: меняешь — меняй и там
    private const int SkyRow = 2, VolumeRow = 5, AlbedoRow = 6, LayerRow = 7, RowsPerLayer = 3;      // коробок больше, чем слоёв живого света (Cascades.Levels)
    // зоны света — за коробками, строка 25 (повторена в MaterialSurfacePixelStageCompositor); пустая зона — вид 0, на ней шейдер останавливается
    private const int ZoneRow = LayerRow + MostBoxes * RowsPerLayer, Head = ZoneRow + MostZones * RowsPerZone;

    private readonly Vector4[] sky = new Vector4[3];
    private Cascade[] layers = [];
    private IReadOnlyList<BakedBox>? baked;
    private float power;
    private Vector4 fog;
    private float fogStart;
    private Vector4 volume, albedo;
    private Buffer? buffer, sight;
    private bool headChanged;
    private readonly System.Collections.Concurrent.ConcurrentQueue<(Cascade[] Plan, int Layer, Vector4[] Rows, Vector4[]? Sight)> written = new();

    /// <summary>Без отражённого света шейдер берёт обычный свет неба.</summary>
    public Buffer Buffer => buffer ??= Make();

    /// <summary>Свободно ли до стены у каждой точки; нули — неизвестно, и шейдер верит точке как прежде.</summary>
    public Buffer Sight => sight ??= Buffer.Structured.New(device, new Vector4[Math.Max(1, layers.Sum(c => c.Count)) * SightPerProbe], true);

    /// <summary>Сколько раз буфер заводили заново. Свет, записанный раньше, пропал: кто пишет его сам (кластеры) — пишет снова.</summary>
    public int Generation { get; private set; }

    private void Drop()
    {
        Generation++;
        Freed.Swap(ref buffer, null);
        Freed.Swap(ref sight, null);
    }

    public IReadOnlyList<Vector4> Sky => sky;

    /// <summary>Слои точек; пусто — отражённого света нет.</summary>
    public IReadOnlyList<Cascade> Layers => layers;

    /// <summary>С какой строки лежат точки слоя.</summary>
    public int RowOf(int layer) => Head + layers.Take(layer).Sum(c => c.Count) * RowsPerProbe;

    /// <summary>Запечённый свет: коробки по порядку, первая главнее там, где они пересекаются.</summary>
    public void Show(IReadOnlyList<BakedBox> boxes)
    {
        var shown = boxes.Take(MostBoxes).ToList();
        (layers, baked, power) = ([.. shown.Select(box => Cascade.Still(box.Grid))], shown, 1);
        Drop();
    }

    /// <summary>Живой свет. Слои только переехали — он не мигает, а продолжается.</summary>
    public void ShowLive(Cascade[] plan, float strength)
    {
        bool same = baked is null && plan.Length == layers.Length && plan.Zip(layers).All(p => p.First.SameLattice(p.Second));
        if (!same) Drop();
        else if (!plan.SequenceEqual(layers) || power != strength) headChanged = true;
        (layers, baked, power) = (plan, null, strength);
    }

    public void Clear()
    {
        (layers, baked) = ([], null);
        Drop();
    }

    /// <summary>Какое небо отражать. Цвета линейные.</summary>
    public void ShowSky(System.Numerics.Vector3 top, System.Numerics.Vector3 horizon, System.Numerics.Vector3 ground)
    {
        (sky[0], sky[1], sky[2]) = (new Vector4(top, 1), new Vector4(horizon, 1), new Vector4(ground, 1));
        headChanged = true;
    }

    /// <summary>Туман: цвет линейный, уже с поправкой на темноту вокруг. density 0 — тумана нет.</summary>
    /// <summary>rays — свет в тумане: сила, вытянутость к свету (−1…1), до скольких метров, сколько шагов; нули — лучей нет.</summary>
    /// <summary>tint — цвет самого тумана: им окрашен свет источников в нём, как Albedo у тумана.</summary>
    public void ShowFog(System.Numerics.Vector3 color, float density, float start, Vector4 rays = default, System.Numerics.Vector3 tint = default)
    {
        var next = new Vector4(color, density);
        var paint = new Vector4(tint, 0);
        if (next == fog && start == fogStart && rays == volume && paint == albedo) return;
        (fog, fogStart, volume, albedo, headChanged) = (next, start, rays, paint, true);
    }

    /// <summary>
    /// Камера под водой (FogView.Underwater): всё ниже поверхности level получает каустику — бегущие блики от волн сверху
    /// (MaterialSurfacePixelStageCompositor). null — над водой, бликов нет.
    /// </summary>
    public void ShowUnderwater(float? level, Vector2 middle = default, Vector2 half = default)
    {
        // строка 0.w: 0 — над водой; иначе 1 + половины бокса по X и Z (шагом 0,5 м, по 12 бит) — туман только внутри бокса
        float flag = level is null ? 0 : 1 + MathF.Round(Math.Clamp(half.X, 0, 2000) * 2) * 4096 + MathF.Round(Math.Clamp(half.Y, 0, 2000) * 2);
        float at = level ?? 0;
        if (flag == underFlag && at == underLevel && middle == underMiddle) return;
        (underFlag, underLevel, underMiddle, headChanged) = (flag, at, middle, true);
    }

    /// <summary>Зоны света и темноты: по <see cref="RowsPerZone"/> строк (LightZoneView), не больше <see cref="MostZones"/>.</summary>
    public void ShowZones(Vector4[] rows)
    {
        var next = rows.Length > MostZones * RowsPerZone ? rows[..(MostZones * RowsPerZone)] : rows;
        if (next.AsSpan().SequenceEqual(zoneRows)) return;
        (zoneRows, headChanged) = (next, true);
    }

    private Vector4[] zoneRows = [];

    private float underFlag, underLevel;
    private Vector2 underMiddle;

    /// <summary>
    /// Точки слоя layer, посчитанные процессором (свет по кластерам): по RowsPerProbe строк на точку, в порядке памяти слоя.
    /// plan — для каких слоёв считали: решётка с тех пор другая — строки уже не к месту, их не пишем.
    /// </summary>
    public void Write(Cascade[] plan, int layer, Vector4[] rows, Vector4[]? sightRows = null) => written.Enqueue((plan, layer, rows, sightRows));

    /// <summary>
    /// Запас массивов для строк: отправили строки видеокарте — массивы возвращаются сюда, и следующий пересчёт света берёт их же
    /// (ProbeRows.Stock). После <see cref="Write"/> массив принадлежит ProbeLight: писать в него и читать его больше нельзя.
    /// </summary>
    public PG.Core.Baking.ArrayStock<Vector4> Spare { get; } = new(16);

    private void Return((Cascade[] Plan, int Layer, Vector4[] Rows, Vector4[]? Sight) job)
    {
        Spare.Give(job.Rows);
        if (job.Sight is { } seen) Spare.Give(seen);
    }

    /// <summary>Перед кадром: отправить видеокарте перемены. Сами точки при этом остаются.</summary>
    public void Upload(CommandList commands)
    {
        while (written.TryDequeue(out var job))
        {
            // слои сдвинулись, но решётка та же — строки годятся: у каждой своя клетка, чужую шейдер не возьмёт. Выбрасывали — и в
            // полёте свет не доходил никогда, а считался без конца (12.12)
            if (job.Layer >= layers.Length || job.Layer >= job.Plan.Length || !job.Plan[job.Layer].SameLattice(layers[job.Layer]))
            {
                Return(job);
                continue;
            }
            var into = Buffer;          // ещё нет — заводим сейчас: иначе первый свет пропал бы
            into.SetData(commands, (ReadOnlySpan<Vector4>)job.Rows, RowOf(job.Layer) * System.Runtime.CompilerServices.Unsafe.SizeOf<Vector4>());
            commands.ResourceBarrierTransition(into, BarrierLayout.ShaderResource);
            if (job.Sight is { } seen)
            {
                int first = layers.Take(job.Layer).Sum(c => c.Count) * SightPerProbe;
                Sight.SetData(commands, (ReadOnlySpan<Vector4>)seen, first * System.Runtime.CompilerServices.Unsafe.SizeOf<Vector4>());
                commands.ResourceBarrierTransition(Sight, BarrierLayout.ShaderResource);
            }
            Return(job);
        }
        if (headChanged && buffer is not null)
        {
            var head = new Vector4[Head];
            Describe(head);
            buffer.SetData(commands, head);
            commands.ResourceBarrierTransition(buffer, BarrierLayout.ShaderResource);
        }
        headChanged = false;
    }

    private void Describe(Vector4[] rows)
    {
        rows[0] = new Vector4(layers.Length, power, fogStart, underFlag);
        rows[1] = fog;
        zoneRows.CopyTo(rows, ZoneRow);         // остальные строки зон — нули: вид 0, «зон дальше нет»
        rows[VolumeRow] = volume;
        rows[AlbedoRow] = new Vector4(albedo.X, albedo.Y, albedo.Z, underLevel);
        sky.CopyTo(rows, SkyRow);
        (rows[SkyRow + 1].W, rows[SkyRow + 2].W) = (underMiddle.X, underMiddle.Y);     // середина бокса воды (w у неба не читают)
        for (int i = 0; i < layers.Length; i++)
        {
            var c = layers[i];
            int at = LayerRow + i * RowsPerLayer;
            // w третьей строки: 1 — запечённая коробка, она не едет за глазом и не тает вдали от него (шейдер LightSimpleAmbient)
            (rows[at], rows[at + 1], rows[at + 2]) = (new Vector4(c.Start, c.Step), new Vector4(c.X, c.Y, c.Z, RowOf(i)), new Vector4(c.FirstX, c.FirstY, c.FirstZ, baked is null ? 0 : 1));
        }
    }

    private Buffer Make()
    {
        var rows = new Vector4[Head + Math.Max(1, layers.Sum(c => c.Count)) * RowsPerProbe];
        Describe(rows);
        for (int box = 0; box < (baked?.Count ?? 0); box++)
        {
            var (c, probes, strength) = (layers[box], baked![box].Probes, baked[box].Strength);
            for (int i = 0; i < Math.Min(probes.Length, c.Count); i++)
            {
                int at = RowOf(box) + i * RowsPerProbe;
                var probe = probes[i];
                (rows[at], rows[at + 1], rows[at + 2]) = (probe.R * strength, probe.G * strength, probe.B * strength);
                rows[at + 3] = new Vector4(i % c.X, i / c.X % c.Y, i / c.X / c.Y, 1000);
            }
        }
        headChanged = false;
        return Buffer.Structured.New(device, rows, true);
    }
}

/// <summary>Отдаёт отражённый свет каждому, кого рисуют.</summary>
public sealed class ProbeLightFeature(ProbeLight light, LiveLight live) : SubRenderFeature
{
    private LogicalGroupReference group;

    protected override void InitializeCore() => group = ((RootEffectRenderFeature)RootRenderFeature).CreateViewLogicalGroup("PgBaked");

    /// <summary>Для профайлера: виды этого кадра и сколько объектов в каждом («Main 120, Shadow×4 300»). Пишется посреди кадра: потом Stride список очищает.</summary>
    public static string Views { get; private set; } = "";

    /// <summary>Для профайлера: кто бросает тень — имя объекта, сколько раз во всех каскадах и треугольников одной копии (17.12).</summary>
    private string ShadowCasters()
    {
        var all = RenderSystem.Views.Where(v => v is Stride.Rendering.Shadows.ShadowMapRenderView).SelectMany(v => v.RenderObjects)
            .OfType<RenderMesh>().Where(m => m.IsShadowCaster).GroupBy(m => (m.Source as Stride.Engine.ModelComponent)?.Entity?.Name ?? "?")
            .Select(g => (Name: g.Key, Count: g.Count(), Tris: g.Sum(m => m.ActiveMeshDraw?.DrawCount ?? 0) / 3))
            .OrderByDescending(x => x.Tris).Take(8);
        return "; тень: " + string.Join(", ", all.Select(x => $"{x.Name}×{x.Count} {x.Tris}"));
    }

    public override void Prepare(RenderDrawContext context)
    {
        if (PG.Rendering.GpuParts.Detailed)
            Views = string.Join(", ", RenderSystem.Views.GroupBy(v => v.GetType().Name.Replace("RenderView", "") is { Length: > 0 } n ? n : "Main")
                .Select(g => $"{g.Key}×{g.Count()} {g.Sum(v => v.RenderObjects.Count)}"))
                + " [" + string.Join(" ", RenderSystem.Views.Select(v => (Mirrors.SidePass.AllViews.Contains(v) ? "отр" : "") + v.RenderObjects.Count)) + "]"
                + ShadowCasters();
        light.Upload(context.CommandList);
        live.Run(context);
        foreach (var view in RenderSystem.Views)
            foreach (var layout in view.Features[RootRenderFeature.Index].Layouts)
            {
                var place = layout.GetLogicalGroup(group);
                if (place.Hash == ObjectId.Empty) continue;
                layout.Entries[view.Index].Resources.DescriptorSet.SetShaderResourceView(place.DescriptorSlotStart, light.Buffer);
                layout.Entries[view.Index].Resources.DescriptorSet.SetShaderResourceView(place.DescriptorSlotStart + 1, light.Sight);      // PgSight — второй в PgProbeData
            }
    }
}
