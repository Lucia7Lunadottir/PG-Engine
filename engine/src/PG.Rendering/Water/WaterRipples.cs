using PG.Core;
using Stride.Core.Mathematics;
using Stride.Graphics;
using Stride.Rendering;
using Stride.Rendering.ComputeEffect;
using Buffer = Stride.Graphics.Buffer;

namespace PG.Rendering.Water;

/// <summary>Поля шейдера PgRipples.</summary>
public static class PgRipplesKeys
{
    public static readonly ValueParameterKey<Vector4> Sizes = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> Count = ParameterKeys.NewValue<Vector4>();
    public static readonly ObjectParameterKey<Texture> Before = ParameterKeys.NewObject<Texture>();
    public static readonly ObjectParameterKey<Texture> After = ParameterKeys.NewObject<Texture>();
    public static readonly ObjectParameterKey<Buffer> Pushes = ParameterKeys.NewObject<Buffer>();
}

/// <summary>
/// Рябь на воде от тех, кто в ней (её 17.12: «реальная вода — реагирует на то, что кто-то или что-то в воде, всплески»).
/// Сетка <see cref="Cells"/>² клеток на <see cref="Area"/> метров вокруг камеры — на видеокарте, шейдер PgRipples: волновое
/// уравнение, каждый шаг волна бежит на клетку и гаснет. Предмет, который пересекает поверхность воды, вдавливает её — сильнее,
/// чем быстрее движется; быстро вошёл в воду или вышел — всплеск (большой толчок). Шейдер воды (Water.pgsl) берёт отсюда
/// высоту и наклон: круги, след за плывущим, пена на гребнях. Это первый слой «мелкой воды» (shallow water): течение по
/// рельефу ляжет на ту же сетку.
/// </summary>
public sealed class WaterRipples(GraphicsDevice device) : IDisposable
{
    public const int Cells = 256;
    public const float Area = 32;                       // метров по стороне: клетка ~12,5 см
    private const float Cell = Area / Cells;
    private const float StepsPerSecond = 24;            // шагов уравнения в секунду: волна бежит Cell · 24 ≈ 3 м/с
    private const float Damping = .97f;                 // доля волны, что остаётся за шаг: за секунду — половина
    private const int MostPushes = 64, MostSteps = 4, Group = 8;
    private const float Splash = 2.5f;                  // м/с поперёк поверхности — всплеск

    private readonly Texture[] states = [New(device), New(device)];
    private readonly Buffer pushes = Buffer.Structured.New<Vector4>(device, MostPushes);
    private readonly Vector4[] said = new Vector4[MostPushes];

    /// <summary>Всплески этого кадра — где, высота воды, насколько сильно, ширина вошедшего: их берут брызги (SplashSpray).</summary>
    public List<(Vector3 Place, float Surface, float Strength, float Size, (float Many, bool Gpu) Drops)> Splashes { get; } = [];
    private readonly Dictionary<string, Vector3> before = [];
    private readonly List<(Material Material, Vector4[] Values, int X, int Z, int Size)> waters = [];
    private ComputeEffectShader? shader;
    private int debugFrame;
    private int current, count, steps;
    private float pending;
    private Int2 origin, shift;                        // центр сетки в клетках мира; сдвиг с прошлого кадра

    /// <summary>Высота сейчас (x) и на прошлом шаге (y): её читает шейдер воды.</summary>
    public Texture Map => states[current];

    /// <summary>Сразу нулевая: без начальных данных в ней мусор из памяти видеокарты — вся вода в пятнах пены (17.12).</summary>
    private static Texture New(GraphicsDevice device) =>
        Texture.New2D(device, Cells, Cells, PixelFormat.R16G16_Float, new byte[Cells * Cells * 4], TextureFlags.ShaderResource | TextureFlags.UnorderedAccess);

    /// <summary>Материал воды: ему каждый кадр — где сейчас сетка (поля RippleX, RippleZ, RippleArea шейдера).</summary>
    public void Use(Material material, Vector4[] values, int x, int z, int size)
    {
        waters.RemoveAll(w => w.Material == material);
        waters.Add((material, values, x, z, size));
    }

    /// <summary>
    /// Перед кадром: сетка едет за камерой; кто в воде и как быстро — толчки. surfaces — вода: высота и половины сторон
    /// по X и Z; movers — кто может её тронуть: id, место ног, высота, радиус.
    /// </summary>
    public void Look(Vector3 eye, float delta, IReadOnlyList<(Vector3 Center, float Y, Vector2 Half, (float Many, bool Gpu) Drops)> surfaces,
                     IEnumerable<Views.Mover> movers)
    {
        calm = false;
        var center = new Int2((int)MathF.Floor(eye.X / Cell), (int)MathF.Floor(eye.Z / Cell));
        shift += center - origin;
        origin = center;
        pending = Math.Min(pending + Math.Max(0, delta) * StepsPerSecond, MostSteps);
        steps = (int)pending;
        pending -= steps;                               // толчки копятся до ближайшего шага: в кадре без шага они не пропадают
        Splashes.Clear();
        foreach (var (id, feet, height, radius, _) in movers)
        {
            var last = before.GetValueOrDefault(id, feet);
            before[id] = feet;
            if (delta <= 0 || count >= MostPushes) continue;
            foreach (var (middle, y, half, many) in surfaces)
            {
                if (Math.Abs(feet.X - middle.X) > half.X || Math.Abs(feet.Z - middle.Z) > half.Y) continue;
                bool inside = feet.Y <= y && feet.Y + height >= y, was = last.Y <= y && last.Y + height >= y;
                if (!inside && !was) continue;
                var speed = (feet - last) / delta;
                float across = new Vector2(speed.X, speed.Z).Length();
                float strength = Math.Min(2.5f, across * .4f) + (inside != was && Math.Abs(speed.Y) > Splash ? 3f : 0);
                if (inside != was && Math.Abs(speed.Y) > Splash) Splashes.Add((feet, y, Math.Abs(speed.Y), radius * 2, many));
                if (strength <= .01f) continue;
                said[count++] = new Vector4((feet.X / Cell) - (origin.X - Cells / 2), (feet.Z / Cell) - (origin.Y - Cells / 2),
                    Math.Max(2, radius / Cell) * (strength > 2 ? 2 : 1), strength * .2f);
                break;
            }
        }
        foreach (var (material, values, x, z, size) in waters)
        {
            values[x] = new Vector4((origin.X + .5f) * Cell, 0, 0, 0);
            values[z] = new Vector4((origin.Y + .5f) * Cell, 0, 0, 0);
            values[size] = new Vector4(Area, 0, 0, 0);
            foreach (var pass in material.Passes) pass.Parameters.Set(PgGraphBaseKeys.PgValues, values);
        }
    }

