using PG.Core;
using PG.Simulation;
using PG.Rendering;

namespace PG.EditorHost;

/// <summary>Держит тела физики такими же, как объекты сцены.</summary>
public sealed class ScenePhysics(World world, SceneView view)
{
    private static readonly string[] Matters = ["Collider", "RigidBody", "Collider2D", "Rigidbody2D", "Tilemap", "Terrain", "MeshRenderer", "WheelCollider", .. JointReader.Names, .. Characters.Bodies];
    private readonly PhysicsWorld physics = new();
    private readonly Dictionary<string, string> known = [];

    public void Start()
    {
        world.Physics = physics;
        var slow = new List<(long Ms, string Id)>();
        foreach (var id in view.Records.All.Keys)
        {
            long started = System.Diagnostics.Stopwatch.GetTimestamp();
            UpdateBody(id);
            slow.Add(((long)System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds, id));
        }
        // её 17.12: запуск физики 2 с — кто именно долго (в журнал движка)
        Console.Error.WriteLine("physics start: " + string.Join(", ", slow.OrderByDescending(s => s.Ms).Take(5)
            .Select(s => $"{view.Records.All[s.Id].Name} [{string.Join(" ", view.Records.All[s.Id].Components.Keys)}] {s.Ms} ms")));
        foreach (var id in view.Records.All.Keys) Connect(id);          // когда тела есть у всех
    }

    /// <summary>Сама физика: кукла и колёса берут её отсюда.</summary>
    public PhysicsWorld Simulation => physics;

    /// <summary>Тело объекта заново, как в сцене: персонаж встал после тряпичной куклы.</summary>
    public void Rebuild(string id)
    {
        known.Remove(id);
        Update(id);
    }

    /// <summary>Объект изменили в редакторе. Тело пересоздаётся, только если изменилось само тело, а не его место.</summary>
    public void Update(string id)
    {
        if (!UpdateBody(id)) return;
        Connect(id);
        foreach (var (other, record) in view.Records.With("Joint"))
            if (new ComponentReader(record.Components["Joint"]).Text("Connected", "") == id) Connect(other);
    }

    /// <summary>Землю копнули в игре.</summary>
    public void Reshape(string id, float[] heights, PG.Core.Terrains.LandArea area)
    {
        if (world.Find(id) is { } entity)
            physics.Reshape(entity, heights, area.X0, area.Z0, area.X1, area.Z1);
    }

    /// <summary>Стволы леса.</summary>
    public void Grow(string id, BodySetup trunk, IReadOnlyList<System.Numerics.Vector3> places)
    {
        if (world.Find(id) is { IsNull: false } entity) physics.SetMany(entity, trunk, places);
    }

    /// <summary>Объект включили или выключили: выключенного физика не замечает.</summary>
    public void Switch(string id, bool on)
    {
        if (on) Update(id);
        else if (world.Find(id) is { IsNull: false } entity)
        {
            physics.Remove(entity);
            known.Remove(id);
        }
    }

    /// <summary>Много объектов разом: соединения — когда тела есть у всех.</summary>
    public void UpdateAll(IReadOnlyCollection<string> ids)
    {
        foreach (var id in ids) UpdateBody(id);
        foreach (var id in ids) Connect(id);
    }

    private readonly Dictionary<string, (EntityRecord Record, BodySetup? Setup)> copies = [];

    /// <summary>Появилась копия префаба. Из чего её тело, читаем один раз.</summary>
    public void Appear(string id, EntityRecord record)
    {
        if (world.Find(id) is not { } entity) return;
        if (!copies.TryGetValue(id, out var known) || !ReferenceEquals(known.Record, record))
            copies[id] = known = (record, BodyReader.Read(view.Records, id, BoxOf, world.Layers));
        if (known.Setup is not { } setup) return;
        ref var now = ref entity.GetComponent<Transform>();
        physics.Add(entity, setup, now.Position, now.Rotation);
    }

    private void Connect(string id)
    {
        if (world.Find(id) is not { IsNull: false } entity || !view.Records.All.TryGetValue(id, out var record))
            return;
        SceneWheels.Connect(physics, world, view.Records, id);
        if (BodyReader.Read(view.Records, id, BoxOf) is not { } body || JointReader.Read(record, body) is not { } joint)
        {
            physics.Disconnect(entity);
            return;
        }
        physics.Connect(entity, joint, joint.Connected.Length > 0 ? world.Find(joint.Connected) ?? default : default);
    }

