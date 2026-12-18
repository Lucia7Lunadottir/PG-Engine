using System.Numerics;
using Stride.Graphics;
using Stride.Rendering;
using Buffer = Stride.Graphics.Buffer;
using Corner = PG.Rendering.Views.SpriteView.Corner;

namespace PG.Rendering.Views.Skin2D;

/// <summary>Кость при привязке: начало и поворот в координатах спрайта, длина.</summary>
internal readonly record struct BoneRest(Vector2 Place, float Angle, float Length)
{
    /// <summary>Из координат кости в координаты спрайта (как она стояла при привязке).</summary>
    public Matrix4x4 Matrix => Matrix4x4.CreateRotationZ(Angle * MathF.PI / 180) * Matrix4x4.CreateTranslation(Place.X, Place.Y, 0);

    public Vector2 End => Place + Length * new Vector2(MathF.Cos(Angle * MathF.PI / 180), MathF.Sin(Angle * MathF.PI / 180));
}

/// <summary>
/// Сетка спрайта для скиннинга: точки в покое, у каждой — до Influence костей с весами (ближе к кости — больше).
/// Каждый кадр точки двигаются за костями и уходят видеокарте одним буфером.
/// </summary>
internal sealed class SkinGrid : IDisposable
{
    private readonly Corner[] rest;
    private readonly Corner[] moved;
    private readonly Corner[] shown;       // что сейчас в буфере видеокарты
    private readonly int[] bones;          // по Influence на точку: номер кости
    private readonly float[] weights;      // и её вес
    private readonly int influence;
    private Buffer vertices;
    private readonly Buffer indices;

    public MeshDraw Draw { get; }

    public SkinGrid(GraphicsDevice device, SpriteShape shape, int detail, int influence, IReadOnlyList<BoneRest> rests)
    {
        this.influence = influence;
        bool wide = shape.Size.X >= shape.Size.Y;
        int columns = wide ? detail : Math.Max(1, (int)MathF.Round(detail * shape.Size.X / Math.Max(shape.Size.Y, 1e-4f)));
        int rows = wide ? Math.Max(1, (int)MathF.Round(detail * shape.Size.Y / Math.Max(shape.Size.X, 1e-4f))) : detail;
        rest = Points(shape, columns, rows);
        moved = (Corner[])rest.Clone();
        shown = (Corner[])rest.Clone();
        (bones, weights) = Weigh(rest, rests, influence, Math.Max(shape.Size.X, shape.Size.Y));
        var order = Triangles(columns, rows);
        vertices = Buffer.Vertex.New(device, rest);
        indices = Buffer.Index.New(device, order);
        Draw = new MeshDraw
        {
            PrimitiveType = PrimitiveType.TriangleList,
            VertexBuffers = [new VertexBufferBinding(vertices, Corner.Layout, rest.Length)],
            IndexBuffer = new IndexBufferBinding(indices, true, order.Length),
            DrawCount = order.Length,
        };
    }

    /// <summary>
    /// Сдвинуть точки: skins[i] — из покоя кости i в её место сейчас (в координатах спрайта). Новые места уходят новым
    /// буфером (как у земли, TerrainChunk.Refresh): повторную запись в буфер Dynamic кадр не видел, сетка оставалась ровной.
    /// </summary>
    public void Bend(ReadOnlySpan<Matrix4x4> skins, GraphicsDevice device)
    {
        for (int point = 0; point < rest.Length; point++)
        {
            var place = Vector3.Zero;
            var along = Vector3.Zero;
            var from = new Vector3(rest[point].Place.X, rest[point].Place.Y, rest[point].Place.Z);
            var way = new Vector3(rest[point].Tangent.X, 0, 0);                // отражённый спрайт: касательная смотрит назад
            for (int k = 0; k < influence; k++)
            {
                float weight = weights[point * influence + k];
                if (weight <= 0) continue;
                ref readonly var skin = ref skins[bones[point * influence + k]];
                place += weight * Vector3.Transform(from, skin);
                along += weight * Vector3.TransformNormal(way, skin);
            }
            var tangent = along.LengthSquared() > 1e-8f ? Vector3.Normalize(along) : way;      // кость повернулась — выпуклости карты нормалей тоже
            moved[point].Place = new Stride.Core.Mathematics.Vector3(place.X, place.Y, from.Z);
            moved[point].Tangent = new Stride.Core.Mathematics.Vector4(tangent.X, tangent.Y, 0, rest[point].Tangent.W);
        }
        if (moved.AsSpan().SequenceEqual(shown)) return;          // кости не двигались — буфер тот же
        moved.CopyTo(shown, 0);
        var old = vertices;
        vertices = Buffer.Vertex.New(device, moved);
        Draw.VertexBuffers[0] = new VertexBufferBinding(vertices, Corner.Layout, moved.Length);
        old.Dispose();
    }

