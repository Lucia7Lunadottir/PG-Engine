using Stride.Core.Mathematics;
using Stride.Extensions;
using Stride.Graphics;
using Stride.Graphics.GeometricPrimitives;
using Stride.Rendering;

namespace PG.Rendering;

/// <summary>Готовые формы. Размеры — в editor/pg_editor/data/meshes.json, они должны совпадать.</summary>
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
        // пока нет моделей из Blender
        ["Pony"] = () => GeometricPrimitive.Capsule.New(device, .5f, .25f, 24),
        ["Tree"] = () => GeometricPrimitive.Cone.New(device, .5f, 1f, 12),
    };

    private readonly Dictionary<string, Vector3> sizes = new()
    {
        ["Capsule"] = new(1, 2, 1), ["Cylinder"] = new(1, 2, 1), ["Torus"] = new(1, .25f, 1),
        ["Plane"] = new(10, .01f, 10), ["Pony"] = new(.5f, 1, .5f),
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
