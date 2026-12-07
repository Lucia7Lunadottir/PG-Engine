using System.Numerics;
using PG.Core;

namespace PG.Physics;

/// <summary>Коробка модели в её собственных координатах.</summary>
public readonly record struct ModelBox(Vector3 Center, Vector3 Size);

/// <summary>Читает из сцены, какое тело нужно объекту: компоненты Collider, RigidBody и Terrain.</summary>
public static class BodyReader
{
    /// <summary>null, если объект в физике не участвует.</summary>
    public static BodySetup? Read(SceneRecords scene, string id, Func<string, ModelBox?> boxOf)
    {
        var record = scene.All[id];
        if (!record.Components.ContainsKey("Transform")) return null;
        var place = World(scene, id, out bool hasParent);
        if (record.Components.TryGetValue("Terrain", out var land)) return Land(new ComponentReader(land), place.Position);
        if (!record.Components.TryGetValue("Collider", out var json)) return null;

        var collider = new ComponentReader(json);
        var box = boxOf(id) ?? new ModelBox(Vector3.Zero, Vector3.One);
        var setup = new BodySetup
        {
            Shape = collider.Text("Shape", "Box") switch { "Sphere" => Shape.Sphere, "Capsule" => Shape.Capsule, _ => Shape.Box },
            Follows = !hasParent,
            Position = place.Position,
            Rotation = place.Rotation,
            Size = box.Size * collider.Vector("Size", Vector3.One) * place.Scale,
            Center = box.Center * place.Scale,
            Sensor = collider.Bool("IsTrigger", false),
            Friction = collider.Float("Friction", .6f),
            Bounce = collider.Float("Bounce", 0f),
        };
        // ребёнка двигает родитель, а не физика
        if (hasParent || !record.Components.TryGetValue("RigidBody", out var rigid)) return setup;
        var body = new ComponentReader(rigid);
        return setup with
        {
            Motion = body.Bool("Kinematic", false) ? Motion.Kinematic : Motion.Dynamic,
            Mass = body.Float("Mass", 1f),
            Gravity = body.Bool("UseGravity", true) ? 1f : 0f,
            LockRotation = body.Bool("LockRotation", false),
        };
    }

    private static BodySetup Land(ComponentReader c, Vector3 center)
    {
        float size = c.Float("Size", 100f);
        return new BodySetup
        {
            Shape = Shape.Land,
            Position = center,
            Offset = new Vector3(-size / 2, 0, -size / 2),                  // у физики земля начинается в углу
            Size = new Vector3(size, 1, size),
            Heights = TerrainData.Heights(c.Text("Heights", "")),
            Friction = .8f,
        };
    }

    /// <summary>Место в мире. Папки не считаются: они ничего не сдвигают.</summary>
    private static PG.Core.Transform World(SceneRecords scene, string id, out bool hasParent)
    {
        var result = PG.Core.Transform.Read(new ComponentReader(scene.All[id].Components["Transform"]));
        hasParent = false;
        var parent = scene.All[id].Parent;
        for (int depth = 0; parent is not null && depth < 1000 && scene.All.TryGetValue(parent, out var record); depth++, parent = record.Parent)
        {
            if (!record.Components.TryGetValue("Transform", out var json)) continue;
            hasParent = true;
            var p = PG.Core.Transform.Read(new ComponentReader(json));
            result = new PG.Core.Transform(
                p.Position + Vector3.Transform(result.Position * p.Scale, p.Rotation), p.Rotation * result.Rotation, p.Scale * result.Scale);
        }
        return result;
    }
}
