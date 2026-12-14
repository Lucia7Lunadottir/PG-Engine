using PG.Rendering.Assets;
using Stride.Core.Mathematics;
using Stride.Extensions;
using Stride.Graphics;
using Stride.Graphics.GeometricPrimitives;
using Stride.Rendering;

namespace PG.Rendering;

/// <summary>Готовые формы. Их имена и размеры редактор узнаёт отсюда же (сборка: --meshes → data/generated/meshes.json).</summary>
public sealed class Primitives(GraphicsDevice device)
{
    private readonly Dictionary<string, Mesh> cache = [];

    private readonly Dictionary<string, Func<GeometricPrimitive>> shapes = new()
    {
        ["Cube"] = () => GeometricPrimitive.Cube.New(device),
        ["Sphere"] = () => GeometricPrimitive.Sphere.New(device, .5f, 32),
        ["Capsule"] = () => GeometricPrimitive.Capsule.New(device, 1f, .5f, 24),
        ["Cylinder"] = () => GeometricPrimitive.Cylinder.New(device, 2f, .5f, 32),
        ["Cone"] = () => GeometricPrimitive.Cone.New(device, .5f, 1f, 32),
        ["Torus"] = () => GeometricPrimitive.Torus.New(device, .375f, .125f, 32),
        ["Plane"] = () => GeometricPrimitive.Plane.New(device, 10f, 10f, 1, 1, 1f, 1f, false, false, NormalDirection.UpY),
        // вода: та же плоскость, но мелкой сеткой — волнам шейдера (Vertex → Offset) нужны вершины
        ["Water"] = () => GeometricPrimitive.Plane.New(device, 10f, 10f, WaterCells, WaterCells, 1f, 1f, false, false, NormalDirection.UpY),
        // пока нет моделей из Blender
        ["Pony"] = () => GeometricPrimitive.Capsule.New(device, .5f, .25f, 24),
        ["Tree"] = () => GeometricPrimitive.Cone.New(device, .5f, 1f, 12),
    };

    /// <summary>Те же формы так, чтобы одинаковые рисовались пачкой, как модели из файлов. Размеры — те же, что у Get.</summary>
    public static (MeshShape Shape, Vector3 Half) Batched(string name)
    {
        var mesh = name switch
        {
            "Sphere" => GeometricPrimitive.Sphere.New(.5f, 32),
            "Capsule" => GeometricPrimitive.Capsule.New(1f, .5f, 24),
            "Cylinder" => GeometricPrimitive.Cylinder.New(2f, .5f, 32),
            "Cone" => GeometricPrimitive.Cone.New(.5f, 1f, 32),
            "Torus" => GeometricPrimitive.Torus.New(.375f, .125f, 32),
            "Plane" => GeometricPrimitive.Plane.New(10f, 10f, 1, 1, 1f, 1f, false, false, NormalDirection.UpY),
            "Water" => GeometricPrimitive.Plane.New(10f, 10f, WaterCells, WaterCells, 1f, 1f, false, false, NormalDirection.UpY),
            "Pony" => GeometricPrimitive.Capsule.New(.5f, .25f, 24),
            "Tree" => GeometricPrimitive.Cone.New(.5f, 1f, 12),
            _ => GeometricPrimitive.Cube.New(1f),
        };
        return (MeshShape.Of(mesh.Vertices, mesh.Indices), sizes.GetValueOrDefault(name, Vector3.One) / 2);
    }

    /// <summary>Те же формы для физики, без видеокарты.</summary>
    public static (System.Numerics.Vector3[] Points, int[] Indices) Solid(string name)
    {
        var mesh = name switch
        {
            "Sphere" => GeometricPrimitive.Sphere.New(.5f, 16),
            "Capsule" => GeometricPrimitive.Capsule.New(1f, .5f, 12),
            "Cylinder" => GeometricPrimitive.Cylinder.New(2f, .5f, 32),
            "Cone" => GeometricPrimitive.Cone.New(.5f, 1f, 32),
            "Torus" => GeometricPrimitive.Torus.New(.375f, .125f, 24),
            "Plane" or "Water" => GeometricPrimitive.Plane.New(10f, 10f, 1, 1, 1f, 1f, false, false, NormalDirection.UpY),
            "Pony" => GeometricPrimitive.Capsule.New(.5f, .25f, 12),
            "Tree" => GeometricPrimitive.Cone.New(.5f, 1f, 12),
            _ => GeometricPrimitive.Cube.New(1f),
        };
        return ([.. mesh.Vertices.Select(v => new System.Numerics.Vector3(v.Position.X, v.Position.Y, v.Position.Z))], mesh.Indices);
    }

    /// <summary>Клеток сетки воды на сторону: 96 × 96 — 18 тысяч треугольников, волна длиной от метра видна на плоскости до 30 м.</summary>
    public const int WaterCells = 96;

    /// <summary>Все готовые формы по порядку — как в списке Mesh у MeshRenderer.</summary>
    public static readonly string[] Names = ["Cube", "Sphere", "Capsule", "Cylinder", "Cone", "Torus", "Plane", "Water", "Pony", "Tree"];

    /// <summary>Размер формы в метрах (ширина, высота, глубина): по нему редактор выделяет её и ставит на землю.</summary>
    public static System.Numerics.Vector3 SizeOf(string name)
    {
        var size = sizes.GetValueOrDefault(name, Vector3.One);
        return new System.Numerics.Vector3(size.X, size.Y, size.Z);
    }

    private static readonly Dictionary<string, Vector3> sizes = new()
    {
        ["Capsule"] = new(1, 2, 1), ["Cylinder"] = new(1, 2, 1), ["Torus"] = new(1, .25f, 1),
        ["Plane"] = new(10, .01f, 10), ["Water"] = new(10, .01f, 10), ["Pony"] = new(.5f, 1, .5f),
    };

    public Mesh Get(string name)
    {
        if (!shapes.ContainsKey(name)) name = "Cube";
        if (cache.TryGetValue(name, out var mesh)) return mesh;

        var half = sizes.GetValueOrDefault(name, Vector3.One) / 2;
        var box = new BoundingBox(-half, half);
        return cache[name] = new Mesh
        {
            Draw = shapes[name]().ToMeshDraw(),
            BoundingBox = box,
            BoundingSphere = BoundingSphere.FromBox(box),
        };
    }
}
