using System.Numerics;
using PG.Core.Animation;
using Stride.Graphics;
using Buffer = Stride.Graphics.Buffer;

namespace PG.Rendering.Animation;


/// <summary>Все позы одной модели в памяти видеокарты. Кадр 0 — исходная поза. Общие для всех копий модели.</summary>
public sealed class PoseBank : IDisposable
{
    private readonly GraphicsDevice device;
    private readonly Rig rig;
    private readonly List<Vector4> rows = [];
    private readonly Dictionary<Clip, ClipRange> ranges = new(ReferenceEqualityComparer.Instance);
    private Buffer? buffer;

    public PoseBank(GraphicsDevice device, Rig rig)
    {
        this.device = device;
        this.rig = rig;
        Append(rig.Rest());
        Append(rig.Rest());     // и кадр 1: видеокарта смешивает кадр с соседним, у исходной позы сосед — она же
    }

    public IEnumerable<string> Joints => rig.Joints;

    public void Dispose()
    {
        buffer?.Dispose();
        mixedBuffer?.Dispose();
    }

    public int Bones => rig.BoneCount;

    public Buffer Buffer => buffer ??= Buffer.Structured.New(device, rows.ToArray());

    public int Matches(Clip clip)
    {
        long started = System.Diagnostics.Stopwatch.GetTimestamp();
        try { return rig.MovesBones(clip) ? rig.Matches(clip) : 0; }
        finally { Interlocked.Add(ref MatchMs, (long)System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds); }
    }

    public static long MatchMs;

    // --- позы, которые каждый кадр считает процессор -----------------------------------------------
    private Vector4[] mixed = [];
    private int slots;
    private bool mixedChanged;
    private Buffer? mixedBuffer;

    public Rig Rig => rig;

    public Buffer Mixed => mixedBuffer ?? Buffer;

    private readonly object gate = new();

    internal int Rent()
    {
        lock (gate)
        {
        slots++;
        if (mixed.Length < slots * Bones * 3) Array.Resize(ref mixed, Math.Max(8, slots * 2) * Bones * 3);
        return slots - 1;
        }
    }

    internal void Write(int slot, ReadOnlySpan<Matrix4x4> bones)
    {
        lock (gate)
        for (int i = 0; i < bones.Length; i++)
        {
            ref readonly var m = ref bones[i];
            int at = (slot * Bones + i) * 3;
            mixed[at] = new Vector4(m.M11, m.M21, m.M31, m.M41);
            mixed[at + 1] = new Vector4(m.M12, m.M22, m.M32, m.M42);
            mixed[at + 2] = new Vector4(m.M13, m.M23, m.M33, m.M43);
        }
        mixedChanged = true;
    }

    /// <summary>
    /// Поза на процессоре — та же, что покажет видеокарта: смешанная (ShowMixed) как есть, иначе кадры с весами
    /// (дробный кадр — между ним и следующим). Для частиц с двигающейся модели (Shape = Mesh).
    /// </summary>
    public void Current(SkinPose pose, Matrix4x4[] into)
    {
        lock (gate)
        {
            if (pose.Frames.X < 0)
            {
                Read(mixed, ((int)-pose.Frames.X - 1) * Bones * 3, 1, into, true);
                return;
            }
            Array.Clear(into);
            Span<float> frames = [pose.Frames.X, pose.Frames.Y, pose.Frames.Z, pose.Frames.W];
            Span<float> weights = [pose.FrameWeights.X, pose.FrameWeights.Y, pose.FrameWeights.Z, pose.FrameWeights.W];
            var all = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(rows);
            for (int k = 0; k < 4; k++)
            {
                if (weights[k] <= 0) continue;
                int low = (int)MathF.Floor(frames[k]), stride = Bones * 3;
                float part = frames[k] - low;
                int last = all.Length / stride - 1;
                Read(all, Math.Clamp(low, 0, last) * stride, weights[k] * (1 - part), into, false);
                Read(all, Math.Clamp(low + 1, 0, last) * stride, weights[k] * part, into, false);
            }
            for (int b = 0; b < into.Length; b++) into[b].M44 = 1;
        }
    }

