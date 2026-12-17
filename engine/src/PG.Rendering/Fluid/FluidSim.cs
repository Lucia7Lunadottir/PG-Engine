using PG.Rendering.Views;
using Stride.Core.Mathematics;
using Stride.Engine;
using Stride.Graphics;
using Stride.Rendering;
using Stride.Rendering.ComputeEffect;
using Buffer = Stride.Graphics.Buffer;
using SVector4 = System.Numerics.Vector4;

namespace PG.Rendering.Fluid;

/// <summary>Поля шейдера PgShallow.</summary>
public static class PgShallowKeys
{
    public static readonly ValueParameterKey<Vector4> Pass = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> Grid = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> Box = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> Flow = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> Look = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> AxisX = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> AxisY = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> AxisZ = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> SolidCount = ParameterKeys.NewValue<Vector4>();
    public static readonly ObjectParameterKey<Buffer> Solids = ParameterKeys.NewObject<Buffer>();
    public static readonly ObjectParameterKey<Buffer> Water = ParameterKeys.NewObject<Buffer>();
    public static readonly ObjectParameterKey<Buffer> Pipes = ParameterKeys.NewObject<Buffer>();
    public static readonly ObjectParameterKey<Buffer> Foam = ParameterKeys.NewObject<Buffer>();
    public static readonly ObjectParameterKey<Texture> Surface = ParameterKeys.NewObject<Texture>();
    public static readonly ObjectParameterKey<Buffer> Spray = ParameterKeys.NewObject<Buffer>();
    public static readonly ObjectParameterKey<Buffer> SprayNext = ParameterKeys.NewObject<Buffer>();
    public static readonly ObjectParameterKey<Buffer> Particles = ParameterKeys.NewObject<Buffer>();
}

/// <summary>Что задано в компоненте Fluid — в единицах симуляции.</summary>
public sealed record FluidSetup(Vector3 Size, float Spacing, float Fill, bool Source, float SourceWidth, bool Outlet, Color3 Color, Color3 Foam, int Most);

/// <summary>
/// Вода в коробке (компонент Fluid; её 17.12: «вода слишком тяжёлая», выбран вариант А): мелкая вода на сетке — глубина и
/// дно в каждой клетке, вода течёт по «трубам» к соседу ниже (шейдер PgShallow — там шаги). Поверхность — FluidSurface по
/// карте уровня; брызги — лёгкие частицы без давления (с уступов — водопад, с быстрой воды — всплески), рисует ParticlePart.
/// Цена — от числа клеток: 4×4 м при клетке 0,1 м — 1600 клеток; у 3D-частиц (PBF, было до 17.12) работы было в сотни раз больше.
/// </summary>
public sealed class FluidSim : ParticlePart
{
    // шаг 1/60: волна бежит √(g·h) ≈ 3 м/с при глубине 1 м — за шаг меньше половины клетки 0,1 м. До 6 шагов за кадр: шаг дешёвый
    // (три прохода по клеткам), и вода идёт в своём времени до 10 кадров в секунду
    private const float StepTime = 1f / 60;
    private const int MostSteps = 6, Group = 64, MostSolids = 16;

    private readonly FluidSetup setup;
    private readonly Int2 grid;
    private readonly float cell;
    private readonly Buffer water, pipes, foam, spray, sprayNext, solids;
    private readonly SVector4[] solidRows = new SVector4[MostSolids * 2];
    private readonly FluidSurface surface;
    private readonly ComputeEffectShader?[] shaders = new ComputeEffectShader?[5];     // по одному на шаг: поля одного шейдера между запусками в кадре не обновляются
    private int solidCount, debugFrame;
    private Matrix place;
    private float pending, time;
    private bool broken;

    public FluidSim(GraphicsDevice device, Scene scene, FluidSetup setup, Material material)
        : base(device, scene, ParticleStyle.Billboard, Square(device), material)
    {
        this.setup = setup;
        cell = setup.Spacing;
        grid = new Int2(Math.Max(2, (int)MathF.Ceiling(setup.Size.X / cell)), Math.Max(2, (int)MathF.Ceiling(setup.Size.Z / cell)));
        var flags = BufferFlags.UnorderedAccess | BufferFlags.ShaderResource | BufferFlags.StructuredBuffer;
        // все — с нулями: без начальных данных в буфере мусор из памяти видеокарты
        water = Buffer.New(device, Start(), flags, GraphicsResourceUsage.Default);
        pipes = Buffer.New(device, new SVector4[grid.X * grid.Y], flags, GraphicsResourceUsage.Default);
        foam = Buffer.New(device, new float[grid.X * grid.Y], flags, GraphicsResourceUsage.Default);
        spray = Buffer.New(device, new SVector4[setup.Most * 2], flags, GraphicsResourceUsage.Default);
        sprayNext = Buffer.New(device, new uint[4], flags, GraphicsResourceUsage.Default);
        solids = Buffer.Structured.New<SVector4>(device, MostSolids * 2);
        surface = new FluidSurface(device, scene, setup.Size, grid, cell, setup.Color, setup.Foam);
    }

