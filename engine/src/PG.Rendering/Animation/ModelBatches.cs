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

/// <summary>Одинаковые модели с одинаковыми материалами: по пачке на каждый уровень подробности.</summary>
public sealed class BatchGroup(LoadedModel file, ModelBatch[] levels, ModelBatch[] shadows)
{
    internal static float Detail => .045f * Quality.Now.Detail;        // треугольников на пиксель квадрата вокруг модели при экране высотой 1080
    internal const float ShadowFrom = .05f;      // кто мельче этой доли экрана, тень не бросает: её всё равно не видно
    internal const int ShadowSkip = 2;           // тени хватает модели на столько уровней проще
    private const float Calm = 1.2f;            // обратно к подробной — чуть позже, чтобы не мигала
    private const int CheckEvery = 30;
    private const int Many = 1024, Portion = 256;       // с такой толпы выгодно занять несколько ядер; столько копий достаётся ядру за раз
    internal const int FullBones = 4;            // дальше этого уровня хватит одной кости на вершину

    private static readonly ParallelOptions Threads = new() { MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount / 2, 1, 6) };
    private readonly List<BatchedModel> members = [];
    private readonly List<BatchedModel> returned = [];
    private ResidentSet? resident;
    private int calm;
    private readonly Vector3 center = ((file.Min + file.Max) / 2).ToStride();
    private readonly float reach = ((file.Min + file.Max) / 2).Length() + (file.Max - file.Min).Length() / 2 * 1.3f;
    private readonly float radius = (file.Max - file.Min).Length() / 2 * 1.3f;
    private float[]? screens;           // пороги LOD модели в долях этого радиуса (LodScreens); пусто — по треугольникам

    internal Func<ResidentSet>? MakeResident;

    /// <summary>С какого числа неподвижных копий переезжать в память видеокарты. У моделей с галочкой Impostor — с одной:
    /// снимок вдали есть только у осевших (её 12.12: одиночные деревья и скалы).</summary>
    internal int SettleFrom = ResidentSet.Least;

    /// <summary>Ни одной копии не осталось.</summary>
    internal bool IsEmpty
    {
        get
        {
            RemoveGone();
            lock (returned) return members.Count == 0 && returned.Count == 0 && resident is not { Count: > 0 };
        }
    }

    internal void Dispose()
    {
        foreach (var batch in batches) batch.Dispose();
        resident?.Dispose();
    }

    internal void Add(BatchedModel model)
    {
        model.Group = this;
        members.Add(model);
    }

    /// <summary>Копия ожила: снова её считает процессор.</summary>
    internal void Release(BatchedModel model)
    {
        lock (returned)
        {
            if (model.Slot < 0) return;
            resident!.Remove(model);
            returned.Add(model);
        }
    }

    /// <summary>Иногда: кто давно не двигался, переезжает в память видеокарты. Дальше за него процессор не платит ничего.</summary>
    private void Settle()
    {
        lock (returned)
        {
            members.AddRange(returned);
            returned.Clear();
        }
        resident?.Verify();
        if (++calm % (SettleFrom == 1 ? 1 : CheckEvery) != 0) return;      // со снимком — каждый кадр: в «Сцене» кадров мало
        int still = 0;
        foreach (var model in members)
            if (IsStill(model)) still++;
        if (still >= SettleFrom || resident is { Count: > 0 } && still > 0)
        {
            resident ??= MakeResident?.Invoke();
            if (resident is null) return;
            for (int i = members.Count - 1; i >= 0; i--)
            {
                if (!IsStill(members[i])) continue;
                resident.Add(members[i]);
                members[i] = members[^1];
                members.RemoveAt(members.Count - 1);
            }
        }
        foreach (var model in members)
            if (model.Plain) model.Settled = ResidentSet.PlaceOf(model);
    }

    private static bool IsStill(BatchedModel model) => model.Plain && model.Settled == ResidentSet.PlaceOf(model);

    /// <summary>Что решили про одну копию: номера пачек для картинки и для тени; меньше нуля — нигде.</summary>
    private struct Verdict { public int Look, Shadow; }

    /// <summary>Сколько копий кусок списка кладёт в одну пачку, с какого места и где они стоят.</summary>
    private struct Share
    {
        public int Count, Start;
        public Vector3 Low, High;
    }

    private readonly ModelBatch[] batches = [.. levels, .. shadows];
    private Verdict[] verdicts = [];
    private Share[] shares = [];
    private CameraCone cone;

    /// <summary>Сначала все ядра решают, кто виден; потом считаем, где чьё место; потом все разом пишут каждый в своё.</summary>
    internal void Collect(in CameraCone view)
    {
        cone = view;
        RemoveGone();
        Settle();
        resident?.Refresh();
        int parts = (members.Count + Portion - 1) / Portion;
        if (verdicts.Length < members.Count)
            verdicts = new Verdict[Math.Max(members.Count, verdicts.Length * 2)];
        if (shares.Length < parts * batches.Length)
            shares = new Share[Math.Max(parts * batches.Length, shares.Length * 2)];
        Everyone(parts, judge ??= Judge);
        for (int n = 0; n < batches.Length; n++) Divide(n, parts);
        Everyone(parts, write ??= Write);
        foreach (var batch in batches) batch.End();
    }

    private Action<int>? judge, write;

    private void Everyone(int parts, Action<int> work)
    {
        if (members.Count >= Many) Parallel.For(0, parts, Threads, work);
        else
            for (int part = 0; part < parts; part++) work(part);
    }

    private void Divide(int batch, int parts)
    {
        int total = 0;
        Vector3 low = new(float.MaxValue), high = new(float.MinValue);
        for (int part = 0; part < parts; part++)
        {
            ref var share = ref shares[part * batches.Length + batch];
            share.Start = total;
            total += share.Count;
            if (share.Count == 0) continue;
            Vector3.Min(ref low, ref share.Low, out low);
            Vector3.Max(ref high, ref share.High, out high);
        }
        batches[batch].Reserve(total, new BoundingBox(low, high));
    }

    private void RemoveGone()
    {
        for (int i = members.Count - 1; i >= 0; i--)
        {
            if (members[i].Entity is not null) continue;
            members[i] = members[^1];       // объект убрали
            members.RemoveAt(members.Count - 1);
        }
    }

    private void Judge(int part)
    {
        var mine = shares.AsSpan(part * batches.Length, batches.Length);
        mine.Fill(new Share { Low = new(float.MaxValue), High = new(float.MinValue) });
        for (int i = part * Portion; i < Math.Min((part + 1) * Portion, members.Count); i++)
        {
            var model = members[i];
            ref var v = ref verdicts[i];
            v.Look = v.Shadow = -1;
            if (!model.Visible || !model.Shown) continue;
            var entity = model.Entity;
            var at = entity.Transform;
            if (at.Parent is null)
            {
                // сначала грубо и дёшево: большинство объектов за кадром
                float most = Math.Max(MathF.Abs(at.Scale.X), Math.Max(MathF.Abs(at.Scale.Y), MathF.Abs(at.Scale.Z)));
                if (!cone.Sees(at.Position, reach * most, out _)) continue;
                at.UpdateLocalMatrix();
            }
            else at.UpdateWorldMatrix();
            ref readonly var world = ref Place(entity);
            float size = radius * Math.Max(world.Row1.Length(), Math.Max(world.Row2.Length(), world.Row3.Length()));
            Vector3.TransformCoordinate(in center, in world, out var middle);
            if (!cone.Sees(middle, size, out float share)) continue;
            int level = LevelFor(share, model.Level);
            if (level < 0)
                continue;                   // ниже последнего порога LOD — не рисуется, как Culled у LOD Group
            v.Look = model.Level = level;
            if (shadows.Length > 0 && share >= ShadowFrom)
                v.Shadow = levels.Length + Math.Min(v.Look + ShadowSkip, shadows.Length - 1);
            Put(ref mine[v.Look], middle, size);
            if (v.Shadow >= 0) Put(ref mine[v.Shadow], middle, size);
        }
    }

    private static void Put(ref Share share, Vector3 at, float size)
    {
        var room = new Vector3(size * 1.5f);
        share.Count++;
        share.Low = Vector3.Min(share.Low, at - room);
        share.High = Vector3.Max(share.High, at + room);
    }

    private void Write(int part)
    {
        var mine = shares.AsSpan(part * batches.Length, batches.Length);
        for (int i = part * Portion; i < Math.Min((part + 1) * Portion, members.Count); i++)
        {
            var (look, shadow) = (verdicts[i].Look, verdicts[i].Shadow);
            if (look < 0) continue;
            ref var data = ref batches[look].Data[mine[look].Start++];
            data = Describe(Place(members[i].Entity), members[i].OwnPose, look < FullBones);
            if (shadow < 0) continue;
            ref var copy = ref batches[shadow].Data[mine[shadow].Start++];
            copy = data;
            copy.Weights = default;
        }
    }

    private static ref readonly Matrix Place(Entity entity)
    {
        if (entity.Transform.Parent is null) return ref entity.Transform.LocalMatrix;
        return ref entity.Transform.WorldMatrix;
    }

    private int LevelFor(float part, int now)
    {
        screens ??= file.Lod.InParts(radius, file.Max - file.Min);
        if (screens.Length > 0) return LodScreens.Level(screens, part, levels.Length, now, file.Lod.CullIn(radius, file.Max - file.Min));
        float wanted = Detail * (part * 1080) * (part * 1080);
        int level = levels.Length - 1;
        while (level > 0 && file.Triangles[level] < wanted * (level < now ? 1 / Calm : 1)) level--;
        return level;
    }

    internal static InstanceData Describe(in Matrix m, SkinPose pose, bool full)
    {
        return new InstanceData
        {
            X = new(m.M11, m.M21, m.M31, m.M41),
            Y = new(m.M12, m.M22, m.M32, m.M42),
            Z = new(m.M13, m.M23, m.M33, m.M43),
            Frames = pose.Frames, Mix = pose.FrameWeights,
            Shapes = pose.Shapes, Weights = full ? pose.Weights : default,
        };
    }
}

