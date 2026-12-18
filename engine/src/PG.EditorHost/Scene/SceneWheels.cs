using System.Numerics;
using PG.Core;
using PG.Simulation;

namespace PG.EditorHost;

/// <summary>Колёса сцены (WheelCollider) — на машину: ближайшего родителя с RigidBody.</summary>
public static class SceneWheels
{
    public static void Connect(PhysicsWorld physics, World world, SceneRecords scene, string id)
    {
        if (world.Find(id) is not { IsNull: false } entity) return;
        if (!scene.All[id].Components.ContainsKey("WheelCollider") || CarOf(scene, id) is not { } carId || world.Find(carId) is not { IsNull: false } car)
        {
            physics.RemoveWheel(entity);
            return;
        }
        var wheelPlace = BodyReader.WorldOf(scene, id);
        var carPlace = BodyReader.WorldOf(scene, carId);
        var inverse = Quaternion.Inverse(carPlace.Rotation);
        var mount = Vector3.Transform(wheelPlace.Position - carPlace.Position, inverse);
        physics.AddWheel(entity, car, mount, inverse * wheelPlace.Rotation, wheelPlace.Scale, Models(world, scene, id));
    }

    private static string? CarOf(SceneRecords scene, string id)
    {
        var parent = scene.All[id].Parent;
        for (int depth = 0; parent is not null && depth < 1000 && scene.All.TryGetValue(parent, out var record); depth++, parent = record.Parent)
            if (record.Components.ContainsKey("RigidBody")) return parent;
        return null;
    }

    /// <summary>Модели внутри колеса и где они стоят у него сейчас.</summary>
    private static List<WheelModel> Models(World world, SceneRecords scene, string id) =>
        [.. scene.All.Where(pair => pair.Value.Parent == id && pair.Value.Components.ContainsKey("Transform"))
            .Select(pair => (Entity: world.Find(pair.Key), Place: PG.Core.Transform.Read(new ComponentReader(pair.Value.Components["Transform"]))))
            .Where(model => model.Entity is { IsNull: false })
            .Select(model => new WheelModel(model.Entity!.Value, model.Place.Position, model.Place.Rotation))];
}