    /// <summary>Клеток по X и Z.</summary>
    public Int2 Cells => grid;

    /// <summary>Вода вначале: у края −X, до 45 % длины, глубиной Fill высоты коробки — как прорванная плотина, побежит волна.</summary>
    private SVector4[] Start()
    {
        var cells = new SVector4[grid.X * grid.Y];
        float depth = setup.Size.Y * setup.Fill;
        for (int z = 0; z < grid.Y; z++)
            for (int x = 0; x < grid.X * .45f; x++)
                cells[z * grid.X + x] = new SVector4(depth, 0, 0, 0);
        return cells;
    }

    /// <summary>Перед кадром: где коробка, сколько прошло, кто в воде.</summary>
    public void Step(in Matrix at, float delta, IReadOnlyList<Mover> movers)
    {
        place = at;
        time += Math.Max(0, delta);
        // не больше MostSteps за кадр: медленный кадр — вода чуть медленнее, но кадр не тяжелеет (иначе петля: меньше FPS → больше шагов)
        pending = Math.Min(pending + Math.Max(0, delta), MostSteps * StepTime);
        Solids(movers);
        Around(at.TranslationVector - setup.Size * .5f - new Vector3(2), at.TranslationVector + setup.Size * .5f + new Vector3(2));
        Shown = !broken;
        surface.Place(BoxToWorld(), !broken);
    }

    /// <summary>
    /// Предметы в воде (те же, что тревожат рябь: WaterView.Movers) — коробками в осях воды: поднимают дно, вода обтекает их
    /// и выталкивается, когда предмет входит. Земля и пол шире коробки не в счёт: дно у неё своё.
    /// </summary>
    private void Solids(IReadOnlyList<Mover> movers)
    {
        var toBox = BoxToWorld();
        toBox.Invert();
        solidCount = 0;
        foreach (var (_, feet, height, _, size) in movers)
        {
            if (solidCount == MostSolids) break;
            var middle = Vector3.TransformCoordinate(feet + new Vector3(0, height * .5f, 0), toBox);
            var half = new Vector3(size.X, height * .5f, size.Y);         // коробка в мире; у повёрнутой воды — приблизительно
            if (middle.X + half.X < 0 || middle.Z + half.Z < 0 || middle.Y + half.Y < 0 || middle.X - half.X > setup.Size.X ||
                middle.Z - half.Z > setup.Size.Z || middle.Y - half.Y > setup.Size.Y) continue;
            if (half.X * 2 > setup.Size.X * 1.5f && half.Z * 2 > setup.Size.Z * 1.5f) continue;
            solidRows[solidCount * 2] = new SVector4(middle.X, middle.Y, middle.Z, 0);
            solidRows[solidCount * 2 + 1] = new SVector4(half.X, half.Y, half.Z, 0);
            solidCount++;
        }
    }

    /// <summary>Угол коробки и её оси (без масштаба: размер задаёт Size).</summary>
    private Matrix BoxToWorld()
    {
        var (x, y, z) = (Vector3.Normalize(place.Row1.XYZ()), Vector3.Normalize(place.Row2.XYZ()), Vector3.Normalize(place.Row3.XYZ()));
        var corner = place.TranslationVector - (x * setup.Size.X + y * setup.Size.Y + z * setup.Size.Z) * .5f;
        return new Matrix(x.X, x.Y, x.Z, 0, y.X, y.Y, y.Z, 0, z.X, z.Y, z.Z, 0, corner.X, corner.Y, corner.Z, 1);
    }

    /// <summary>Сломанный шейдер воды не роняет движок: ошибка — в журнал («Консоль»), вода выключается до правки компонента.</summary>
    protected override void Fill(RenderDrawContext context)
    {
        if (broken) return;
        try
        {
            Simulate(context);
        }
        catch (Exception e) when (e is InvalidOperationException or AggregateException)
        {
            broken = true;
            Shown = false;
            Console.Error.WriteLine($"fluid: {e.InnerException?.Message ?? e.Message}");
        }
    }

