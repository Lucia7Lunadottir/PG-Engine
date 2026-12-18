using PG.Core;
using PG.Core.Meshes;
using PG.Rendering.Assets;
using Stride.Engine;
using Matrix4x4 = System.Numerics.Matrix4x4;
using Vector3 = System.Numerics.Vector3;

namespace PG.Rendering.Views.Decals;

/// <summary>Что лежит под коробкой декали: неподвижные модели и формы сцены, земля.</summary>
internal sealed class DecalReceivers(AssetLibrary assets, TerrainView lands)
{
    /// <summary>С этими компонентами объект двигается сам: декаль на него не ложится.</summary>
    private static readonly string[] Moving = ["RigidBody", "CharacterController", "Animator", "Decal"];

    /// <summary>Поверхности под коробкой box; decal — объект самой декали (на себя и своих детей она не ложится).</summary>
    public List<(string Id, DecalReceiver Surface)> Under(SceneView view, Matrix4x4 box, Entity decal)
    {
        var (low, high) = Bounds(box, new Vector3(-.5f), new Vector3(.5f));
        var found = new List<(string, DecalReceiver)>();
        foreach (var (id, record) in view.Records.All)
        {
            if (!record.Components.TryGetValue("MeshRenderer", out var renderer) || Moving.Any(record.Components.ContainsKey)) continue;
            // неподвижные формы рисует пачка, и их объекты стоят вне сцены Stride («свободные»): видимость — по IsShown
            if (view.Find(id) is not { } entity || !view.IsShown(entity) || IsInside(entity, decal)) continue;
            var reader = new ComponentReader(renderer);
            var name = reader.Text("Model", "");
            var model = assets.Model(name) ?? (name.Length == 0 ? assets.Primitive(reader.Text("Mesh", "Cube")) : null);
            if (model is null) continue;
            entity.Transform.UpdateWorldMatrix();
            var world = entity.Transform.WorldMatrix.ToNumerics();
            var (min, max) = Bounds(world, model.Min, model.Max);
            if (max.X < low.X || min.X > high.X || max.Y < low.Y || min.Y > high.Y || max.Z < low.Z || min.Z > high.Z) continue;
            if (model.Solid.Value is not var (points, indices, _)) continue;
            found.Add((id, new DecalReceiver(points, indices, world)));
        }
        foreach (var (entity, grid, center) in lands.All)
            if (Land(grid, new Vector3(center.X, center.Y, center.Z), low, high) is { } land)
                found.Add(("land:" + entity.Id, land));
        return found;
    }

    /// <summary>Клетки земли под коробкой — треугольниками в мире.</summary>
    private static DecalReceiver? Land(TerrainGrid grid, Vector3 center, Vector3 low, Vector3 high)
    {
        float step = grid.Step, half = grid.Size / 2;
        int fromX = Math.Max(0, (int)MathF.Floor((low.X - center.X + half) / step));
        int toX = Math.Min(grid.Side - 1, (int)MathF.Ceiling((high.X - center.X + half) / step));
        int fromZ = Math.Max(0, (int)MathF.Floor((low.Z - center.Z + half) / step));
        int toZ = Math.Min(grid.Side - 1, (int)MathF.Ceiling((high.Z - center.Z + half) / step));
        if (toX <= fromX || toZ <= fromZ) return null;
        int width = toX - fromX + 1;
        var points = new Vector3[width * (toZ - fromZ + 1)];
        for (int z = fromZ; z <= toZ; z++)
            for (int x = fromX; x <= toX; x++)
                points[(z - fromZ) * width + x - fromX] = center + new Vector3(x * step - half, grid.At(x, z), z * step - half);
        var indices = new List<int>();
        for (int z = 0; z < toZ - fromZ; z++)
            for (int x = 0; x < width - 1; x++)
            {
                int corner = z * width + x;
                indices.AddRange([corner, corner + 1, corner + width, corner + 1, corner + width + 1, corner + width]);      // по часовой, если смотреть сверху
            }
        return new DecalReceiver(points, [.. indices], Matrix4x4.Identity);
    }

    private static bool IsInside(Entity entity, Entity decal)
    {
        for (var at = entity; at is not null; at = at.Transform.Parent?.Entity)
            if (ReferenceEquals(at, decal)) return true;
        return false;
    }

    private static (Vector3 Min, Vector3 Max) Bounds(Matrix4x4 world, Vector3 min, Vector3 max)
    {
        var low = new Vector3(float.MaxValue);
        var high = new Vector3(float.MinValue);
        for (int corner = 0; corner < 8; corner++)
        {
            var point = new Vector3((corner & 1) == 0 ? min.X : max.X, (corner & 2) == 0 ? min.Y : max.Y, (corner & 4) == 0 ? min.Z : max.Z);
            var placed = Vector3.Transform(point, world);
            low = Vector3.Min(low, placed);
            high = Vector3.Max(high, placed);
        }
        return (low, high);
    }
}
