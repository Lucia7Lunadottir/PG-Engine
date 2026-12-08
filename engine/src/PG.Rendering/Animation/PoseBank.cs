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
        Append(rig.Rest());     // кадр 1 — для просмотра в окне «Анимация»
    }

    public const int PreviewFrame = 1;

    public IEnumerable<string> Joints => rig.Joints;

    /// <summary>Записать в кадр просмотра позу клипа.</summary>
    public void Preview(Clip clip, int frame)
    {
        int start = rows.Count;
        Append(rig.Bake(clip, frame));
        for (int i = 0; i < Bones * 3; i++) rows[PreviewFrame * Bones * 3 + i] = rows[start + i];
        rows.RemoveRange(start, rows.Count - start);
        buffer = null;
    }

    public void Dispose()
    {
        buffer?.Dispose();
        mixedBuffer?.Dispose();
    }

    public int Bones => rig.BoneCount;

    public Buffer Buffer => buffer ??= Buffer.Structured.New(device, rows.ToArray());

    public int Matches(Clip clip) => rig.MovesBones(clip) ? rig.Matches(clip) : 0;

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

    /// <summary>Отправить видеокарте: один раз за кадр.</summary>
    public void Upload(CommandList commands)
    {
        if (!mixedChanged) return;
        mixedChanged = false;
        if (mixedBuffer is null || mixedBuffer.ElementCount < mixed.Length)
            mixedBuffer = Buffer.New<Vector4>(device, mixed.Length, BufferFlags.ShaderResource | BufferFlags.StructuredBuffer, GraphicsResourceUsage.Dynamic);
        mixedBuffer.SetData(commands, (ReadOnlySpan<Vector4>)mixed);
    }

    public ClipRange Get(Clip clip)
    {
        if (ranges.TryGetValue(clip, out var known)) return known;
        var range = new ClipRange(rows.Count / 3 / Bones, clip.Frames, clip.Length, clip.Loop);
        Append(rig.Bake(clip));
        buffer = null;          // прежний буфер может ещё рисоваться, поэтому его уберёт сборщик мусора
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