/// <summary>Что видит камера.</summary>
public readonly struct CameraCone(Matrix view, float fieldOfView, float aspect, float far)
{
    /// <summary>Невидимый объект ещё может бросать видимую тень.</summary>
    internal const float ShadowRoom = 4f;

    private readonly float tanY = MathF.Tan(MathUtil.DegreesToRadians(fieldOfView) / 2);

    /// <summary>Взгляды из отражений.</summary>
    public CameraCone[]? Others { get; init; }

    /// <summary>part — какую долю высоты экрана занимает.</summary>
    public bool Sees(Vector3 at, float radius, out float part)
    {
        if (SeesItself(at, radius, out part)) return true;
        for (int i = 0; i < (Others?.Length ?? 0); i++)
            if (Others![i].SeesItself(at, radius, out part)) return true;
        return false;
    }

    private bool SeesItself(Vector3 at, float radius, out float part)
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
public sealed class ModelBatches(GraphicsDevice device, Scene scene, Func<Material, IReadOnlyList<Material>> extras)
{
    private readonly record struct Key(LoadedModel File, int Looks, bool Shadows, Impostors.ImpostorJob? Impostor);

    private readonly Dictionary<Key, List<(Material[] Looks, BatchGroup Group)>> groups = [];

    /// <summary>impostor — снимок вдали у осевших копий (галочка Impostor у MeshRenderer); с ним и без — разные пачки.</summary>
    public BatchedModel Create(LoadedModel file, Material[] looks, bool shadows, Impostors.ImpostorJob? impostor = null)
    {
        var key = new Key(file, looks.Aggregate(0, (h, m) => HashCode.Combine(h, m.GetHashCode())), shadows, impostor);
        if (!groups.TryGetValue(key, out var same)) groups[key] = same = [];
        var group = same.FirstOrDefault(g => g.Looks.SequenceEqual(looks)).Group;
        if (group is null) same.Add((looks, group = Make(file, looks, shadows, impostor)));
        var model = new BatchedModel(file);
        group.Add(model);
        return model;
    }

    /// <summary>Список копий, который ведёт код игры.</summary>
    public ResidentSet Instances(LoadedModel file, Material[] looks, bool shadows, Impostors.ImpostorJob? impostor = null) => Make(file, looks, shadows, batches: false, impostor).Set!;

    private BatchGroup Make(LoadedModel file, Material[] looks, bool shadows, Impostors.ImpostorJob? impostor) => Make(file, looks, shadows, batches: true, impostor).Group!;

    private (BatchGroup? Group, ResidentSet? Set) Make(LoadedModel file, Material[] looks, bool shadows, bool batches, Impostors.ImpostorJob? impostor = null)
    {
        var shapes = file.Parts.Where(p => p.Shapes is not null).SelectMany(p => p.Levels.Select(l => (l.Draw, p.Shapes!))).ToDictionary(p => p.Draw, p => p.Item2);
        // сначала все детали, потом обводка тех, у кого она есть; тени обводка не нужна
        // обводка и оболочки меха — та же сетка детали ещё раз (Materials.ExtrasOf)
        var more = Enumerable.Range(0, looks.Length).SelectMany(i => extras(looks[i]).Select(m => (Part: i, Look: m))).ToArray();
        int[] outlined = [.. more.Select(m => m.Part)];
        Model Assemble(int level, bool indirect, bool shadowOnly)
        {
            var model = new Model();
            void Add(int i, Material look)
            {
                var mesh = new Mesh(file.Parts[i].Levels[Math.Min(level, file.Parts[i].Levels.Length - 1)]) { MaterialIndex = model.Materials.Count };
                if (indirect) mesh.Draw = ResidentSet.Indirect(mesh.Draw);
                model.Meshes.Add(mesh);
                model.Materials.Add(look);
            }
            for (int i = 0; i < file.Parts.Count; i++) Add(i, looks[i]);
            if (!shadowOnly)
                foreach (var (i, look) in more) Add(i, look);
            return model;
        }
        ResidentSet Resident() => new(device, scene, file, (level, shadow) => Assemble(level, true, shadow), shadows, outlined, impostor);
        if (!batches) return (null, Resident());
        ModelBatch[] All(bool shadowOnly) => Enumerable.Range(0, file.LevelCount).Select(level =>
            new ModelBatch(device, scene, Assemble(level, false, shadowOnly), file.Poses!, shapes, shadowOnly, file.Name) { Detailed = !shadowOnly && level < BatchGroup.FullBones }).ToArray();
        return (new BatchGroup(file, All(false), shadows ? All(true) : []) { MakeResident = Resident, SettleFrom = impostor is null ? ResidentSet.Least : 1 }, null);
    }

    /// <summary>Убрать пачки, в которых никого не осталось.</summary>
    public void Trim()
    {
        foreach (var key in groups.Keys.ToList())
        {
            foreach (var (_, group) in groups[key].Where(g => g.Group.IsEmpty)) group.Dispose();
            groups[key].RemoveAll(g => g.Group.IsEmpty);
            if (groups[key].Count == 0) groups.Remove(key);
        }
    }

    /// <summary>Перед кадром: собрать, кого и как подробно рисовать.</summary>
    public void Collect(in CameraCone cone)
    {
        foreach (var same in groups.Values)
            foreach (var (_, group) in same) group.Collect(cone);
    }
}
