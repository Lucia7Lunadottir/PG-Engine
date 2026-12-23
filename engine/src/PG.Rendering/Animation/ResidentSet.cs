using PG.Rendering.Assets;
using PG.Rendering.Impostors;
using Stride.Core.Mathematics;
using Stride.Engine;
using Stride.Graphics;
using Stride.Rendering;
using Buffer = Stride.Graphics.Buffer;

namespace PG.Rendering.Animation;

/// <summary>
/// Копии, которые давно стоят на месте: лес, камни, забор. Список живёт в памяти видеокарты, и видимых каждый кадр выбирает она сама
/// (шейдер PgCulling). Процессор о них не вспоминает, пока кого-нибудь не сдвинут.
/// </summary>
public sealed class ResidentSet : IDisposable
{
    /// <summary>Меньше — не выгодно: процессор справится сам.</summary>
    public const int Least = 128;
    private const int VerifyPart = 64;          // за столько кадров перепроверяются все

    private readonly GraphicsDevice device;
    private readonly List<BatchedModel> models = [];
    private readonly List<ModelComponent> components = [];
    private InstanceData[] data = new InstanceData[Least];
    private Buffer? all;
    private bool changed;
    private int? given;                         // сколько копий дал код игры; null — копии ведёт движок
    private BoundingBox givenBox;
    private int verified;
    private readonly Scene scene;
    private readonly bool shadows;

    public ResidentSet(GraphicsDevice device, Scene scene, LoadedModel file, Func<int, bool, Model> assemble, bool shadows, int[] outlined, ImpostorJob? impostor = null)
    {
        (this.device, this.scene, this.shadows, File, Outlined) = (device, scene, shadows, file, outlined);
        Impostor = impostor is null ? null : new ResidentImpostor(impostor, file.LevelCount);
        for (int level = 0; level < file.LevelCount; level++)
        {
            Show(scene, assemble(level, false), level, shadow: false);
            if (shadows) Show(scene, assemble(level, true), level, shadow: true);
        }
        Center = ((file.Min + file.Max) / 2).ToStride();
        Radius = (file.Max - file.Min).Length() / 2 * 1.3f;
        Draws = [.. Enumerable.Range(0, file.LevelCount).SelectMany(level => file.Parts.Select(p => p.Levels[Math.Min(level, p.Levels.Length - 1)].Draw)),
                 .. impostor is null ? [] : file.Parts.Select(_ => impostor.Quad.Draw)];       // у impostor одна сетка на все детали
    }

    public void Dispose()
    {
        foreach (var component in components)
            if (component.Entity is { } entity) entity.Scene = null;
        all?.Dispose();
        foreach (var view in Views.Values) view.Dispose();
    }

    public LoadedModel File { get; }

    /// <summary>Детали с обводкой: она рисуется той же сеткой второй раз.</summary>
    private int[] Outlined { get; }

    /// <summary>Которой детали принадлежит сетка с этим номером.</summary>
    internal int PartOf(int mesh) => mesh < File.Parts.Count ? mesh : Outlined[mesh - File.Parts.Count];

    /// <summary>Самый дальний уровень — снимки модели; null — у этих копий его нет.</summary>
    public ResidentImpostor? Impostor { get; }

    /// <summary>Сколько уровней в списках видеокарты: уровни модели и, если есть, impostor.</summary>
    public int Levels => File.LevelCount + (Impostor is null ? 0 : 1);

    public Vector3 Center { get; }
    public float Radius { get; }

    /// <summary>Пороги LOD модели в долях Radius (LodScreens): их сравнивает шейдер отбора. Пусто — по треугольникам.</summary>
    public float[] Screens => screens ??= File.Lod.InParts(Radius, File.Max - File.Min);

    /// <summary>Ниже этой доли (в долях Radius) не рисовать — по списку уровней; без списка — ниже последнего порога.</summary>
    public float Cull => File.Lod.CullIn(Radius, File.Max - File.Min);

    /// <summary>
    /// Ниже какой доли — импостор (0 — нет): по списку уровней — ниже последней строки, если в настройках «Импостор»; без
    /// списка — прежний общий порог <see cref="Impostors.Impostors.Part"/>.
    /// </summary>
    public float ImpostorPart => Impostor is not { Part: > 0 } ? 0 : !File.Lod.Planned ? Impostor.Part
        : File.Lod.Impostor && Screens.Length > 0 ? Screens[^1] : 0;
    private float[]? screens;
    public int Count => given ?? models.Count;
    public int Capacity => data.Length;

    /// <summary>Настоящие сетки: уровень за уровнем, в уровне — деталь за деталью.</summary>
    internal MeshDraw[] Draws { get; }

