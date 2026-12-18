using PG.Rendering;
using Stride.Core.Mathematics;
using Stride.Engine;
using Stride.Graphics;
using Stride.Rendering;
using Buffer = Stride.Graphics.Buffer;

namespace PG.EditorHost;

/// <summary>
/// Рисует отрезки из кода игры (<see cref="DebugDraw"/>: Debug.DrawLine, Gizmos) в слое гизмо.
/// Одна линия-модель на цвет и на «сквозь стены или нет»: цветов у подсказок обычно немного.
/// Буферы растут и переиспользуются — каждый кадр мусора нет.
/// </summary>
public sealed class DebugLinesView(GraphicsDevice device, Scene scene) : IDisposable
{
    private const int FirstCapacity = 256;
    private static readonly BoundingBox Everywhere = new(new Vector3(-1e6f), new Vector3(1e6f));      // не отсекать: отрезки где угодно

    private readonly Dictionary<(PG.Color Color, bool OnTop), Bucket> buckets = [];

    /// <summary>Перед кадром: segments — что показать, visible — видно ли в этом окне.</summary>
    public void Show(IReadOnlyList<DebugDraw.Segment> segments, bool visible, CommandList commands)
    {
        foreach (var bucket in buckets.Values) bucket.Count = 0;
        if (visible)
        {
            foreach (var segment in segments)
            {
                var key = (segment.Color, segment.OnTop);
                if (!buckets.TryGetValue(key, out var bucket)) buckets[key] = bucket = new Bucket(device, scene, segment.Color, segment.OnTop);
                bucket.Add(segment.From.ToStride(), segment.To.ToStride());
            }
        }
        foreach (var bucket in buckets.Values) bucket.Upload(commands);
    }

    public void Dispose()
    {
        foreach (var bucket in buckets.Values) bucket.Dispose();
        buckets.Clear();
    }

    /// <summary>Отрезки одного цвета: точки на процессоре, буфер на видеокарте, модель в сцене.</summary>
    private sealed class Bucket : IDisposable
    {
        private readonly GraphicsDevice device;
        private readonly Entity entity;
        private readonly ModelComponent model;
        private readonly Mesh mesh;
        private VertexPositionNormalTexture[] points = new VertexPositionNormalTexture[FirstCapacity];
        private Buffer buffer;

        public int Count;

        public Bucket(GraphicsDevice device, Scene scene, PG.Color color, bool onTop)
        {
            this.device = device;
            buffer = Buffer.Vertex.New(device, points, GraphicsResourceUsage.Dynamic);
            mesh = new Mesh { Draw = new MeshDraw { PrimitiveType = PrimitiveType.LineList }, BoundingBox = Everywhere, BoundingSphere = BoundingSphere.FromBox(Everywhere) };
            Bind();
            var lines = new Model { mesh };
            lines.Materials.Add(GizmoLines.Paint(device, new Color4(color.r, color.g, color.b, color.a), onTop));
            model = new ModelComponent(lines) { IsShadowCaster = false, RenderGroup = GizmoLayer.Group, Enabled = false };
            entity = new Entity("Debug lines") { model };
            entity.Scene = scene;
        }

        public void Add(Vector3 from, Vector3 to)
        {
            if (Count + 2 > points.Length) Grow();
            points[Count++] = new VertexPositionNormalTexture(from, Vector3.UnitY, Vector2.Zero);
            points[Count++] = new VertexPositionNormalTexture(to, Vector3.UnitY, Vector2.Zero);
        }

        public void Upload(CommandList commands)
        {
            model.Enabled = Count > 0;
            mesh.Draw.DrawCount = Count;
            if (Count > 0) buffer.SetData(commands, (ReadOnlySpan<VertexPositionNormalTexture>)points.AsSpan(0, Count));
        }

        private void Grow()
        {
            Array.Resize(ref points, points.Length * 2);
            buffer.Dispose();
            buffer = Buffer.Vertex.New(device, points, GraphicsResourceUsage.Dynamic);
            Bind();
        }

        private void Bind() => mesh.Draw.VertexBuffers = [new VertexBufferBinding(buffer, VertexPositionNormalTexture.Layout, points.Length)];

        public void Dispose()
        {
            entity.Scene = null;
            buffer.Dispose();
        }
    }
}
