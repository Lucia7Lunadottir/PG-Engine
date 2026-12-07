using PG.Core;
using PG.Simulation;
using PG.Rendering;

namespace PG.EditorHost;

/// <summary>Держит тела физики такими же, как объекты сцены.</summary>
public sealed class ScenePhysics(World world, SceneView view)
{
    private static readonly string[] Matters = ["Collider", "RigidBody", "Terrain", "MeshRenderer", .. Characters.Names];
    private readonly PhysicsWorld physics = new();
    private readonly Dictionary<string, string> known = [];

    public void Start()
    {
        world.Physics = physics;
        foreach (var id in view.Records.All.Keys) Update(id);
    }

    /// <summary>Объект изменили в редакторе. Тело пересоздаётся, только если изменилось само тело, а не его место.</summary>
    public void Update(string id)
    {
        if (world.Find(id) is not { } entity || !view.Records.All.TryGetValue(id, out var record))
        {
            known.Remove(id);
            return;
        }
        var look = string.Join('|', Matters.Select(name => record.Components.TryGetValue(name, out var c) ? c.GetRawText() : ""))
                   + (record.Components.TryGetValue("Transform", out var t) ? new ComponentReader(t).Vector("Scale", System.Numerics.Vector3.One) : "");
        look += record.Layer;
        if (known.TryGetValue(id, out var before) && before == look) return;
        known[id] = look;
        if (BodyReader.Read(view.Records, id, BoxOf, world.Layers) is { } setup)
        {
            var now = entity.GetComponent<Transform>();
            // в игре объект мог уже уехать: тело ставим туда, где он сейчас
            physics.Add(entity, setup.Motion == Motion.Static ? setup : setup with { Position = now.Position, Rotation = now.Rotation });
        }
        else physics.Remove(entity);
    }

    /// <summary>Размеры персонажей — по их моделям. Нужны и без физики: от них зависит, откуда смотрит камера.</summary>
    public static void MeasureCharacter(World world, SceneView view, string id)
    {
        if (world.Find(id) is { } entity && view.Records.All.ContainsKey(id)
            && BodyReader.CharacterShape(view.Records, id, i => BoxOf(view, i)) is { } shape) entity.AddComponent(shape);
    }

    private ModelBox? BoxOf(string id) => BoxOf(view, id);

    private static ModelBox? BoxOf(SceneView view, string id) => view.BoxOf(id) is { } box
        ? new ModelBox(new(box.Center.X, box.Center.Y, box.Center.Z), new(box.Extent.X * 2, box.Extent.Y * 2, box.Extent.Z * 2))
        : null;
}