    /// <summary>
    /// Вода без ряби (качество воды Low в «Настройках»): сетка один раз обнуляется и больше не считается — вода гладкая,
    /// а не застывшая с прежними кругами. Снова Look — рябь пошла.
    /// </summary>
    public void Calm()
    {
        Splashes.Clear();
        (steps, count, pending) = (0, 0, 0);
        if (!calm) flat = false;
        calm = true;
    }

    private bool calm, flat = true;

    /// <summary>Капля упала в воду (SplashSpray.Landed): маленький круг. Звать после Look.</summary>
    public void Drip(Vector3 place, float size)
    {
        if (count >= MostPushes) return;
        said[count++] = new Vector4((place.X / Cell) - (origin.X - Cells / 2), (place.Z / Cell) - (origin.Y - Cells / 2), 1.5f, Math.Min(.25f, size * 3));
    }

    /// <summary>В кадре, до рисования: шаги уравнения на видеокарте.</summary>
    public void Run(RenderDrawContext context)
    {
        if (calm && !flat)
        {
            var zeros = new byte[Cells * Cells * 4];
            foreach (var state in states) state.SetData(context.CommandList, zeros);
            flat = true;
        }
        if (steps == 0 || waters.Count == 0) return;
        if (count > 0) pushes.SetData(context.CommandList, said.AsSpan(0, MostPushes));
        shader ??= new ComputeEffectShader(context.RenderContext) { ShaderSourceName = "PgRipples", ThreadNumbers = new Int3(Group, Group, 1) };
        shader.ThreadGroupCounts = new Int3(Cells / Group, Cells / Group, 1);
        shader.Parameters.Set(PgRipplesKeys.Pushes, pushes);
        for (int i = 0; i < steps; i++)
        {
            var (from, to) = (states[current], states[1 - current]);
            shader.Parameters.Set(PgRipplesKeys.Sizes, new Vector4(Cells, Damping, i == 0 ? shift.X : 0, i == 0 ? shift.Y : 0));
            shader.Parameters.Set(PgRipplesKeys.Count, new Vector4(i == 0 ? count : 0, 0, 0, 0));      // толчок — один раз за кадр
            shader.Parameters.Set(PgRipplesKeys.Before, from);
            shader.Parameters.Set(PgRipplesKeys.After, to);
            using (GpuParts.Measure(context, GpuParts.Water)) shader.Draw(context);
            context.CommandList.ResourceBarrierTransition(to, BarrierLayout.ShaderResource);
            current = 1 - current;
        }
        shift = Int2.Zero;
        count = 0;
        // PG_RIPPLE_DEBUG=1 — раз в 20 кадров в журнал: самая высокая точка сетки и где она в мире (проверка без глаз)
        if (Environment.GetEnvironmentVariable("PG_RIPPLE_DEBUG") == "1" && debugFrame++ % 20 == 0)
        {
            var data = Map.GetData<Half2>(context.CommandList);
            int at = 0;
            for (int i = 1; i < data.Length; i++) if (Math.Abs((float)data[i].X) > Math.Abs((float)data[at].X)) at = i;
            Console.Error.WriteLine($"RIPPLEMAP max={(float)data[at].X:F3} cell=({at % Cells},{at / Cells}) world=({(origin.X - Cells / 2 + at % Cells + .5f) * Cell:F1},{(origin.Y - Cells / 2 + at / Cells + .5f) * Cell:F1})");
        }
        foreach (var (material, _, _, _, _) in waters)
            foreach (var pass in material.Passes) pass.Parameters.Set(Picture(material), Map);
        steps = 0;
    }

    private ObjectParameterKey<Texture> Picture(Material material) => slots.GetValueOrDefault(material, PgGraphBaseKeys.PgPicture0);

    private readonly Dictionary<Material, ObjectParameterKey<Texture>> slots = [];

    /// <summary>Под каким ключом шейдер воды читает карту (номер картинки RippleMap в его Properties).</summary>
    public void Picture(Material material, int slot) => slots[material] = slot switch
    {
        1 => PgGraphBaseKeys.PgPicture1, 2 => PgGraphBaseKeys.PgPicture2, 3 => PgGraphBaseKeys.PgPicture3,
        _ => PgGraphBaseKeys.PgPicture0,
    };

    public void Dispose()
    {
        foreach (var state in states) state.Dispose();
        pushes.Dispose();
    }
}
