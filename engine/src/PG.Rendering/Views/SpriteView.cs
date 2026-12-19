using System.Runtime.InteropServices;
using PG.Core;
using PG.Rendering.Assets;
using Stride.Core.Mathematics;
using Stride.Engine;
using Stride.Graphics;
using Stride.Rendering;
using Buffer = Stride.Graphics.Buffer;

namespace PG.Rendering.Views;

/// <summary>Отметка на объекте: у него спрайт; по ней меняются кадры анимации.</summary>
public sealed class SpriteMark : EntityComponent
{
    [Stride.Core.DataMemberIgnore] internal ComponentReader Values { get; set; }
    [Stride.Core.DataMemberIgnore] internal System.Numerics.Vector2 Picture { get; set; }
    [Stride.Core.DataMemberIgnore] internal SpriteCell? Cell { get; set; }
    /// <summary>Куда легла картинка сейчас: по ней сетку строит и скиннинг (Skin2D/SpriteSkins.cs).</summary>
    [Stride.Core.DataMemberIgnore] internal SpriteShape Shape { get; set; }
}

/// <summary>Куда ляжет картинка спрайта: доли картинки (x, y, ширина, высота), размер в мире, опора, развороты, сдвиг к камере.</summary>
internal readonly record struct SpriteShape(System.Numerics.Vector4 Part, System.Numerics.Vector2 Size, System.Numerics.Vector2 Pivot, bool FlipX, bool FlipY, float Toward);

/// <summary>Клетка листа спрайтов: столбец и строка из columns × rows.</summary>
internal readonly record struct SpriteCell(int Column, int Row, int Columns, int Rows);

/// <summary>
/// Компонент SpriteRenderer: прямоугольник с куском картинки в плоскости XY объекта, лицом к +Z. Сетка одна на каждый
/// размер и кусок (спрайты с одной картинкой и кадром делят её), материал — общий у одинаковых.
/// </summary>
public sealed class SpriteView(GraphicsDevice device, AssetLibrary assets) : IComponentView
{
    /// <summary>Шаг глубины одного SortingOrder: спрайт с большим номером чуть ближе к камере.</summary>
    public const float OrderStep = .001f;

    /// <summary>Дальше SortingOrder не двигает: ±5 метров. Камера 2D стоит в 10 м — спрайт не уходит за неё.</summary>
    public const int OrderLimit = 5000;

    private readonly Dictionary<SpriteShape, Mesh> meshes = [];

    public string Component => "SpriteRenderer";


    /// <summary>
    /// Кадр анимации (SpriteAnimation): клетка column, row листа, поделённого на columns × rows. Меняется только сетка
    /// у самого спрайта, материал и модель те же.
    /// </summary>
    public void ShowFrame(Entity entity, int column, int row, int columns, int rows)
    {
        if (entity.Get<SpriteMark>() is not { } mark || entity.Get<ModelComponent>() is not { Model: { } model } || model.Meshes.Count == 0) return;
        var cell = new SpriteCell(column, row, Math.Max(1, columns), Math.Max(1, rows));
        if (mark.Cell == cell) return;
        mark.Cell = cell;
        var shape = mark.Shape = ShapeOf(mark.Values, mark.Picture, cell, SliceOf(mark.Values));
        if (!meshes.TryGetValue(shape, out var mesh)) meshes[shape] = mesh = Build(shape);
        model.Meshes[0].Draw = mesh.Draw;
        model.Meshes[0].BoundingBox = mesh.BoundingBox;
        model.Meshes[0].BoundingSphere = mesh.BoundingSphere;
    }

