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

    internal BatchedModel(LoadedModel file) => (File, Pose) = (file, new SkinPose(file.Poses!));

    [DataMemberIgnore] public LoadedModel File { get; } = null!;
    [DataMemberIgnore] public SkinPose Pose { get; } = null!;
    [DataMemberIgnore] public bool Visible { get; set; } = true;
    [DataMemberIgnore] internal int Level;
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
                if (MathF.Abs(all[n]) > .001f && (best < 0 || MathF.Abs(all[n]) > MathF.Abs(all[best]))) best = n;
            if (best < 0) break;
            (numbers[slot], weights[slot], all[best]) = (best, all[best], 0);
        }
        (Pose.Shapes, Pose.Weights) = (numbers, weights);
    }
}

/// <summary>Одинаковые модели с одинаковыми материалами: по пачке на каждый уровень подробности.</summary>
public sealed class BatchGroup(LoadedModel file, ModelBatch[] levels, ModelBatch[] shadows)
{
    private const float Detail = .045f;          // треугольников на пиксель квадрата вокруг модели при экране высотой 1080
    private const float ShadowFrom = .05f;      // кто мельче этой доли экрана, тень не бросает: её всё равно не видно
    private const int ShadowSkip = 2;           // тени хватает модели на столько уровней проще
    private const float Calm = 1.2f;            // обратно к подробной — чуть позже, чтобы не мигала
    internal const int FullBones = 4;            // дальше этого уровня хватит одной кости на вершину

    private readonly List<BatchedModel> members = [];
    private readonly Vector3 center = ((file.Min + file.Max) / 2).ToStride();
    private readonly float radius = (file.Max - file.Min).Length() / 2 * 1.3f;

    internal void Add(BatchedModel model) => members.Add(model);

    internal void Collect(in CameraCone cone)
    {
        foreach (var batch in levels) batch.Begin();
        foreach (var batch in shadows) batch.Begin();
        for (int i = members.Count - 1; i >= 0; i--)
        {
            var model = members[i];
            if (model.Entity is not { } entity)
            {
                members[i] = members[^1];       // объект убрали
                members.RemoveAt(members.Count - 1);
                continue;
            }
            if (!model.Visible || entity.Scene is null) continue;
            entity.Transform.UpdateLocalMatrix();
            var world = entity.Transform.Parent is null ? entity.Transform.LocalMatrix : Parented(entity);
            float size = radius * Math.Max(world.Row1.Length(), Math.Max(world.Row2.Length(), world.Row3.Length()));
            Vector3.TransformCoordinate(in center, in world, out var middle);
            if (!cone.Sees(middle, size, out float part)) continue;
            model.Level = LevelFor(part, model.Level);
            var data = Data(world, model.Pose, model.Level < FullBones);
            levels[model.Level].Add(data, size * 1.5f);
            if (shadows.Length == 0 || part < ShadowFrom) continue;
            data.Weights = default;
            shadows[Math.Min(model.Level + ShadowSkip, shadows.Length - 1)].Add(data, size * 1.5f);
        }
        foreach (var batch in levels) batch.End();
        foreach (var batch in shadows) batch.End();
    }

    private static Matrix Parented(Entity entity)
    {
        entity.Transform.UpdateWorldMatrix();
        return entity.Transform.WorldMatrix;
    }

    private int LevelFor(float part, int now)
    {
        float wanted = Detail * (part * 1080) * (part * 1080);
        int level = levels.Length - 1;
        while (level > 0 && file.Triangles[level] < wanted * (level < now ? 1 / Calm : 1)) level--;
        return level;
    }

    private static InstanceData Data(in Matrix m, SkinPose pose, bool full)
    {
        return new InstanceData
        {
            X = new(m.M11, m.M21, m.M31, m.M41), Y = new(m.M12, m.M22, m.M32, m.M42), Z = new(m.M13, m.M23, m.M33, m.M43),
            Frames = pose.Frames, Mix = pose.FrameWeights,
            Shapes = pose.Shapes, Weights = full ? pose.Weights : default,
        };
    }
}

/// <summary>Что видит камера.</summary>
public readonly struct CameraCone(Matrix view, float fieldOfView, float aspect, float far)
{
    /// <summary>Невидимый объект ещё может бросать видимую тень.</summary>
    private const float ShadowRoom = 4f;

    private readonly float tanY = MathF.Tan(MathUtil.DegreesToRadians(fieldOfView) / 2);

    /// <summary>part — какую долю высоты экрана занимает.</summary>
    public bool Sees(Vector3 at, float radius, out float part)
    {
        float x = at.X * view.M11 + at.Y * view.M21 + at.Z * view.M31 + view.M41;
        float y = at.X * view.M12 + at.Y * view.M22 + at.Z * view.M32 + view.M42;
        float depth = -(at.X * view.M13 + at.Y * view.M23 + at.Z * view.M33 + view.M43);
        part = radius / Math.Max(.01f, depth * tanY);
        float room = radius * 1.5f + ShadowRoom, reach = Math.Max(0, depth) * tanY;
        return depth > -room && depth < far + room && MathF.Abs(y) < reach + room && MathF.Abs(x) < reach * aspect + room;
    }
}

/// <summary>Все пачки сцены.</summary>
public sealed class ModelBatches(GraphicsDevice device, Scene scene)
{
    private readonly record struct Key(LoadedModel File, int Looks, bool Shadows);

    private readonly Dictionary<Key, List<(Material[] Looks, BatchGroup Group)>> groups = [];

    public BatchedModel Create(LoadedModel file, Material[] looks, bool shadows)
    {
        var key = new Key(file, looks.Aggregate(0, (h, m) => HashCode.Combine(h, m.GetHashCode())), shadows);
        if (!groups.TryGetValue(key, out var same)) groups[key] = same = [];
        var group = same.FirstOrDefault(g => g.Looks.SequenceEqual(looks)).Group;
        if (group is null) same.Add((looks, group = Make(file, looks, shadows)));
        var model = new BatchedModel(file);
        group.Add(model);
        return model;
    }

    private BatchGroup Make(LoadedModel file, Material[] looks, bool shadows)
    {
        var shapes = file.Parts.Where(p => p.Shapes is not null).SelectMany(p => p.Levels.Select(l => (l.Draw, p.Shapes!))).ToDictionary(p => p.Draw, p => p.Item2);
        ModelBatch[] All(bool shadowOnly) => Enumerable.Range(0, file.LevelCount).Select(level =>
        {
            var model = new Model();
            for (int i = 0; i < file.Parts.Count; i++)
            {
                var mesh = file.Parts[i].Levels[Math.Min(level, file.Parts[i].Levels.Length - 1)];
                model.Meshes.Add(new Mesh(mesh) { MaterialIndex = model.Materials.Count });
                model.Materials.Add(looks[i]);
            }
            return new ModelBatch(device, scene, model, file.Poses!, shapes, shadowOnly) { Detailed = !shadowOnly && level < BatchGroup.FullBones };
        }).ToArray();
        return new BatchGroup(file, All(false), shadows ? All(true) : []);
    }

    /// <summary>Перед кадром: собрать, кого и как подробно рисовать.</summary>
    public void Collect(in CameraCone cone)
    {
        foreach (var same in groups.Values)
            foreach (var (_, group) in same) group.Collect(cone);
    }
}
