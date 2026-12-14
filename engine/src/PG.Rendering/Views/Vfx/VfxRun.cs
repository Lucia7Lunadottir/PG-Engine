using PG.Core;
using Stride.Core.Mathematics;
using Stride.Graphics;
using Stride.Rendering;
using Stride.Rendering.ComputeEffect;
using Buffer = Stride.Graphics.Buffer;
using Row = System.Numerics.Vector4;

namespace PG.Rendering.Views;

/// <summary>Поля шейдера PgVfx.</summary>
public static class PgVfxKeys
{
    public static readonly ValueParameterKey<Vector4> Count = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> Clock = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> AxisX = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> AxisY = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> AxisZ = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> Place = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> Past = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> Land = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> LandSide = ParameterKeys.NewValue<Vector4>();
    public static readonly ObjectParameterKey<Buffer> Heights = ParameterKeys.NewObject<Buffer>();
    public static readonly ObjectParameterKey<Buffer> Values = ParameterKeys.NewObject<Buffer>();
    public static readonly ObjectParameterKey<Buffer> State = ParameterKeys.NewObject<Buffer>();
    public static readonly ObjectParameterKey<Buffer> Table = ParameterKeys.NewObject<Buffer>();
    public static readonly ObjectParameterKey<Buffer> Orders = ParameterKeys.NewObject<Buffer>();
}

/// <summary>
/// Одна система частиц одного объекта. Частицы живут в памяти видеокарты: процессор говорит только, сколько родить.
/// Новые занимают места по кругу, поэтому при нехватке мест исчезают самые старые.
/// </summary>
public sealed class VfxRun : IDisposable
{
    public const int GroupSize = 64, RowsEach = 4;
    private const float Longest = .1f;

    private readonly VfxSystem system;
    private readonly Buffer state;
    private ComputeEffectShader? shader;
    private Matrix place, past;
    private float time, waiting, owed, sinceBurst;
    private int next, fresh, bursts, asked;
    private long serial;
    private bool clean = true, started;

    private readonly LandHeights land;

    public VfxRun(GraphicsDevice device, VfxSystem system, LandHeights land)
    {
        (this.system, this.land) = (system, land);
        state = Buffer.Structured.New(device, new Row[system.Spawn.Capacity * RowsEach], true);
    }

    public VfxSystem System => system;

    /// <summary>Рождает ли новых.</summary>
    public bool Playing { get; set; } = true;

    public int Capacity => system.Spawn.Capacity;

    public void Restart()
    {
        (time, owed, sinceBurst, bursts, next, fresh, asked, clean, started, Playing) = (0, 0, 0, 0, 0, 0, 0, true, false, true);
    }

    /// <summary>Событие графа: родить залп или, если источник ждал этого события, начать.</summary>
    public void Send(string name)
    {
        if (name != system.Spawn.Event) return;
        if (system.Spawn.Burst > 0) asked += system.Spawn.Burst;
        else (started, time, Playing) = (true, 0, true);
    }

    /// <summary>Раз в кадр.</summary>
    public void Step(in Matrix at, float delta, IReadOnlyList<Row> values)
    {
        if (waiting == 0 && fresh == 0) past = time == 0 ? at : place;
        place = at;
        delta = Math.Min(delta, Longest);
        waiting = Math.Min(waiting + delta, Longest);           // пока эффект за кадром, его не считают
        fresh = Math.Min(Capacity, fresh + Born(delta, values) + asked);
        asked = 0;
        time += delta;
    }

    private int Born(float delta, IReadOnlyList<Row> values)
    {
        var s = system.Spawn;
        if (!Playing || delta <= 0 || s.Event.Length > 0 && !started || !s.Loop && time > s.Duration)
            return 0;
        if (s.Burst > 0)
        {
            sinceBurst += delta;
            if (bursts > 0 && (s.Every <= 0 || sinceBurst < s.Every)) return 0;
            sinceBurst = 0;
            bursts++;
            return s.Burst;
        }
        owed += Math.Clamp(system.Rate(values, time), 0, VfxGraph.MostParticles) * delta;
        int count = (int)owed;
        owed -= count;
        return count;
    }

    /// <summary>Перед рисованием: родить и подвинуть.</summary>
    public void Simulate(RenderDrawContext context, Buffer values)
    {
        var commands = context.CommandList;
        if (clean) commands.ClearReadWrite(state, UInt4.Zero);
        clean = false;
        if (waiting <= 0 && fresh == 0) return;
        shader ??= new ComputeEffectShader(context.RenderContext) { ShaderSourceName = NameOf(system), ThreadNumbers = new Int3(GroupSize, 1, 1) };
        Tell(shader.Parameters, values);
        shader.Parameters.Set(PgVfxKeys.Count, new Vector4(Capacity, next, fresh, serial % 1000003));
        shader.ThreadGroupCounts = new Int3((Capacity + GroupSize - 1) / GroupSize, 1, 1);
        using (GpuParts.Measure(context, GpuParts.Vfx)) shader.Draw(context);
        commands.UnorderedAccessBarrier(state);
        next = (next + fresh) % Capacity;
        serial += fresh;
        (fresh, waiting) = (0, 0);
    }

    /// <summary>Общее для всех шейдеров этой системы.</summary>
    public void Tell(ParameterCollection to, Buffer values)
    {
        to.Set(PgVfxKeys.Clock, new Vector4(time, waiting, system.Spawn.Local ? 1 : 0, 0));
        to.Set(PgVfxKeys.AxisX, place.Row1);
        to.Set(PgVfxKeys.AxisY, place.Row2);
        to.Set(PgVfxKeys.AxisZ, place.Row3);
        to.Set(PgVfxKeys.Place, new Vector4(place.TranslationVector, 0));
        to.Set(PgVfxKeys.Past, new Vector4(past.TranslationVector, 0));
        to.Set(PgVfxKeys.Values, values);
        to.Set(PgVfxKeys.Land, land.Place);
        to.Set(PgVfxKeys.LandSide, new Vector4(land.Side, 0, 0, 0));
        to.Set(PgVfxKeys.Heights, land.Heights);
        to.Set(PgVfxKeys.State, state);
    }

    private static string NameOf(VfxSystem system) => $"PgVfxRun{system.Id}";

    /// <summary>Рассказать видеокарте о программе этой системы.</summary>
    public static void Register(VfxSystem system, ShaderSources shaders)
    {
        shaders.Add(NameOf(system), Program(NameOf(system), system.Body));
        foreach (var output in system.Outputs)
            shaders.Add(VfxPart.NameOf(output), Program(VfxPart.NameOf(output), output.Body));
    }

    private static string Program(string name, string body) => $"shader {name} : PgVfx\n{{\n    override void Compute()\n    {{\n{body}    }}\n}};\n";

    public void Dispose() => state.Dispose();
}
