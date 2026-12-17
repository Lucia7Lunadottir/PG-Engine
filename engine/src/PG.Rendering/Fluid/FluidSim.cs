using PG.Rendering.Animation;
using PG.Rendering.Views;
using Stride.Core.Mathematics;
using Stride.Engine;
using Stride.Graphics;
using Stride.Rendering;
using Stride.Rendering.ComputeEffect;
using Buffer = Stride.Graphics.Buffer;
using SVector4 = System.Numerics.Vector4;

namespace PG.Rendering.Fluid;

/// <summary>Поля шейдера PgFluid.</summary>
public static class PgFluidKeys
{
    public static readonly ValueParameterKey<Vector4> Pass = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> Box = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> Cells = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> Step = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> Kern = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> Flow = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> Spawn = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> Look = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> Froth = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> AxisX = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> AxisY = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> AxisZ = ParameterKeys.NewValue<Vector4>();
    public static readonly ObjectParameterKey<Buffer> Places = ParameterKeys.NewObject<Buffer>();
    public static readonly ObjectParameterKey<Buffer> Speeds = ParameterKeys.NewObject<Buffer>();
    public static readonly ObjectParameterKey<Buffer> Guesses = ParameterKeys.NewObject<Buffer>();
    public static readonly ObjectParameterKey<Buffer> Moved = ParameterKeys.NewObject<Buffer>();
    public static readonly ObjectParameterKey<Buffer> Lambdas = ParameterKeys.NewObject<Buffer>();
    public static readonly ObjectParameterKey<Buffer> Counts = ParameterKeys.NewObject<Buffer>();
    public static readonly ObjectParameterKey<Buffer> Lists = ParameterKeys.NewObject<Buffer>();
    public static readonly ObjectParameterKey<Buffer> Particles = ParameterKeys.NewObject<Buffer>();
    public static readonly ObjectParameterKey<Buffer> Solids = ParameterKeys.NewObject<Buffer>();
    public static readonly ValueParameterKey<Vector4> SolidCount = ParameterKeys.NewValue<Vector4>();
    public static readonly ObjectParameterKey<Buffer> Free = ParameterKeys.NewObject<Buffer>();
    public static readonly ObjectParameterKey<Buffer> Tops = ParameterKeys.NewObject<Buffer>();
    public static readonly ObjectParameterKey<Texture> Surface = ParameterKeys.NewObject<Texture>();
    public static readonly ValueParameterKey<Vector4> Columns = ParameterKeys.NewValue<Vector4>();
}

/// <summary>Что задано в компоненте Fluid — в единицах симуляции.</summary>
public sealed record FluidSetup(Vector3 Size, float Spacing, float Fill, bool Source, float SourceWidth, bool Outlet, Color3 Color, Color3 Foam, int Most);

/// <summary>
/// Вода в коробке на видеокарте (компонент Fluid; шейдер PgFluid — там шаги): частицы-капли и несжимаемость по плотности.
/// Каждый кадр — до <see cref="MostSteps"/> подшагов по 1/120 с (до 20 кадров в секунду вода идёт в своём времени; с 1/60 капли слипались — проверено 17.12), в каждом <see cref="Iterations"/> поправок плотности.
/// Рисуется готовым показом частиц (ParticlePart): таблица «4 строки на каплю» пишется последним шагом.
/// </summary>
public sealed class FluidSim : ParticlePart
{
    private const float StepTime = 1f / 120;
    private const int MostSteps = 6, Iterations = 3, Group = 64, PerCell = 64;       // в клетке в покое ~8 капель; при 24 лишних не видели, и они слипались дальше (водопад 17.12)
    private const float Spread = 2f;                    // радиус ядра h — столько расстояний между каплями

    private readonly FluidSetup setup;
    private readonly float h, rest, softness;
    private readonly Int3 cells;
    private readonly Buffer places, speeds, guesses, moved, lambdas, counts, lists;
    private readonly FluidSurface surface;
    private readonly ComputeEffectShader?[] shaders = new ComputeEffectShader?[12];      // по одному на шаг: поля одного шейдера между запусками в кадре не обновляются
    private Matrix place;
    private float pending, time, layersDue;
    private readonly int alive, perX, perZ;
    private int layers;
    private readonly Buffer free, solids;
    private readonly SVector4[] solidRows = new SVector4[MostSolids * 2];
    private int solidCount;
    private const int MostSolids = 16;

