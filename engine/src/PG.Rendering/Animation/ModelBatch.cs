using System.Numerics;
using System.Runtime.InteropServices;
using Stride.Engine;
using Stride.Graphics;
using Stride.Rendering;
using Buffer = Stride.Graphics.Buffer;

namespace PG.Rendering.Animation;

/// <summary>Что видеокарта знает об одной копии. Порядок — как в шейдере TransformationSkinning.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct InstanceData
{
    public Vector4 X, Y, Z;             // место в мире
    public Vector4 Frames, Mix;         // четыре кадра с долями и их веса; первый кадр меньше нуля — поза посчитана процессором
    public Vector4 Shapes, Weights;     // мимика: номера и силы
}

/// <summary>Мимика одной детали модели в памяти видеокарты.</summary>
public sealed record ShapeBuffer(Buffer Buffer, int Vertices, IReadOnlyList<string> Names);

/// <summary>Все видимые копии одной модели одного уровня подробности: рисуются одним вызовом на деталь.</summary>
public sealed class ModelBatch
{
    private readonly GraphicsDevice device;
    private readonly ModelComponent component;
    private readonly Dictionary<MeshDraw, ShapeBuffer> shapes;
    private InstanceData[] data = new InstanceData[4];
    private Stride.Core.Mathematics.BoundingBox box;
    private bool dirty;

    public ModelBatch(GraphicsDevice device, Scene scene, Model model, PoseBank poses, Dictionary<MeshDraw, ShapeBuffer> shapes, bool shadowOnly)
    {
        (this.device, this.shapes, Poses) = (device, shapes, poses);
        Instances = Create(data.Length);
        component = new ModelComponent(model) { IsShadowCaster = shadowOnly, Enabled = false };
        if (shadowOnly) component.RenderGroup = ShadowOnly;
        GpuAnimationFeature.Attach(component, this);
        scene.Entities.Add(new Entity("Batch") { component });
    }

    /// <summary>Объекты этой группы видит только свет: сами они не рисуются, а тень бросают.</summary>
    public const RenderGroup ShadowOnly = RenderGroup.Group30;

    /// <summary>Считать все кости и плавность между кадрами; вдали и для тени хватит одной кости.</summary>
    public bool Detailed { get; init; }

    public PoseBank Poses { get; }
    public Buffer Instances { get; private set; }
    public int Count { get; private set; }

    public ShapeBuffer? ShapesOf(Mesh mesh) => shapes.GetValueOrDefault(mesh.Draw);

    public void Begin()
    {
        Count = 0;
        box = Stride.Core.Mathematics.BoundingBox.Empty;
    }

    public void Add(in InstanceData instance, float radius)
    {
        if (Count == data.Length) Array.Resize(ref data, Count * 2);
        data[Count++] = instance;
        var at = new Stride.Core.Mathematics.Vector3(instance.X.W, instance.Y.W, instance.Z.W);
        var size = new Stride.Core.Mathematics.Vector3(radius);
        var mine = new Stride.Core.Mathematics.BoundingBox(at - size, at + size);
        box = Count == 1 ? mine : Stride.Core.Mathematics.BoundingBox.Merge(box, mine);
    }

    public void End()
    {
        dirty = Count > 0;
        if (component.Enabled != dirty) component.Enabled = dirty;
        if (!dirty) return;
        foreach (var mesh in component.Model.Meshes)
            (mesh.BoundingBox, mesh.BoundingSphere) = (box, Stride.Core.Mathematics.BoundingSphere.FromBox(box));
    }

    /// <summary>Отправить копии видеокарте: один раз за кадр.</summary>
    public void Upload(CommandList commands)
    {
        if (!dirty) return;
        dirty = false;
        if (Instances.ElementCount < Count * RowsPerInstance) Instances = Create(data.Length);
        Instances.SetData(commands, (ReadOnlySpan<Vector4>)MemoryMarshal.Cast<InstanceData, Vector4>(data.AsSpan(0, Count)));
    }

    private static int RowsPerInstance => Marshal.SizeOf<InstanceData>() / 16;

    private Buffer Create(int count) => Buffer.New<Vector4>(device, count * RowsPerInstance,
        BufferFlags.ShaderResource | BufferFlags.StructuredBuffer, GraphicsResourceUsage.Dynamic);
}