    private void Simulate(RenderDrawContext context)
    {
        var commands = context.CommandList;
        var rows = Table(setup.Most);
        Orders.SetData(commands, (ReadOnlySpan<uint>)[(uint)Corners, (uint)setup.Most, 0, 0, 0]);
        solids.SetData(commands, (ReadOnlySpan<SVector4>)solidRows);
        int steps = (int)(pending / StepTime);
        pending -= steps * StepTime;
        for (int k = 0; k < shaders.Length; k++)
        {
            shaders[k] ??= new ComputeEffectShader(context.RenderContext) { ShaderSourceName = "PgShallow", ThreadNumbers = new Int3(Group, 1, 1) };
            Bind(shaders[k]!.Parameters, rows, k, k == 4 ? steps * StepTime : StepTime);
        }
        int cells = grid.X * grid.Y;
        using (GpuParts.Measure(context, GpuParts.Fluid))
        {
            for (int s = 0; s < steps; s++)
            {
                Run(context, 0, cells);
                Run(context, 1, cells);
                Run(context, 2, cells);
            }
            Run(context, 3, cells);
            Run(context, 4, setup.Most);
        }
        commands.ResourceBarrierTransition(surface.Map, BarrierLayout.ShaderResource);
        commands.ResourceBarrierTransition(Orders, BarrierLayout.IndirectArgument);
        commands.ResourceBarrierTransition(rows, BarrierLayout.ShaderResource);
        // PG_FLUID_DEBUG=1 — раз в 30 кадров в журнал: объём воды (должен держаться без источника и стока) и верх
        if (Environment.GetEnvironmentVariable("PG_FLUID_DEBUG") == "1" && debugFrame++ % 30 == 0)
        {
            var all = water.GetData<SVector4>(commands);
            float volume = all.Sum(c => c.X) * cell * cell;
            int bad = all.Count(c => !float.IsFinite(c.X));
            float meanX = volume > 0 ? all.Select((c, k) => c.X * (k % grid.X + .5f) * cell).Sum() * cell * cell / volume : 0;
            var drops = spray.GetData<SVector4>(commands);
            int flying = Enumerable.Range(0, setup.Most).Count(k => drops[k * 2].W > 0);
            Console.Error.WriteLine("FLUIDSOLIDS " + string.Join(" | ", Enumerable.Range(0, solidCount).Select(k => $"{solidRows[k * 2]:F2} ± {solidRows[k * 2 + 1]:F2}")));
            Console.Error.WriteLine($"FLUIDHIGH wetHigh={all.Count(c => c.Y > .5f && c.X > .004f)} high={all.Count(c => c.Y > .5f)} spray={flying} maxDepthHigh={all.Where(c => c.Y > .5f).DefaultIfEmpty().Max(c => c.X):F3}");
            Console.Error.WriteLine($"FLUID t={time:F1} volume={volume:F3} top={all.Max(c => c.X + c.Y):F2} deepest={all.Max(c => c.X):F2} meanX={meanX:F2} solids={solidCount} nan={bad}");
        }
    }

    private void Run(RenderDrawContext context, int pass, int threads)
    {
        var shader = shaders[pass]!;
        shader.ThreadGroupCounts = new Int3((threads + Group - 1) / Group, 1, 1);
        shader.Draw(context);
        foreach (var b in (Buffer[])[water, pipes, foam, spray, sprayNext]) context.CommandList.UnorderedAccessBarrier(b);
    }

    private void Bind(ParameterCollection to, Buffer rows, int pass, float dt)
    {
        var box = BoxToWorld();
        to.Set(PgShallowKeys.Pass, new Vector4(pass, dt, 0, 0));
        to.Set(PgShallowKeys.Grid, new Vector4(grid.X, grid.Y, cell, setup.Most));
        to.Set(PgShallowKeys.Box, new Vector4(setup.Size, time));
        // струя: метров воды в секунду на клетку у источника
        to.Set(PgShallowKeys.Flow, new Vector4(setup.Source ? 1 : 0, setup.SourceWidth, setup.Outlet ? 1 : 0, .15f));
        to.Set(PgShallowKeys.Look, new Vector4(setup.Foam.R, setup.Foam.G, setup.Foam.B, cell * 1.2f));
        to.Set(PgShallowKeys.AxisX, new Vector4(box.M11, box.M12, box.M13, box.M41));
        to.Set(PgShallowKeys.AxisY, new Vector4(box.M21, box.M22, box.M23, box.M42));
        to.Set(PgShallowKeys.AxisZ, new Vector4(box.M31, box.M32, box.M33, box.M43));
        to.Set(PgShallowKeys.SolidCount, new Vector4(solidCount, 0, 0, 0));
        to.Set(PgShallowKeys.Solids, solids);
        to.Set(PgShallowKeys.Water, water);
        to.Set(PgShallowKeys.Pipes, pipes);
        to.Set(PgShallowKeys.Foam, foam);
        to.Set(PgShallowKeys.Surface, surface.Map);
        to.Set(PgShallowKeys.Spray, spray);
        to.Set(PgShallowKeys.SprayNext, sprayNext);
        to.Set(PgShallowKeys.Particles, rows);
    }

    public override void Dispose()
    {
        base.Dispose();
        foreach (var b in (Buffer[])[water, pipes, foam, spray, sprayNext, solids]) b.Dispose();
        surface.Dispose();
    }
}
