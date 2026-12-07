using System.Numerics;
using PG.Core.Animation;
using Stride.Graphics;
using Buffer = Stride.Graphics.Buffer;

namespace PG.Rendering.Animation;


/// <summary>Все позы одной модели в памяти видеокарты. Кадр 0 — исходная поза. Общие для всех копий модели.</summary>
public sealed class PoseBank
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

    public int Bones => rig.BoneCount;

    public Buffer Buffer => buffer ??= Buffer.Structured.New(device, rows.ToArray());

    public int Matches(Clip clip) => rig.Matches(clip);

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
    public PoseBank Bank => bank;

    /// <summary>Кадр нового клипа (с долей), его последний кадр и то же у прежнего; Fade — вес прежнего.</summary>
    public float Now, NowLast, Before, BeforeLast, Fade;

    /// <summary>Мимика: до четырёх фигур разом, их номера и силы.</summary>
    public Vector4 Shapes = new(-1), Weights;
}