    public void Show(Entity entity, ComponentReader values)
    {
        var picture = assets.Picture(values.Text("Sprite", ""));
        var whole = picture is null ? new System.Numerics.Vector2(100, 100) : new System.Numerics.Vector2(picture.Width, picture.Height);
        var shape = ShapeOf(values, whole, null, SliceOf(values));
        if (!meshes.TryGetValue(shape, out var mesh)) meshes[shape] = mesh = Build(shape);
        var look = new MaterialLook
        {
            Color = values.Color("Color", System.Numerics.Vector3.One).ToColor(),
            Texture = picture,
            Style = values.Bool("Lit", false) ? "Lit" : "Unlit",
            Normal = values.Bool("Lit", false) ? assets.NormalMap(values.Text("NormalMap", "")) : null,
            NormalStrength = values.Float("NormalStrength", 1),
            Blend = "Alpha",
            TwoSided = true,
            Roughness = 1,
        };
        var model = new Model();
        model.Meshes.Add(new Mesh(mesh) { MaterialIndex = 0 });
        model.Materials.Add(assets.Materials.Create(look));
        entity.Add(new ModelComponent(model) { IsShadowCaster = false });
        entity.Add(new SpriteMark { Values = values, Picture = whole, Shape = shape });
    }

    /// <summary>Спрайт из «Редактора спрайтов», который выбран в поле Slice; null — не выбран или такого уже нет.</summary>
    private SpriteSlice? SliceOf(ComponentReader values)
    {
        string name = values.Text("Slice", "");
        if (name.Length == 0) return null;
        return assets.TextureSettingsOf(values.Text("Sprite", "")).Sprites.TryGetValue(name, out var slice) ? slice : null;
    }

    /// <summary>Сетка спрайта по его полям; cell — клетка листа для анимации кадрами; slice — вырезанный спрайт вместо Rect и Pivot.</summary>
    private static SpriteShape ShapeOf(ComponentReader values, System.Numerics.Vector2 whole, SpriteCell? cell, SpriteSlice? slice)
    {
        var corner = slice?.Position ?? values.Vector2("RectPosition", System.Numerics.Vector2.Zero);
        var size = slice?.Size ?? values.Vector2("RectSize", System.Numerics.Vector2.Zero);
        if (size.X <= 0 || size.Y <= 0) (corner, size) = (System.Numerics.Vector2.Zero, whole);
        if (cell is { } c)
        {
            size /= new System.Numerics.Vector2(c.Columns, c.Rows);
            corner += size * new System.Numerics.Vector2(c.Column, c.Row);
        }
        float perUnit = Math.Max(.01f, values.Float("PixelsPerUnit", 100));
        var pivot = slice?.Pivot ?? values.Vector2("Pivot", new System.Numerics.Vector2(.5f));
        var part = new System.Numerics.Vector4(corner / whole, size.X / whole.X, size.Y / whole.Y);
        return new SpriteShape(part, size / perUnit, pivot, values.Bool("FlipX", false), values.Bool("FlipY", false), Math.Clamp((int)values.Float("SortingOrder", 0), -OrderLimit, OrderLimit) * OrderStep);
    }


    [StructLayout(LayoutKind.Sequential)]
    internal struct Corner
    {
        public Vector3 Place;
        public Vector3 Normal;
        public Vector4 Tangent;
        public Vector2 Uv;

        public static readonly VertexDeclaration Layout = new(VertexElement.Position<Vector3>(), VertexElement.Normal<Vector3>(),
            VertexElement.Tangent<Vector4>(), VertexElement.TextureCoordinate<Vector2>());
    }

    private Mesh Build(SpriteShape shape)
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
            Tangent = new Vector4(shape.FlipX ? -1 : 1, 0, 0, shape.FlipY ? -1 : 1),     // отражённый спрайт — отражённые и выпуклости
            Uv = new Vector2(u, v),
        };
        Corner[] corners = [At(left, bottom, uLeft, vBottom), At(right, bottom, uRight, vBottom), At(right, top, uRight, vTop), At(left, top, uLeft, vTop)];
        int[] indices = [0, 2, 1, 0, 3, 2];                 // по часовой, если смотреть с +Z: лицо к камере 2D, свет ложится на него, а не на изнанку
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
