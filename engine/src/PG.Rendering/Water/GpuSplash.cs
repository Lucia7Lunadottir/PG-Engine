using PG.Rendering.Views;
using Stride.Core.Mathematics;
using Stride.Engine;
using Stride.Graphics;
using Stride.Rendering;
using Stride.Rendering.ComputeEffect;
using Buffer = Stride.Graphics.Buffer;
using SVector4 = System.Numerics.Vector4;

namespace PG.Rendering.Water;

/// <summary>Поля шейдера PgSplash.</summary>
public static class PgSplashKeys
{
    public static readonly ValueParameterKey<Vector4> Phase = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> Counts = ParameterKeys.NewValue<Vector4>();
    public static readonly ObjectParameterKey<Buffer> Bursts = ParameterKeys.NewObject<Buffer>();
    public static readonly ObjectParameterKey<Buffer> Drops = ParameterKeys.NewObject<Buffer>();
    public static readonly ObjectParameterKey<Buffer> Particles = ParameterKeys.NewObject<Buffer>();
}

/// <summary>
/// Брызги на видеокарте (поле воды SplashOnGpu): процессор только говорит, где и как сильно плеснуло (до
/// <see cref="MostBursts"/> всплесков за кадр), а рождает и ведёт капли шейдер PgSplash — до <see cref="Most"/> капель.
/// Цена — один проход по всем местам за кадр, пока брызги в воздухе; без брызг — ничего. В отличие от
/// <see cref="SplashSpray"/> упавшие капли не оставляют кругов: их места видеокарта процессору не отдаёт.
/// </summary>
public sealed class GpuSplash(GraphicsDevice device, Scene scene)
    : ParticlePart(device, scene, ParticleStyle.Billboard, Square(device), Paint(device, false, null, ParticleStyle.Billboard)), ISplash
{
    public const int Most = 131072;
    private const int MostBursts = 16, Group = 64;
    private const float Longest = 3.5f;                 // дольше капли не живут: потом не считаем

    private readonly Buffer bursts = Buffer.Structured.New<SVector4>(device, MostBursts * 2);
    private readonly Buffer drops = Buffer.New(device, new SVector4[Most * 3],
        BufferFlags.UnorderedAccess | BufferFlags.ShaderResource | BufferFlags.StructuredBuffer, GraphicsResourceUsage.Default);     // сразу нулевой: иначе мусор
    private readonly SVector4[] burstRows = new SVector4[MostBursts * 2];
    private readonly ComputeEffectShader?[] shaders = new ComputeEffectShader?[2];
    private int burstCount, born, head;
    private float quiet = Longest, delta, time;
    private Vector3 low, high;
    private bool broken;

    public void Burst(Vector3 place, float surface, float strength, float size, float many)
    {
        if (burstCount >= MostBursts) return;
        var (crown, column, mist) = SplashShape.Counts(strength, many);
        int total = Math.Min(crown + column + mist, Most / 4);
        if (total <= 0) return;
        burstRows[burstCount * 2] = new SVector4(place.X, place.Y, place.Z, surface);
        burstRows[burstCount * 2 + 1] = new SVector4(strength, size, born, Math.Min(crown, 65535) * 65536f + Math.Min(column, 65535));
        burstCount++;
        born += total;
        var reach = new Vector3(8, 9, 8);
        var at = new Vector3(place.X, surface, place.Z);
        (low, high) = quiet >= Longest ? (at - reach, at + reach) : (Vector3.Min(low, at - reach), Vector3.Max(high, at + reach));
        quiet = 0;
    }

    /// <summary>
    /// Вода с брызгами на видеокарте появилась: шейдер собирается сразу, а не в миг первого всплеска — сборка занимает
    /// секунды, и кадр всплеска иначе встал бы.
    /// </summary>
    public void Warm(Vector3 near)
    {
        if (quiet < Longest) return;
        (low, high) = (near - new Vector3(500), near + new Vector3(500));     // большая коробка: камера точно её видит, Fill позовут
        quiet = Longest - .2f;
    }

    public void Step(float delta)
    {
        this.delta = Math.Max(0, delta);
        time += this.delta;
        quiet += this.delta;
        bool flying = quiet < Longest;
        Shown = flying;
        if (flying) Around(low, high);
    }

    protected override void Fill(RenderDrawContext context)
    {
        if (broken) return;
        try
        {
            Simulate(context);
        }
        catch (Exception e)
        {
            broken = true;
            Shown = false;
            Console.Error.WriteLine($"splash: {e}");
        }
    }

    private void Simulate(RenderDrawContext context)
    {
        var commands = context.CommandList;
        var rows = Table(Most);
        Orders.SetData(commands, (ReadOnlySpan<uint>)[(uint)Corners, Most, 0, 0, 0]);
        for (int k = 0; k < 2; k++)
            shaders[k] ??= new ComputeEffectShader(context.RenderContext) { ShaderSourceName = "PgSplash", ThreadNumbers = new Int3(Group, 1, 1) };
        if (burstCount > 0)
        {
            bursts.SetData(commands, (ReadOnlySpan<SVector4>)burstRows);
            Run(context, 0, born, rows);
        }
        Run(context, 1, Most, rows);
        commands.ResourceBarrierTransition(Orders, BarrierLayout.IndirectArgument);
        commands.ResourceBarrierTransition(rows, BarrierLayout.ShaderResource);
        if (Environment.GetEnvironmentVariable("PG_SPLASH_DEBUG") == "1" && burstCount > 0)
            Console.Error.WriteLine($"GPUSPLASH born={born} head={head}");
        head = (head + born) % Most;
        born = 0;
        burstCount = 0;
        delta = 0;
    }

    private void Run(RenderDrawContext context, int phase, int threads, Buffer rows)
    {
        var shader = shaders[phase]!;
        var p = shader.Parameters;
        p.Set(PgSplashKeys.Phase, new Vector4(phase, delta, head, Most));
        p.Set(PgSplashKeys.Counts, new Vector4(burstCount, born, time, 0));
        p.Set(PgSplashKeys.Bursts, bursts);
        p.Set(PgSplashKeys.Drops, drops);
        p.Set(PgSplashKeys.Particles, rows);
        shader.ThreadGroupCounts = new Int3((threads + Group - 1) / Group, 1, 1);
        using (GpuParts.Measure(context, GpuParts.Water)) shader.Draw(context);
        context.CommandList.UnorderedAccessBarrier(drops);
    }

    public override void Dispose()
    {
        base.Dispose();
        bursts.Dispose();
        drops.Dispose();
    }
}
