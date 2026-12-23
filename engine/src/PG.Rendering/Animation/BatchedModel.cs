using PG.Rendering.Assets;
using Stride.Core;
using Stride.Core.Mathematics;
using Stride.Engine;
using Stride.Graphics;
using Stride.Rendering;

namespace PG.Rendering.Animation;

/// <summary>Подвижная модель объекта. Сама не рисуется: её рисует пачка вместе с такими же.</summary>
public sealed class BatchedModel : EntityComponent
{
    /// <summary>Пустой конструктор требует Stride; создаёт модели ModelBatches.</summary>
    public BatchedModel() { }

    internal BatchedModel(LoadedModel file) => (File, pose) = (file, new SkinPose(file.Poses!));

    [DataMemberIgnore] public LoadedModel File { get; } = null!;
    /// <summary>Кто взял позу снаружи, тот её меняет: такую копию каждый кадр считает процессор.</summary>
    [DataMemberIgnore]
    public SkinPose Pose
    {
        get
        {
            if (!posed)
            {
                posed = true;
                Stir();
            }
            return pose;
        }
    }

    [DataMemberIgnore]
    public bool Visible
    {
        get => visible;
        set
        {
            if (visible == value) return;
            visible = value;
            Stir();
        }
    }

    private readonly SkinPose pose = null!;
    private bool posed, visible = true;
    [DataMemberIgnore] internal int Level;
    [DataMemberIgnore] internal BatchGroup Group = null!;
    [DataMemberIgnore] internal int Slot = -1;          // место среди осевших копий; меньше нуля — копию считает процессор
    [DataMemberIgnore] internal Matrix Settled;         // где стояла при прошлой проверке
    [DataMemberIgnore] private Matrix past;             // где стояла в прошлом кадре
    [DataMemberIgnore] private int pastFrame = -1;

    /// <summary>Номер кадра пачек: прошлое место годится, только если копию рисовали в соседнем кадре.</summary>
    internal static int Frame;

    /// <summary>
    /// Положить в копию прошлое место (для скорости) и запомнить нынешнее до следующего кадра. Копия только что появилась
    /// из-за края экрана — прошлого места нет, и скорость у неё как у неподвижной: иначе она мелькнула бы смазанной.
    /// </summary>
    internal void Remember(ref InstanceData data, in Matrix now)
    {
        if (pastFrame == Frame - 1)
        {
            data.PastX = new(past.M11, past.M21, past.M31, past.M41);
            data.PastY = new(past.M12, past.M22, past.M32, past.M42);
            data.PastZ = new(past.M13, past.M23, past.M33, past.M43);
        }
        past = now;
        pastFrame = Frame;
    }
    internal SkinPose OwnPose => pose;
    internal bool Plain => !posed && visible && Shown && Entity.Transform.Parent is null;

    /// <summary>Объекта нет в списках Stride: рисует его пачка, а Stride тратил бы на него время каждый кадр.</summary>
    [DataMemberIgnore] internal bool Loose;

    internal bool Shown => Entity is { } e && (Loose || e.Scene is not null);

    /// <summary>Копию сдвинули, спрятали или убирают: видеокарте её больше не доверяем. Звать можно из любого потока.</summary>
    public void Stir()
    {
        if (Slot >= 0) Group.Release(this);
    }

    private float[]? face;

    /// <summary>Мимика из «Свойств»: название -> сила.</summary>
    public void SetFace(IReadOnlyDictionary<string, float> values)
    {
        face = File.Shapes.Select(name => values.GetValueOrDefault(name)).ToArray();
        ShowShapes([], 0);
    }

    /// <summary>Мимика от контроллера анимаций поверх мимики из «Свойств».</summary>
    public void ShowFace(IReadOnlyDictionary<string, float> values)
    {
        Span<float> all = stackalloc float[File.Shapes.Count];
        face?.CopyTo(all);
        for (int i = 0; i < all.Length; i++) all[i] += values.GetValueOrDefault(File.Shapes[i]);
        TakeStrongest(all);
    }

    /// <summary>Мимика из клипа (номер фигуры и кадры) поверх мимики из «Свойств». Видеокарта берёт четыре самые сильные.</summary>
    public void ShowShapes(IReadOnlyList<(int Shape, float[] Frames)> clip, float part)
    {
        Span<float> all = stackalloc float[File.Shapes.Count];
        face?.CopyTo(all);
        for (int i = 0; i < clip.Count; i++)
        {
            float at = part * (clip[i].Frames.Length - 1);
            int low = Math.Clamp((int)at, 0, clip[i].Frames.Length - 1), high = Math.Min(low + 1, clip[i].Frames.Length - 1);
            all[clip[i].Shape] += clip[i].Frames[low] + (clip[i].Frames[high] - clip[i].Frames[low]) * (at - low);
        }
        TakeStrongest(all);
    }

    private void TakeStrongest(Span<float> all)
    {
        var (numbers, weights) = (new System.Numerics.Vector4(-1), System.Numerics.Vector4.Zero);
        for (int slot = 0; slot < 4; slot++)
        {
            int best = -1;
            for (int n = 0; n < all.Length; n++)
                if (MathF.Abs(all[n]) > .001f && (best < 0 || MathF.Abs(all[n]) > MathF.Abs(all[best])))
                    best = n;
            if (best < 0) break;
            (numbers[slot], weights[slot], all[best]) = (best, all[best], 0);
        }
        if (numbers != pose.Shapes || weights != pose.Weights)
            (Pose.Shapes, Pose.Weights) = (numbers, weights);
    }
}