    /// <summary>Для каждой камеры и каждой карты теней — свой список видимых.</summary>
    internal Dictionary<RenderView, ResidentView> Views { get; } = [];

    /// <summary>Копия сетки, которую Stride готовит, но сам не рисует: число треугольников и копий назовёт видеокарта.</summary>
    public static MeshDraw Indirect(MeshDraw from) => new()
    {
        PrimitiveType = from.PrimitiveType,
        VertexBuffers = from.VertexBuffers,
        IndexBuffer = from.IndexBuffer,
        StartLocation = from.StartLocation,
        DrawCount = 0,
    };

    internal static Matrix PlaceOf(BatchedModel model)
    {
        model.Entity.Transform.UpdateLocalMatrix();
        return model.Entity.Transform.LocalMatrix;
    }

    private void Show(Scene scene, Model model, int level, bool shadow)
    {
        var component = new ModelComponent(model) { IsShadowCaster = shadow, Enabled = false };
        if (shadow) component.RenderGroup = ModelBatch.ShadowOnly;
        GpuAnimationFeature.Attach(component, new ResidentPart(this, model, level));
        GpuParts.Name(component, File.Name);
        scene.Entities.Add(new Entity("Resident") { component });
        components.Add(component);
    }

    internal void Add(BatchedModel model)
    {
        if (models.Count == data.Length) Array.Resize(ref data, data.Length * 2);
        model.Slot = models.Count;
        data[models.Count] = BatchGroup.Describe(model.Settled, model.OwnPose, true);
        models.Add(model);
        changed = true;
    }

    /// <summary>Список копий дал код игры.</summary>
    public void Replace(MeshInstance[] items, int count)
    {
        if (data.Length < count) data = new InstanceData[Math.Max(count, data.Length * 2)];
        given = count;
        changed = true;
        System.Numerics.Vector3 low = new(float.MaxValue), high = new(float.MinValue);
        for (int i = 0; i < count; i++)
        {
            ref readonly var one = ref items[i];
            var m = System.Numerics.Matrix4x4.CreateScale(one.Scale) * System.Numerics.Matrix4x4.CreateFromQuaternion(one.Rotation) * System.Numerics.Matrix4x4.CreateTranslation(one.Position);
            data[i] = new InstanceData
            {
                X = new(m.M11, m.M21, m.M31, m.M41),
                Y = new(m.M12, m.M22, m.M32, m.M42),
                Z = new(m.M13, m.M23, m.M33, m.M43),
                Mix = System.Numerics.Vector4.UnitX, Shapes = one.Data,
            };
            data[i].Stay();
            var scale = System.Numerics.Vector3.Abs(one.Scale);
            var reach = new System.Numerics.Vector3((Radius * 1.5f + Center.Length()) * Math.Max(scale.X, Math.Max(scale.Y, scale.Z)));
            low = System.Numerics.Vector3.Min(low, one.Position - reach);
            high = System.Numerics.Vector3.Max(high, one.Position + reach);
        }
        givenBox = new BoundingBox(low.ToStride(), high.ToStride());
    }

    internal void Remove(BatchedModel model)
    {
        int last = models.Count - 1;
        (models[model.Slot], data[model.Slot]) = (models[last], data[last]);
        models[model.Slot].Slot = model.Slot;
        models.RemoveAt(last);
        model.Slot = -1;
        changed = true;
    }

    /// <summary>Страховка: если кого-то сдвинули и не сказали, за секунду это заметим.</summary>
    internal void Verify()
    {
        for (int i = Math.Min(models.Count, models.Count / VerifyPart + 1); i > 0 && models.Count > 0; i--)
        {
            var model = models[verified++ % models.Count];
            if (!model.Plain || model.Settled != PlaceOf(model)) model.Stir();
        }
    }

    /// <summary>Перед кадром.</summary>
    public void Refresh()
    {
        Impostor?.Attach((model, level, shadow) => Show(scene, model, level, shadow), shadows);
        bool any = Count > 0;
        foreach (var component in components)
            if (component.Enabled != any) component.Enabled = any;
        if (!changed || !any) return;
        if (given is not null)
        {
            Surround(givenBox);
            return;
        }
        Vector3 low = new(float.MaxValue), high = new(float.MinValue);
        for (int i = 0; i < models.Count; i++)
        {
            ref readonly var m = ref models[i].Settled;
            float size = Radius * 1.5f * Math.Max(m.Row1.Length(), Math.Max(m.Row2.Length(), m.Row3.Length()));
            var at = Vector3.TransformCoordinate(Center, m);
            low = Vector3.Min(low, at - new Vector3(size));
            high = Vector3.Max(high, at + new Vector3(size));
        }
        Surround(new BoundingBox(low, high));
    }