    public FluidSim(GraphicsDevice device, Scene scene, FluidSetup setup, Material material)
        : base(device, scene, ParticleStyle.Billboard, Square(device), material)
    {
        this.setup = setup;
        h = setup.Spacing * Spread;
        cells = new Int3(Math.Max(1, (int)MathF.Ceiling(setup.Size.X / h)), Math.Max(1, (int)MathF.Ceiling(setup.Size.Y / h)), Math.Max(1, (int)MathF.Ceiling(setup.Size.Z / h)));
        (rest, softness) = Rest(setup.Spacing, h);
        var start = Start(setup);
        alive = setup.Most;           // видеокарта считает все места: мёртвые (w = 0) пропускает; кто жив, знает только она
        perX = Math.Max(1, (int)MathF.Round(setup.SourceWidth * .5f / setup.Spacing));
        perZ = Math.Max(1, (int)MathF.Round(setup.SourceWidth / setup.Spacing));
        var flags = BufferFlags.UnorderedAccess | BufferFlags.ShaderResource | BufferFlags.StructuredBuffer;
        var initial = new SVector4[setup.Most];
        start.CopyTo(initial, 0);
        places = Buffer.New(device, initial, flags, GraphicsResourceUsage.Default);
        // все — с нулями: без начальных данных в буфере мусор из памяти видеокарты, капли разлетались с первого шага (17.12)
        speeds = Buffer.New(device, new SVector4[setup.Most], flags, GraphicsResourceUsage.Default);
        guesses = Buffer.New(device, initial, flags, GraphicsResourceUsage.Default);
        moved = Buffer.New(device, new SVector4[setup.Most], flags, GraphicsResourceUsage.Default);
        lambdas = Buffer.New(device, new float[setup.Most], flags, GraphicsResourceUsage.Default);
        counts = Buffer.New(device, new uint[cells.X * cells.Y * cells.Z], flags, GraphicsResourceUsage.Default);
        lists = Buffer.New(device, new uint[cells.X * cells.Y * cells.Z * PerCell], flags, GraphicsResourceUsage.Default);
        var counters = new uint[setup.Most + 4];
        counters[2] = (uint)start.Length;
        free = Buffer.New(device, counters, flags, GraphicsResourceUsage.Default);
        solids = Buffer.Structured.New<SVector4>(device, MostSolids * 2);
        surface = new FluidSurface(device, scene, setup.Size, setup.Spacing * 1.5f, setup.Color, setup.Foam);
    }

    /// <summary>Сколько капель сейчас: для профайлера и проверок.</summary>
    public int Alive => alive;

    /// <summary>
    /// Плотность покоя ρ0 и мягкость λ: как у капли внутри ровной решётки с этим шагом. Считается тем же ядром, что в шейдере,
    /// поэтому вода в покое не сжимается и не разлетается; мягкость — доля типичного знаменателя λ (её мало — дрожит, много — сжимается).
    /// </summary>
    private static (float Density, float Softness) Rest(float spacing, float h)
    {
        float poly = 315f / (64 * MathF.PI * MathF.Pow(h, 9)), spiky = -45f / (MathF.PI * MathF.Pow(h, 6));
        float density = 0, grads = 0;
        int reach = (int)MathF.Ceiling(h / spacing);
        for (int z = -reach; z <= reach; z++)
        for (int y = -reach; y <= reach; y++)
        for (int x = -reach; x <= reach; x++)
        {
            var d = new Vector3(x, y, z) * spacing;
            float r2 = d.LengthSquared(), r = MathF.Sqrt(r2);
            if (r2 >= h * h) continue;
            density += poly * MathF.Pow(h * h - r2, 3);
            if (r > 1e-6f) grads += MathF.Pow(spiky * (h - r) * (h - r), 2);
        }
        return (density, .01f * grads / (density * density));
    }

    /// <summary>Вода вначале: решётка капель у края -X, высотой Fill коробки, — как прорванная плотина, побежит волна.</summary>
    private static SVector4[] Start(FluidSetup s)
    {
        if (s.Fill <= 0) return [];
        var all = new List<SVector4>();
        float r = s.Spacing * .5f;
        for (float y = r; y < s.Size.Y * s.Fill && all.Count < s.Most; y += s.Spacing)
        for (float z = r; z < s.Size.Z - r && all.Count < s.Most; z += s.Spacing)
        for (float x = r; x < s.Size.X * .45f && all.Count < s.Most; x += s.Spacing)
            all.Add(new SVector4(x, y, z, 1));
        return [.. all];
    }

