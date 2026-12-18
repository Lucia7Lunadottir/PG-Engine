using System.Runtime.InteropServices;
using PG.Core;
using PG.Core.Tiles;
using PG.Rendering.Assets;
using Stride.Core.Mathematics;
using Stride.Engine;
using Stride.Graphics;
using Stride.Rendering;
using Buffer = Stride.Graphics.Buffer;

namespace PG.Rendering.Views;

/// <summary>
/// Компонент Tilemap: все плитки поля — одна сетка и один материал (лист плиток). Поле поправили кистью — сетка
/// строится заново, прежняя отдаёт видеопамять.
/// </summary>
public sealed class TilemapView(GraphicsDevice device, AssetLibrary assets) : IComponentView
{
    private readonly Dictionary<Entity, Mesh> built = [];

    public string Component => "Tilemap";

    public void Show(Entity entity, ComponentReader values)
    {
        Forget(entity);
        var grid = TileGrid.Read(values.Text("Tiles", ""));
        if (grid.Count == 0) return;
        var picture = assets.Picture(values.Text("Tileset", ""));
        int columns = Math.Max(1, (int)values.Float("Columns", 1)), rows = Math.Max(1, (int)values.Float("Rows", 1));
        var cell = values.Vector2("CellSize", System.Numerics.Vector2.One);
        float toward = (int)values.Float("SortingOrder", 0) * SpriteView.OrderStep;
        var mesh = Build(grid, columns, rows, cell, toward);
        built[entity] = mesh;
        var look = new MaterialLook
        {
            Color = values.Color("Color", System.Numerics.Vector3.One).ToColor(),
            Texture = picture,
            Style = values.Bool("Lit", false) ? "Lit" : "Unlit",
            Normal = values.Bool("Lit", false) ? assets.NormalMap(values.Text("NormalMap", "")) : null,
            Blend = "Alpha",
            TwoSided = true,
            Roughness = 1,
        };
        var model = new Model();
        model.Meshes.Add(mesh);
        model.Materials.Add(assets.Materials.Create(look));
        entity.Add(new ModelComponent(model) { IsShadowCaster = false });
    }

    /// <summary>Прежняя сетка этого объекта и сетки ушедших объектов — отдать видеопамять.</summary>
    private void Forget(Entity entity)
    {
        foreach (var gone in built.Keys.Where(e => e == entity || e.Scene is null).ToList())
        {
            Free(built[gone]);
            built.Remove(gone);
        }
    }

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

    private Mesh Build(TileGrid grid, int columns, int rows, System.Numerics.Vector2 cell, float toward)
    {
        var corners = new List<Corner>(grid.Count * 4);
        var indices = new List<int>(grid.Count * 6);
        float width = 1f / columns, height = 1f / rows;
        // край клетки листа чуть внутрь: соседняя плитка не просвечивает полоской по краю
        float inset = .001f;
        Corner At(float x, float y, float u, float v) => new() { Place = new Vector3(x, y, toward), Normal = Vector3.UnitZ, Tangent = new Vector4(1, 0, 0, 1), Uv = new Vector2(u, v) };
        foreach (var (x, y, tile) in grid.All)
        {
            int column = tile % columns, row = Math.Min(tile / columns, rows - 1);
            float left = x * cell.X, bottom = y * cell.Y, right = left + cell.X, top = bottom + cell.Y;
            float uLeft = column * width + inset, uRight = (column + 1) * width - inset;
            float vTop = row * height + inset, vBottom = (row + 1) * height - inset;
            int first = corners.Count;
            corners.Add(At(left, bottom, uLeft, vBottom));
            corners.Add(At(right, bottom, uRight, vBottom));
            corners.Add(At(right, top, uRight, vTop));
            corners.Add(At(left, top, uLeft, vTop));
            indices.AddRange([first, first + 2, first + 1, first, first + 3, first + 2]);       // по часовой с +Z: лицо к камере 2D (свет — на лицо)
        }
        var min = new Vector3(grid.All.Min(c => c.X) * cell.X, grid.All.Min(c => c.Y) * cell.Y, toward - .01f);
        var max = new Vector3((grid.All.Max(c => c.X) + 1) * cell.X, (grid.All.Max(c => c.Y) + 1) * cell.Y, toward + .01f);
        var box = new BoundingBox(Vector3.Min(min, max), Vector3.Max(min, max));
        var list = corners.ToArray();
        var order = indices.ToArray();
        return new Mesh
        {
            Draw = new MeshDraw
            {
                PrimitiveType = PrimitiveType.TriangleList,
                VertexBuffers = [new VertexBufferBinding(Buffer.Vertex.New(device, list), Corner.Layout, list.Length)],
                IndexBuffer = new IndexBufferBinding(Buffer.Index.New(device, order), true, order.Length),
                DrawCount = order.Length,
            },
            BoundingBox = box,
            BoundingSphere = BoundingSphere.FromBox(box),
        };
    }

    private static void Free(Mesh mesh)
    {
        foreach (var stream in mesh.Draw.VertexBuffers) stream.Buffer.Dispose();
        mesh.Draw.IndexBuffer.Buffer.Dispose();
    }
}