    private void Surround(in BoundingBox box)
    {
        foreach (var component in components)
            foreach (var mesh in component.Model.Meshes)
                (mesh.BoundingBox, mesh.BoundingSphere) = (box, BoundingSphere.FromBox(box));
    }

    /// <summary>Список копий в памяти видеокарты.</summary>
    internal Buffer All(CommandList commands)
    {
        int rows = System.Runtime.InteropServices.Marshal.SizeOf<InstanceData>() / 16;
        if (all is null || all.ElementCount < data.Length * rows)
        {
            all?.Dispose();
            all = Buffer.New<System.Numerics.Vector4>(device, data.Length * rows, BufferFlags.ShaderResource | BufferFlags.StructuredBuffer, GraphicsResourceUsage.Default);
            changed = true;
        }
        if (changed)
            all.SetData(commands, (ReadOnlySpan<System.Numerics.Vector4>)System.Runtime.InteropServices.MemoryMarshal.Cast<InstanceData, System.Numerics.Vector4>(data.AsSpan(0, Count)));
        changed = false;
        return all;
    }

    internal ResidentView ViewOf(RenderView view)
    {
        if (!Views.TryGetValue(view, out var found)) Views[view] = found = new ResidentView(device, this);
        return found;
    }
}

/// <summary>Что дать шейдеру TransformationSkinning.</summary>
public readonly record struct IndirectBinding(Buffer Poses, Buffer Instances, Buffer Visible, Vector4 Mesh, Vector4 Resident);

/// <summary>Модель, у которой число копий называет видеокарта.</summary>
public abstract class IndirectPart
{
    /// <summary>Перед рисованием: пусть видеокарта посчитает.</summary>
    public abstract IndirectBinding Prepare(RenderDrawContext context, RenderView view, ResidentCulling culling);

    /// <summary>Где лежит её приказ «нарисуй».</summary>
    public abstract (Buffer Orders, int Offset) Order(RenderView view, Mesh mesh);
}

/// <summary>Один уровень подробности осевших копий: картинка или тень.</summary>
public sealed class ResidentPart(ResidentSet set, Model model, int level) : IndirectPart
{
    public override IndirectBinding Prepare(RenderDrawContext context, RenderView view, ResidentCulling culling)
    {
        var seen = culling.Run(context, set, view);
        var poses = set.File.Poses!;
        bool flat = set.Impostor?.Level == level;           // квадрат impostor: шейдер повернёт его к камере
        return new(poses.Buffer, set.All(context.CommandList), seen.Visible, new Vector4(poses.Bones, 0, 0, 0), new Vector4(1, level * seen.Capacity, flat ? 1 : 0, flat ? set.Impostor!.Radius : 0));
    }

    public override (Buffer, int) Order(RenderView view, Mesh mesh)
    {
        var seen = set.ViewOf(view);
        return (seen.Orders, seen.OrderOffset(level, set.PartOf(model.Meshes.IndexOf(mesh))));
    }
}

/// <summary>Кого видит одна камера или одна карта теней.</summary>
public sealed class ResidentView(GraphicsDevice device, ResidentSet set) : IDisposable
{
    /// <summary>Столько чисел занимает приказ «нарисуй»: вершин, копий, с какой вершины, сдвиг, с какой копии.</summary>
    public const int OrderSize = 5;

    private readonly uint[] empty = [.. set.Draws.SelectMany(d => new[] { (uint)d.DrawCount, 0u, (uint)d.StartLocation, 0u, 0u })];

    /// <summary>Номера видимых копий: у каждого уровня своё место на всех.</summary>
    public Buffer Visible { get; private set; } = null!;

    public Buffer Orders { get; } = Buffer.New(device, set.Draws.Length * OrderSize * 4, 4, BufferFlags.ArgumentBuffer | BufferFlags.UnorderedAccess | BufferFlags.ShaderResource | BufferFlags.StructuredBuffer, GraphicsResourceUsage.Default);

    public int Capacity { get; private set; }

    /// <summary>В каком кадре считали в последний раз.</summary>
    public long Frame { get; set; } = -1;

    public int OrderOffset(int level, int part) => (level * set.File.Parts.Count + part) * OrderSize * 4;

    public void Dispose()
    {
        Visible?.Dispose();
        Orders.Dispose();
    }

    /// <summary>Пока никого не видно.</summary>
    public void Clear(CommandList commands)
    {
        if (Capacity < set.Capacity)
        {
            Visible?.Dispose();
            Capacity = set.Capacity;
            Visible = Buffer.New<uint>(device, Capacity * set.Levels, BufferFlags.UnorderedAccess | BufferFlags.ShaderResource | BufferFlags.StructuredBuffer, GraphicsResourceUsage.Default);
        }
        Orders.SetData(commands, (ReadOnlySpan<uint>)empty);
    }
}
