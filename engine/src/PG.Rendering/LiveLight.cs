using PG.Core.Baking;
using Stride.Core.Mathematics;
using Stride.Graphics;
using Stride.Rendering;
using Stride.Rendering.ComputeEffect;
using Buffer = Stride.Graphics.Buffer;
using Row = System.Numerics.Vector4;

namespace PG.Rendering;

/// <summary>Поля шейдера PgLive.</summary>
public static class PgLiveKeys
{
    public static readonly ValueParameterKey<Vector4> Grid = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> Counts = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> Box = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> Cubes = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> Turn = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> Top = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> Horizon = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> Ground = ParameterKeys.NewValue<Vector4>();
    public static readonly ObjectParameterKey<Buffer> Cells = ParameterKeys.NewObject<Buffer>();
    public static readonly ObjectParameterKey<Buffer> Glows = ParameterKeys.NewObject<Buffer>();
    public static readonly ObjectParameterKey<Buffer> Lamps = ParameterKeys.NewObject<Buffer>();
    public static readonly ObjectParameterKey<Buffer> Probes = ParameterKeys.NewObject<Buffer>();
}

/// <summary>
/// Живой отражённый свет: сцена — цветные кубики, по ним видеокарта пускает лучи. За кадр обновляется только часть точек,
/// поэтому цена кадра всегда одна и та же, а свет догоняет перемены за доли секунды.
/// </summary>
public sealed class LiveLight(GraphicsDevice device, ProbeLight light)
{
    private const int GroupSize = 64, MostLamps = 32;
    // сколько нового берём за раз: меньше — ровнее, больше — быстрее. Пока что-то меняется — Fresh, дальше всё меньше, до Calm: иначе свет дрожал бы
    private const float Fresh = .15f, Calm = .02f, Slowing = 6f;

    private ComputeEffectShader? shader;
    private ProbeGrid grid;
    private ColorCells? cells;
    private Buffer? cellBuffer, glowBuffer, lampBuffer;
    private IReadOnlyList<BakeLamp> lamps = [];
    private readonly List<BakeLamp> lampsBefore = [];
    private readonly Row[] skyBefore = new Row[3];
    private long shownSince;                    // сколько точек обновлено с последней перемены
    private int frame, first, done, rays = 32, perFrame = 512;

    public bool On => cells is not null;

    /// <summary>Догонять перемены быстро, за несколько кадров: в редакторе они рисуются не подряд.</summary>
    public bool Quick { get; set; }

    /// <summary>Свет ещё меняется: нужны новые кадры.</summary>
    public bool Unsettled => On && shownSince < (long)grid.Count * QuickRounds;

    private const int QuickRounds = 16, QuickFrames = 2;         // сколько раз обойти все точки и за сколько кадров один обход
    private const float QuickFresh = .3f;

    public void Show(ProbeGrid where, ColorCells scene, int raysEach, int probesPerFrame)
    {
        bool same = On && where == grid;
        (grid, cells, rays, perFrame) = (where, scene, raysEach, probesPerFrame);
        cellBuffer = Buffer.Structured.New(device, scene.Cells);
        glowBuffer = Buffer.Structured.New(device, scene.Glows);
        shownSince = 0;
        if (!same) done = 0;        // первый круг — сразу, без плавности
    }

    public void Light(IReadOnlyList<BakeLamp> all) => lamps = all;

    /// <summary>Лампы или небо поменялись: свет снова должен догонять быстро.</summary>
    private void Watch()
    {
        if (lamps.SequenceEqual(lampsBefore) && light.Sky.SequenceEqual(skyBefore)) return;
        lampsBefore.Clear();
        lampsBefore.AddRange(lamps);
        for (int i = 0; i < skyBefore.Length; i++) skyBefore[i] = light.Sky[i];
        shownSince = 0;
    }

    private float Part() => done < grid.Count ? 1 : Math.Clamp(Slowing * grid.Count / Math.Max(1, shownSince), Calm, Quick ? QuickFresh : Fresh);

    public void Stop() => (cells, cellBuffer, glowBuffer) = (null, null, null);

    /// <summary>Один раз за кадр, перед рисованием.</summary>
    public void Run(RenderDrawContext context)
    {
        if (cells is not { } scene || light.Live(grid.Count) is not { } probes) return;
        Watch();
        var commands = context.CommandList;
        int count = Math.Min(Quick ? Math.Max(perFrame, grid.Count / QuickFrames + 1) : perFrame, grid.Count), known = Math.Min(MostLamps, lamps.Count);
        lampBuffer ??= Buffer.New<Row>(device, MostLamps * 3, BufferFlags.ShaderResource | BufferFlags.StructuredBuffer, GraphicsResourceUsage.Dynamic);
        Span<Row> rows = stackalloc Row[MostLamps * 3];
        for (int i = 0; i < known; i++)
        {
            var l = lamps[i];
            (rows[i * 3], rows[i * 3 + 1], rows[i * 3 + 2]) = (new Row(l.Place, Math.Max(0, l.Range)), new Row(l.Way, l.CosOuter), new Row(l.Color, l.CosInner));
        }
        lampBuffer.SetData(commands, (ReadOnlySpan<Row>)rows);
        shader ??= new ComputeEffectShader(context.RenderContext) { ShaderSourceName = "PgLive", ThreadNumbers = new Int3(GroupSize, 1, 1) };
        var to = shader.Parameters;
        to.Set(PgLiveKeys.Grid, new Vector4(grid.Start.ToStride(), grid.Step));
        to.Set(PgLiveKeys.Counts, new Vector4(grid.X, grid.Y, grid.Z, rays));
        to.Set(PgLiveKeys.Box, new Vector4(scene.Start.ToStride(), scene.Size));
        to.Set(PgLiveKeys.Cubes, new Vector4(scene.X, scene.Y, scene.Z, known));
        to.Set(PgLiveKeys.Turn, new Vector4(frame++ % 4096, first, Part(), 0));
        var sky = light.Sky;
        to.Set(PgLiveKeys.Top, Dim(sky[0]));
        to.Set(PgLiveKeys.Horizon, Dim(sky[1]));
        to.Set(PgLiveKeys.Ground, Dim(sky[2]));
        to.Set(PgLiveKeys.Cells, cellBuffer!);
        to.Set(PgLiveKeys.Glows, glowBuffer!);
        to.Set(PgLiveKeys.Lamps, lampBuffer);
        to.Set(PgLiveKeys.Probes, probes);
        int groups = (count + GroupSize - 1) / GroupSize;
        shader.ThreadGroupCounts = new Int3(groups, 1, 1);
        shader.Draw(context);
        commands.ResourceBarrierTransition(probes, BarrierLayout.ShaderResource);
        first = (first + groups * GroupSize) % grid.Count;
        shownSince += groups * GroupSize;
        done = Math.Min(grid.Count, done + groups * GroupSize);
    }

    private static Vector4 Dim(Row c) => new(c.X * Views.SkyView.LightPower, c.Y * Views.SkyView.LightPower, c.Z * Views.SkyView.LightPower, 0);
}