    /// <summary>Перед кадром: где коробка и сколько прошло; источник добавляет капли, пока их меньше Most.</summary>
    public void Step(in Matrix at, float delta, IReadOnlyList<(string Id, Vector3 Feet, float Height, float Radius)> movers)
    {
        place = at;
        Solids(movers);
        time += Math.Max(0, delta);
        pending = Math.Min(pending + Math.Max(0, delta), MostSteps * StepTime);
        layers = 0;
        if (setup.Source)
        {
            // слой за слоем: струя вниз 1,5 м/с — новый слой, когда прошлый ушёл на шаг решётки
            layersDue += Math.Max(0, delta) * 1.5f / setup.Spacing;
            layers = Math.Min((int)layersDue, 8);
            layersDue -= (int)layersDue;
        }
        var low = at.TranslationVector - setup.Size * .5f;
        Around(low - new Vector3(1), low + setup.Size + new Vector3(setup.Outlet ? 30 : 1));
        bool any = setup.Source || setup.Fill > 0;
        Shown = any;
        surface.Place(BoxToWorld(), any);
    }

    private bool broken;

    /// <summary>
    /// k у s_corr (не слипаться на поверхности). В статье 0,1 — при её единицах; у нас λ ~ c / Σ|∇C|², поэтому k — та же
    /// доля от λ: 0,1 / Σ|∇C|² в покое (= softness · 100). С голым 0,1 капли вылетали с поверхности на 20 м/с (17.12).
    /// </summary>
    private float Clump => .001f / softness;

    /// <summary>Доля земной тяжести; для проверок (PG_FLUID_GRAVITY).</summary>
    private static readonly float Gravity = float.TryParse(Environment.GetEnvironmentVariable("PG_FLUID_GRAVITY"), System.Globalization.CultureInfo.InvariantCulture, out var g) ? g : 1;

