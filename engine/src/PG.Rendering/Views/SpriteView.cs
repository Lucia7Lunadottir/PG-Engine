using System.Runtime.InteropServices;
using PG.Core;
using PG.Rendering.Assets;
using Stride.Core.Mathematics;
using Stride.Engine;
using Stride.Graphics;
using Stride.Rendering;
using Buffer = Stride.Graphics.Buffer;

namespace PG.Rendering.Views;

/// <summary>
/// Компонент SpriteRenderer: прямоугольник с куском картинки в плоскости XY объекта, лицом к +Z. Сетка одна на каждый
/// размер и кусок (спрайты с одной картинкой и кадром делят её), материал — общий у одинаковых.
/// </summary>
public sealed class SpriteView(GraphicsDevice device, AssetLibrary assets) : IComponentView
{
    /// <summary>Шаг глубины одного SortingOrder: спрайт с большим номером чуть ближе к камере.</summary>
    public const float OrderStep = .001f;

    private readonly Dictionary<Shape, Mesh> meshes = [];

    public string Component => "SpriteRenderer";

    public void Show(Entity entity, ComponentReader values)
    {
        var picture = assets.Picture(values.Text("Sprite", ""));
        var whole = picture is null ? new System.Numerics.Vector2(100, 100) : new System.Numerics.Vector2(picture.Width, picture.Height);
        var corner = values.Vector2("RectPosition", System.Numerics.Vector2.Zero);
        var size = values.Vector2("RectSize", System.Numerics.Vector2.Zero);
        var rect = new System.Numerics.Vector4(corner, size.X, size.Y);
        if (rect.Z <= 0 || rect.W <= 0) rect = new System.Numerics.Vector4(0, 0, whole.X, whole.Y);
        float perUnit = Math.Max(.01f, values.Float("PixelsPerUnit", 100));
        var pivot = values.Vector2("Pivot", new System.Numerics.Vector2(.5f));
        var shape = new Shape(rect / new System.Numerics.Vector4(whole, whole.X, whole.Y), new System.Numerics.Vector2(rect.Z, rect.W) / perUnit, pivot,
            values.Bool("FlipX", false), values.Bool("FlipY", false), (int)values.Float("SortingOrder", 0) * OrderStep);
        if (!meshes.TryGetValue(shape, out var mesh)) meshes[shape] = mesh = Build(shape);
        var look = new MaterialLook
        {
            Color = values.Color("Color", System.Numerics.Vector3.One).ToColor(),
            Texture = picture,
            Style = values.Bool("Lit", false) ? "Lit" : "Unlit",
            Blend = "Alpha",
            TwoSided = true,
            Roughness = 1,
        };
        var model = new Model();
        model.Meshes.Add(new Mesh(mesh) { MaterialIndex = 0 });
        model.Materials.Add(assets.Materials.Create(look));
        entity.Add(new ModelComponent(model) { IsShadowCaster = false });
    }

    /// <summary>Куда ляжет картинка: доли картинки (x, y, ширина, высота), размер в мире, опора, развороты, сдвиг к камере.</summary>
    private readonly record struct Shape(System.Numerics.Vector4 Part, System.Numerics.Vector2 Size, System.Numerics.Vector2 Pivot, bool FlipX, bool FlipY, float Toward);

    [StructLayout(LayoutKind.Sequential)]
    private struct Corner
    {
        public Vector3 Place;
        public Vector3 Normal;
        public Vector4 Tangent;
        public Vector2 Uv;

        public static readonly VertexDeclaration Layout = new(VertexElement.Position<Vector3>(), VertexElement.Normal<Vector3>(),
            VertexElement.Tangent<Vector4>(), VertexElement.TextureCoordinate<Vector2>());
    }

    private Mesh Build(Shape shape)
    {
        float left = -shape.Pivot.X * shape.Size.X, bottom = -shape.Pivot.Y * shape.Size.Y;
        float right = left + shape.Size.X, top = bottom + shape.Size.Y;
        float uLeft = shape.Part.X, uRight = shape.Part.X + shape.Part.Z;
        float vTop = shape.Part.Y, vBottom = shape.Part.Y + shape.Part.W;          // у картинки y идёт вниз
        if (shape.FlipX) (uLeft, uRight) = (uRight, uLeft);
        if (shape.FlipY) (vTop, vBottom) = (vBottom, vTop);
        Corner At(float x, float y, float u, float v) => new()
        {
            Place = new Vector3(x, y, shape.Toward),
            Normal = Vector3.UnitZ,
            Tangent = new Vector4(1, 0, 0, 1),
            Uv = new Vector2(u, v),
        };
        Corner[] corners = [At(left, bottom, uLeft, vBottom), At(right, bottom, uRight, vBottom), At(right, top, uRight, vTop), At(left, top, uLeft, vTop)];
        int[] indices = [0, 1, 2, 0, 2, 3];
        var box = new BoundingBox(new Vector3(left, bottom, shape.Toward - .01f), new Vector3(right, top, shape.Toward + .01f));
        return new Mesh
        {
            Draw = new MeshDraw
            {
                PrimitiveType = PrimitiveType.TriangleList,
                VertexBuffers = [new VertexBufferBinding(Buffer.Vertex.New(device, corners), Corner.Layout, corners.Length)],
                IndexBuffer = new IndexBufferBinding(Buffer.Index.New(device, indices), true, indices.Length),
                DrawCount = indices.Length,
            },
            BoundingBox = box,
            BoundingSphere = BoundingSphere.FromBox(box),
        };
    }
}