    private static Corner[] Points(SpriteShape shape, int columns, int rows)
    {
        float left = -shape.Pivot.X * shape.Size.X, bottom = -shape.Pivot.Y * shape.Size.Y;
        float uLeft = shape.Part.X, uRight = shape.Part.X + shape.Part.Z, vTop = shape.Part.Y, vBottom = shape.Part.Y + shape.Part.W;
        if (shape.FlipX) (uLeft, uRight) = (uRight, uLeft);
        if (shape.FlipY) (vTop, vBottom) = (vBottom, vTop);
        var points = new Corner[(columns + 1) * (rows + 1)];
        for (int row = 0; row <= rows; row++)
            for (int column = 0; column <= columns; column++)
            {
                float across = (float)column / columns, up = (float)row / rows;
                points[row * (columns + 1) + column] = new Corner
                {
                    Place = new Stride.Core.Mathematics.Vector3(left + across * shape.Size.X, bottom + up * shape.Size.Y, shape.Toward),
                    Normal = Stride.Core.Mathematics.Vector3.UnitZ,
                    Tangent = new Stride.Core.Mathematics.Vector4(shape.FlipX ? -1 : 1, 0, 0, shape.FlipY ? -1 : 1),
                    Uv = new Stride.Core.Mathematics.Vector2(uLeft + across * (uRight - uLeft), vBottom + up * (vTop - vBottom)),
                };
            }
        return points;
    }

    /// <summary>Треугольники по часовой, если смотреть с +Z (как у SpriteView): лицо к камере 2D.</summary>
    private static int[] Triangles(int columns, int rows)
    {
        var order = new int[columns * rows * 6];
        int at = 0;
        for (int row = 0; row < rows; row++)
            for (int column = 0; column < columns; column++)
            {
                int bottomLeft = row * (columns + 1) + column, bottomRight = bottomLeft + 1, topLeft = bottomLeft + columns + 1, topRight = topLeft + 1;
                foreach (int corner in (int[])[bottomLeft, topRight, bottomRight, bottomLeft, topLeft, topRight]) order[at++] = corner;
            }
        return order;
    }

    /// <summary>Веса: до influence ближайших костей (по расстоянию до отрезка кости), сумма — 1.</summary>
    private static (int[] Bones, float[] Weights) Weigh(Corner[] points, IReadOnlyList<BoneRest> rests, int influence, float size)
    {
        var bones = new int[points.Length * influence];
        var weights = new float[points.Length * influence];
        float soft = Math.Max(size * .02f, 1e-4f);
        var near = new (float Weight, int Bone)[rests.Count];
        for (int point = 0; point < points.Length; point++)
        {
            var at = new Vector2(points[point].Place.X, points[point].Place.Y);
            for (int bone = 0; bone < rests.Count; bone++)
            {
                float distance = Distance(at, rests[bone].Place, rests[bone].End) + soft;
                near[bone] = (1 / (distance * distance * distance * distance), bone);
            }
            Array.Sort(near, (a, b) => b.Weight.CompareTo(a.Weight));
            int used = Math.Min(influence, near.Length);
            float total = 0;
            for (int k = 0; k < used; k++) total += near[k].Weight;
            for (int k = 0; k < used; k++)
            {
                bones[point * influence + k] = near[k].Bone;
                weights[point * influence + k] = near[k].Weight / total;
            }
        }
        return (bones, weights);
    }

    private static float Distance(Vector2 point, Vector2 start, Vector2 end)
    {
        var way = end - start;
        float along = way.LengthSquared() > 0 ? Math.Clamp(Vector2.Dot(point - start, way) / way.LengthSquared(), 0, 1) : 0;
        return Vector2.Distance(point, start + along * way);
    }

    public void Dispose()
    {
        vertices.Dispose();
        indices.Dispose();
    }
}