    /// <summary>true — тело пришлось сделать заново.</summary>
    private bool UpdateBody(string id)
    {
        if (world.Find(id) is not { } entity || !view.Records.All.TryGetValue(id, out var record))
        {
            known.Remove(id);
            return false;
        }
        var look = string.Join('|', Matters.Select(name => record.Components.TryGetValue(name, out var c) ? c.GetRawText() : ""))
                   + (record.Components.TryGetValue("Transform", out var t) ? new ComponentReader(t).Vector("Scale", System.Numerics.Vector3.One) : "");
        look += record.Layer;
        if (known.TryGetValue(id, out var before) && before == look) return false;
        known[id] = look;
        if (BodyReader.Read(view.Records, id, BoxOf, world.Layers) is { } setup)
        {
            var now = entity.GetComponent<Transform>();
            // в игре объект мог уже уехать: тело ставим туда, где он сейчас
            physics.Add(entity, setup.Motion == Motion.Static ? setup : setup with { Position = setup.Place(now.Position), Rotation = setup.Home.Rotation * now.Rotation });
        }
        else physics.Remove(entity);
        return true;
    }

    /// <summary>Размеры персонажей — по их моделям. Нужны и без физики: от них зависит, откуда смотрит камера.</summary>
    public static void MeasureCharacter(World world, SceneView view, string id)
    {
        if (world.Find(id) is { } entity && view.Records.All.ContainsKey(id)
            && BodyReader.CharacterShape(view.Records, id, i => BoxOf(view, i)) is { } shape) entity.AddComponent(shape);
    }

    private ModelBox? BoxOf(string id) => BoxOf(view, id);

    internal static ModelBox? BoxOf(SceneView view, string id)
    {
        // меш из кода: габариты — из самого меша; нарисованного объекта в этот момент ещё может не быть
        if (RuntimeMeshOf(view, id) is { } made)
            return new ModelBox((made.Min + made.Max) / 2, made.Max - made.Min) { Solid = () => SolidOf(view, id) };
        return view.BoxOf(id) is { } box
            ? new ModelBox(new(box.Center.X, box.Center.Y, box.Center.Z), new(box.Extent.X * 2, box.Extent.Y * 2, box.Extent.Z * 2)) { Solid = () => SolidOf(view, id) }
            : null;
    }

    /// <summary>Меш, который объекту дал код игры (MeshData), или null.</summary>
    private static PG.Core.Meshes.RuntimeMesh? RuntimeMeshOf(SceneView view, string id) =>
        view.Records.All.TryGetValue(id, out var record) && record.Components.TryGetValue("MeshRenderer", out var shown)
            ? PG.Core.Meshes.RuntimeMeshes.Get(new ComponentReader(shown).Text("Mesh", ""))
            : null;

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<object, SolidShape> modelSolids = [];
    private static readonly Dictionary<string, SolidShape> primitiveSolids = [];

    /// <summary>Форма модели. Одинаковым моделям — одна и та же, чтобы физика готовила её один раз.</summary>
    private static SolidShape? SolidOf(SceneView view, string id)
    {
        // меш из кода (MeshData): у каждого объекта свой, и он мог только что смениться — берём по записи, а не по тому, что нарисовано
        if (RuntimeMeshOf(view, id) is { } made)
            return new SolidShape(made.Positions, made.Indices);
        if (view.Find(id)?.Get<PG.Rendering.Animation.BatchedModel>()?.File is { } file)
            return file.Solid.Value is { } own ? modelSolids.GetValue(file, _ => new SolidShape(own.Points, own.Indices)) : null;
        if (!view.Records.All.TryGetValue(id, out var record) || !record.Components.TryGetValue("MeshRenderer", out var json))
            return null;
        var name = new ComponentReader(json).Text("Mesh", "Cube");
        if (primitiveSolids.TryGetValue(name, out var known)) return known;
        var (points, indices) = Primitives.Solid(name);
        return primitiveSolids[name] = new SolidShape(points, indices);
    }
}