    /// <summary>
    /// Сломанный шейдер воды не должен ронять движок (17.12: ошибка в PgFluid закрывала весь процесс «Сцены»): ошибка — в журнал
    /// (её видно в «Консоли»), вода выключается до правки компонента.
    /// </summary>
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
        Orders.SetData(commands, (ReadOnlySpan<uint>)[(uint)Corners, (uint)alive, 0, 0, 0]);
        if (alive == 0) return;
        for (int k = 0; k < shaders.Length; k++)
        {
            shaders[k] ??= new ComputeEffectShader(context.RenderContext) { ShaderSourceName = "PgFluid", ThreadNumbers = new Int3(Group, 1, 1) };
            Bind(shaders[k]!.Parameters, rows);
            shaders[k]!.Parameters.Set(PgFluidKeys.Pass, new Vector4(k, Gravity, 0, 0));
        }
        int steps = Environment.GetEnvironmentVariable("PG_FLUID_DEBUG") == "1" && debugFrame < 5 ? 1 : (int)(pending / StepTime);
        pending -= steps * StepTime;
        solids.SetData(commands, (ReadOnlySpan<SVector4>)solidRows);
        if (steps > 0 && layers > 0)
        {
            var spawn = new Vector4(layers * perX * perZ, perX, perZ, layers);
            shaders[10]!.Parameters.Set(PgFluidKeys.Spawn, spawn);
            shaders[11]!.Parameters.Set(PgFluidKeys.Spawn, spawn);
            Run(context, 10, layers * perX * perZ);
            Run(context, 11, 1);
            layers = 0;
        }
        using (GpuParts.Measure(context, GpuParts.Fluid))
            for (int s = 0; s < steps; s++)
            {
                Run(context, 0, alive);
                Run(context, 1, cells.X * cells.Y * cells.Z);
                Run(context, 2, alive);
                for (int k = 0; k < Iterations; k++)
                {
                    Run(context, 3, alive);
                    Run(context, 4, alive);
                    Run(context, 5, alive);
                }
                Run(context, 6, alive);
            }
        if (steps == 0) Run(context, 6, 0);
        // поверхность: верх воды по столбикам → сглаженная карта (её читает материал сетки)
        int columns = surface.Columns.X * surface.Columns.Y;
        Run(context, 7, columns);
        Run(context, 8, alive);
        Run(context, 9, columns);
        commands.ResourceBarrierTransition(surface.Map, BarrierLayout.ShaderResource);
        // PG_FLUID_DEBUG=1 — раз в 30 кадров в журнал: центр воды, высота, сбежавшие из коробки, испорченные числа
        if (Environment.GetEnvironmentVariable("PG_FLUID_DEBUG") == "1" && (debugFrame++ % 30 == 0 || debugFrame < 5)) Tell(commands);
        commands.ResourceBarrierTransition(Orders, BarrierLayout.IndirectArgument);
        commands.ResourceBarrierTransition(rows, BarrierLayout.ShaderResource);
    }

    private void Run(RenderDrawContext context, int pass, int threads)
    {
        if (threads <= 0) return;
        var shader = shaders[pass]!;
        shader.ThreadGroupCounts = new Int3((threads + Group - 1) / Group, 1, 1);
        shader.Draw(context);
        foreach (var b in (Buffer[])[places, speeds, guesses, moved, lambdas, counts, lists, surface.Tops, free]) context.CommandList.UnorderedAccessBarrier(b);
    }

    /// <summary>
    /// Предметы в воде (те же, что тревожат рябь: WaterView.Movers) — коробками в осях воды: капли выталкиваются из них, а
    /// двинулся предмет — сдвинул воду, и у неё появилась скорость (PBF берёт скорость из сдвига). Не больше MostSolids.
    /// </summary>
    private void Solids(IReadOnlyList<(string Id, Vector3 Feet, float Height, float Radius)> movers)
    {
        var toBox = BoxToWorld();
        toBox.Invert();
        solidCount = 0;
        foreach (var (_, feet, height, radius) in movers)
        {
            if (solidCount == MostSolids) break;
            var middle = Vector3.TransformCoordinate(feet + new Vector3(0, height * .5f, 0), toBox);
            var half = new Vector3(radius, height * .5f, radius);
            if (middle.X + half.X < 0 || middle.Z + half.Z < 0 || middle.Y + half.Y < 0 || middle.X - half.X > setup.Size.X ||
                middle.Z - half.Z > setup.Size.Z || middle.Y - half.Y > setup.Size.Y) continue;      // не в коробке
            if (half.X * 2 > setup.Size.X * 1.5f && half.Z * 2 > setup.Size.Z * 1.5f) continue;     // земля и пол шире коробки: дно у неё своё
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

    private void Bind(ParameterCollection to, Buffer rows)
    {
        var (x, y, z) = (Vector3.Normalize(place.Row1.XYZ()), Vector3.Normalize(place.Row2.XYZ()), Vector3.Normalize(place.Row3.XYZ()));
        var corner = place.TranslationVector - (x * setup.Size.X + y * setup.Size.Y + z * setup.Size.Z) * .5f;
        to.Set(PgFluidKeys.Box, new Vector4(setup.Size, h));
        to.Set(PgFluidKeys.Cells, new Vector4(cells.X, cells.Y, cells.Z, PerCell));
        to.Set(PgFluidKeys.Step, new Vector4(StepTime, alive, rest, softness));
        float wq = 315f / (64 * MathF.PI * MathF.Pow(h, 9)) * MathF.Pow(h * h * (1 - .04f), 3);       // W(Δq), Δq = 0,2 h
        to.Set(PgFluidKeys.Kern, new Vector4(315f / (64 * MathF.PI * MathF.Pow(h, 9)), -45f / (MathF.PI * MathF.Pow(h, 6)), Clump, wq));
        to.Set(PgFluidKeys.Flow, new Vector4(setup.Source ? 1 : 0, setup.SourceWidth, setup.Outlet ? 1 : 0, time));
        to.Set(PgFluidKeys.Look, new Vector4(setup.Color.R, setup.Color.G, setup.Color.B, setup.Spacing * 1.7f));
        to.Set(PgFluidKeys.Froth, new Vector4(setup.Foam.R, setup.Foam.G, setup.Foam.B, 3.5f));
        // строки матрицы «из осей коробки в мир»: x, y, z — оси, w — угол коробки
        to.Set(PgFluidKeys.AxisX, new Vector4(x.X, x.Y, x.Z, corner.X));
        to.Set(PgFluidKeys.AxisY, new Vector4(y.X, y.Y, y.Z, corner.Y));
        to.Set(PgFluidKeys.AxisZ, new Vector4(z.X, z.Y, z.Z, corner.Z));
        to.Set(PgFluidKeys.Places, places);
        to.Set(PgFluidKeys.Speeds, speeds);
        to.Set(PgFluidKeys.Guesses, guesses);
        to.Set(PgFluidKeys.Moved, moved);
        to.Set(PgFluidKeys.Lambdas, lambdas);
        to.Set(PgFluidKeys.Counts, counts);
        to.Set(PgFluidKeys.Lists, lists);
        to.Set(PgFluidKeys.Particles, rows);
        to.Set(PgFluidKeys.Tops, surface.Tops);
        to.Set(PgFluidKeys.Free, free);
        to.Set(PgFluidKeys.Solids, solids);
        to.Set(PgFluidKeys.SolidCount, new Vector4(solidCount, 0, 0, 0));
        to.Set(PgFluidKeys.Surface, surface.Map);
        to.Set(PgFluidKeys.Columns, new Vector4(surface.Columns.X, surface.Columns.Y, surface.Column, 0));
    }

    private int debugFrame;

    private void Tell(CommandList commands)
    {
        var all = places.GetData<SVector4>(commands).AsSpan(0, alive).ToArray().Where(p => p.W > .5f).ToArray();
        int bad = all.Count(p => !float.IsFinite(p.X + p.Y + p.Z));
        var ok = all.Where(p => float.IsFinite(p.X + p.Y + p.Z)).ToArray();
        int outside = ok.Count(p => p.X < -.01f || p.Y < -.01f || p.Z < -.01f || (!setup.Outlet && p.X > setup.Size.X + .01f) || p.Y > setup.Size.Y + .01f || p.Z > setup.Size.Z + .01f);
        if (ok.Length == 0)
        {
            Console.Error.WriteLine($"FLUID t={time:F1} alive={alive} none");
            return;
        }
        Console.Error.WriteLine($"FLUID t={time:F1} alive={alive} live={all.Length} meanX={ok.Average(p => p.X):F2} top={ok.Max(p => p.Y):F2} meanY={ok.Average(p => p.Y):F2} outside={outside} nan={bad}");
        var bands = Enumerable.Range(0, 8).Select(b => ok.Count(p => (int)(p.Y / setup.Size.Y * 8) == b)).ToArray();
        var vs = speeds.GetData<SVector4>(commands).AsSpan(0, alive).ToArray();
        Console.Error.WriteLine($"FLUIDY bands(низ→верх)={string.Join(",", bands)} meanVy={vs.Average(v => v.Y):F2} meanVx={vs.Average(v => v.X):F2} xbands={string.Join(",", Enumerable.Range(0, 6).Select(b => ok.Count(p => (int)(p.X / setup.Size.X * 6) == b)))}");
        int inSolid = ok.Count(p => Enumerable.Range(0, solidCount).Any(k =>
            Math.Abs(p.X - solidRows[k * 2].X) < solidRows[k * 2 + 1].X && Math.Abs(p.Y - solidRows[k * 2].Y) < solidRows[k * 2 + 1].Y && Math.Abs(p.Z - solidRows[k * 2].Z) < solidRows[k * 2 + 1].Z));
        Console.Error.WriteLine($"FLUIDSOLID solids={solidCount} inside={inSolid}");
        var inCells = counts.GetData<uint>(commands);
        var λ = lambdas.GetData<float>(commands).AsSpan(0, alive).ToArray();
        Console.Error.WriteLine($"FLUIDGRID cells={inCells.Length} binned={inCells.Sum(c => (long)c)} fullest={inCells.Max()} over={inCells.Count(c => c > PerCell)} λmin={λ.Min():G3} λmean={λ.Average():G3} rest={rest:G4} soft={softness:G3} h={h}");
    }

    public override void Dispose()
    {
        base.Dispose();
        foreach (var b in (Buffer[])[places, speeds, guesses, moved, lambdas, counts, lists]) b.Dispose();
        surface.Dispose();
        free.Dispose();
        solids.Dispose();
    }
}