    private void Read(ReadOnlySpan<Vector4> from, int at, float weight, Matrix4x4[] into, bool replace)
    {
        if (weight <= 0 || at + Bones * 3 > from.Length) return;
        for (int b = 0; b < Bones && b < into.Length; b++)
        {
            var (x, y, z) = (from[at + b * 3], from[at + b * 3 + 1], from[at + b * 3 + 2]);
            var m = new Matrix4x4(x.X, y.X, z.X, 0, x.Y, y.Y, z.Y, 0, x.Z, y.Z, z.Z, 0, x.W, y.W, z.W, replace ? 1 : 0) * weight;
            into[b] = replace ? m : into[b] + m;
        }
    }

    /// <summary>Отправить видеокарте: один раз за кадр.</summary>
    public void Upload(CommandList commands)
    {
        if (!mixedChanged) return;
        mixedChanged = false;
        if (mixedBuffer is null || mixedBuffer.ElementCount < mixed.Length)
            Freed.Swap(ref mixedBuffer, Buffer.New<Vector4>(device, mixed.Length, BufferFlags.ShaderResource | BufferFlags.StructuredBuffer, GraphicsResourceUsage.Dynamic));
        mixedBuffer!.SetData(commands, (ReadOnlySpan<Vector4>)mixed);
    }

    /// <summary>Для журнала первых кадров: сколько клипов запечено и за сколько мс (17.12).</summary>
    public static long BakeMs, Baked;

    public ClipRange Get(Clip clip)
    {
        if (ranges.TryGetValue(clip, out var known)) return known;
        var range = new ClipRange(rows.Count / 3 / Bones, clip.Frames, clip.Length, clip.Loop);
        long started = System.Diagnostics.Stopwatch.GetTimestamp();
        Append(rig.Bake(clip));
        Interlocked.Add(ref BakeMs, (long)System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        Interlocked.Increment(ref Baked);
        Freed.Swap(ref buffer, null);
        return ranges[clip] = range;
    }

    private void Append(Matrix4x4[] matrices)
    {
        foreach (var m in matrices)
        {
            rows.Add(new Vector4(m.M11, m.M21, m.M31, m.M41));
            rows.Add(new Vector4(m.M12, m.M22, m.M32, m.M42));
            rows.Add(new Vector4(m.M13, m.M23, m.M33, m.M43));
        }
    }
}

/// <summary>Что показывает одна копия модели: числа, которые процессор шлёт видеокарте.</summary>
public sealed class SkinPose(PoseBank bank)
{
    private int slot = -1;

    public PoseBank Bank => bank;

    /// <summary>До четырёх кадров (с долями) и их веса. Самый тяжёлый — первый: вдали считается только он.</summary>
    public Vector4 Frames, FrameWeights = Vector4.UnitX;

    /// <summary>Мимика: до четырёх фигур разом, их номера и силы.</summary>
    public Vector4 Shapes = new(-1), Weights;

    public void Show(float frame) => (Frames, FrameWeights) = (new(frame, 0, 0, 0), Vector4.UnitX);

    public void Show(float now, float before, float fade) =>
        (Frames, FrameWeights) = fade > .5f ? (new(before, now, 0, 0), new(fade, 1 - fade, 0, 0)) : (new Vector4(now, before, 0, 0), new Vector4(1 - fade, fade, 0, 0));

    /// <summary>Сложная поза, которую посчитал процессор: слои, маски.</summary>
    public void ShowMixed(ReadOnlySpan<Matrix4x4> bones)
    {
        if (slot < 0) slot = bank.Rent();
        bank.Write(slot, bones);
        (Frames, FrameWeights) = (new(-slot - 1, 0, 0, 0), Vector4.UnitX);
    }
}
