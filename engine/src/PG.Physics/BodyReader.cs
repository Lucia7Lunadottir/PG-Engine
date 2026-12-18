using System.Numerics;
using PG.Core;

namespace PG.Simulation;

/// <summary>Коробка модели в её собственных координатах.</summary>
public readonly record struct ModelBox(Vector3 Center, Vector3 Size)
{
    /// <summary>Сама форма модели; спрашивают, только если она нужна.</summary>
    public Func<SolidShape?>? Solid { get; init; }
}

/// <summary>Читает из сцены, какое тело нужно объекту: компоненты Collider, RigidBody и Terrain.</summary>
public static class BodyReader
{
    /// <summary>null, если объект в физике не участвует.</summary>
    public static BodySetup? Read(SceneRecords scene, string id, Func<string, ModelBox?> boxOf, LayerSet? layers = null)
    {
        var setup = Body(scene, id, boxOf);
        var layer = scene.All[id].Layer;
        return setup is null || layers is null ? setup : setup with { Layer = layers.Bit(layer), CollidesWith = layers.Mask(layer) };
    }

    private static BodySetup? Body(SceneRecords scene, string id, Func<string, ModelBox?> boxOf)
    {
        var record = scene.All[id];
        if (!record.Components.ContainsKey("Transform")) return null;
        var place = World(scene, id, out bool hasParent);
        if (record.Components.TryGetValue("Terrain", out var land))
            return Land(new ComponentReader(land), place.Position);
        if (!hasParent && CharacterShape(scene, id, boxOf) is { } hero) return Character(hero, place);
        if (record.Components.TryGetValue("Tilemap", out var tiles) && !record.Components.ContainsKey("Collider"))
            return Tiles(new ComponentReader(tiles), place);
        if (record.Components.TryGetValue("Collider2D", out var flat) && !record.Components.ContainsKey("Collider"))
            return Flat(scene, id, new ComponentReader(flat), place);
        if (!record.Components.TryGetValue("Collider", out var json) && !record.Components.ContainsKey("Door"))
            return null;

        var collider = new ComponentReader(json);
        // Fit = Custom — как Collider в Unity: Center и Size в метрах, а не доли габаритов модели (ствол дерева тоньше кроны)
        var box = collider.Text("Fit", "Model") == "Custom" ? new ModelBox(collider.Vector("Center", Vector3.Zero), Vector3.One)
                : boxOf(id) ?? new ModelBox(Vector3.Zero, Vector3.One);
        var setup = new BodySetup
        {
            Shape = collider.Text("Shape", "Box") switch { "Sphere" => Shape.Sphere, "Capsule" => Shape.Capsule, "Cylinder" => Shape.Cylinder, "Mesh" => Shape.Mesh, _ => Shape.Box },
            Follows = !hasParent,
            Position = place.Position,
            Rotation = place.Rotation,
            Size = box.Size * collider.Vector("Size", Vector3.One) * place.Scale,
            Center = box.Center * place.Scale,
            Sensor = collider.Bool("IsTrigger", false),
            Friction = collider.Float("Friction", .6f),
            Bounce = collider.Float("Bounce", 0f),
        };
        if (setup.Shape == Shape.Mesh)
            setup = setup with { Solid = box.Solid?.Invoke(), SolidScale = collider.Vector("Size", Vector3.One) * place.Scale };
        if (record.Components.TryGetValue("Door", out var door))
            return Free(scene, id, setup) with { Mass = Math.Max(.1f, new ComponentReader(door).Float("Mass", 20)), Gravity = 0 };
        if (!record.Components.TryGetValue("RigidBody", out var rigid)) return setup;
        var body = new ComponentReader(rigid);
        bool driven = body.Bool("Kinematic", false);
        if (driven && hasParent) return setup;          // такого ребёнка ведёт родитель
        return (driven ? setup with { Motion = Motion.Kinematic } : Free(scene, id, setup)) with
        {
            Mass = body.Float("Mass", 1f),
            Gravity = body.Bool("UseGravity", true) ? 1f : 0f,
            LockRotation = body.Bool("LockRotation", false),
        };
    }

    /// <summary>Толщина 2D-тела вдоль Z: тела на разной глубине всё равно сталкиваются.</summary>
    public const float FlatDepth = 2f;

    /// <summary>
    /// Collider2D и Rigidbody2D: форма в плоскости XY, вдоль Z — толщина FlatDepth. Box — коробка, Circle — шар,
    /// Capsule — капсула вдоль Y. Динамическое тело держит в плоскости замок Box3D (BodySetup.Planar).
    /// </summary>
    private static BodySetup Flat(SceneRecords scene, string id, ComponentReader collider, PG.Core.Transform place)
    {
        var size = collider.Vector2("Size", Vector2.One) * new Vector2(MathF.Abs(place.Scale.X), MathF.Abs(place.Scale.Y));
        var offset = collider.Vector2("Offset", Vector2.Zero) * new Vector2(place.Scale.X, place.Scale.Y);
        string shape = collider.Text("Shape", "Box");
        float round = shape == "Circle" ? Math.Max(size.X, size.Y) : size.X;
        var setup = new BodySetup
        {
            Shape = shape switch { "Circle" => Shape.Sphere, "Capsule" => Shape.Capsule, _ => Shape.Box },
            Follows = true,
            Position = place.Position,
            Rotation = place.Rotation,
            Size = shape == "Box" ? new Vector3(size, FlatDepth) : new Vector3(round, shape == "Circle" ? round : size.Y, round),
            Center = new Vector3(offset, 0),
            Sensor = collider.Bool("IsTrigger", false),
            Friction = collider.Float("Friction", .4f),
            Bounce = collider.Float("Bounciness", 0f),
        };
        if (!scene.All[id].Components.TryGetValue("Rigidbody2D", out var json)) return setup;
        var body = new ComponentReader(json);
        return body.Text("BodyType", "Dynamic") switch
        {
            "Static" => setup,
            "Kinematic" => setup with { Motion = Motion.Kinematic },
            _ => Free(scene, id, setup) with
            {
                Mass = body.Float("Mass", 1f),
                Gravity = body.Float("GravityScale", 1f),
                LockRotation = body.Bool("FreezeRotation", false),
                Planar = true,
            },
        };
    }

    /// <summary>
    /// Tilemap с Collision: неподвижная сетка из коробок — по одной на непрерывный ряд занятых клеток, толщина вдоль Z
    /// как у Collider2D. null — твёрдого нет.
    /// </summary>
    private static BodySetup? Tiles(ComponentReader tilemap, PG.Core.Transform place)
    {
        if (!tilemap.Bool("Collision", true)) return null;
        var grid = PG.Core.Tiles.TileGrid.Read(tilemap.Text("Tiles", ""));
        if (grid.Count == 0) return null;
        var cell = tilemap.Vector2("CellSize", Vector2.One);
        var points = new List<Vector3>();
        var indices = new List<int>();
        foreach (var (from, to, y) in grid.Runs())
            AddBox(points, indices, new Vector3(from * cell.X, y * cell.Y, -FlatDepth / 2), new Vector3((to + 1) * cell.X, (y + 1) * cell.Y, FlatDepth / 2));
        return new BodySetup
        {
            Shape = Shape.Mesh,
            Position = place.Position,
            Rotation = place.Rotation,
            Solid = new SolidShape([.. points], [.. indices]),
            SolidScale = place.Scale,
            Friction = .4f,
        };
    }

    /// <summary>Коробка из 12 треугольников, лицом наружу (у Box3D лицо — обход по часовой, если смотреть снаружи).</summary>
    private static void AddBox(List<Vector3> points, List<int> indices, Vector3 low, Vector3 high)
    {
        int first = points.Count;
        for (int corner = 0; corner < 8; corner++)
            points.Add(new Vector3((corner & 1) == 0 ? low.X : high.X, (corner & 2) == 0 ? low.Y : high.Y, (corner & 4) == 0 ? low.Z : high.Z));
        int[] faces = [0, 3, 2, 0, 1, 3,  4, 7, 5, 4, 6, 7,  0, 5, 1, 0, 4, 5,  2, 7, 6, 2, 3, 7,  0, 6, 4, 0, 2, 6,  1, 7, 3, 1, 5, 7];
        foreach (int index in faces) indices.Add(first + index);
    }

    /// <summary>Тело, которое двигает физика, хотя бы у него и был родитель.</summary>
    private static BodySetup Free(SceneRecords scene, string id, BodySetup setup)
    {
        var parent = scene.All[id].Parent;
        while (parent is not null && scene.All.TryGetValue(parent, out var record) && !record.Components.ContainsKey("Transform"))
            parent = record.Parent;
        var home = parent is not null && scene.All.ContainsKey(parent) ? World(scene, parent, out _) : PG.Core.Transform.Identity;
        bool flat = home.Scale.X == 0 || home.Scale.Y == 0 || home.Scale.Z == 0;
        return setup with { Motion = Motion.Dynamic, Follows = true, Home = flat ? PG.Core.Transform.Identity : home };
    }

    /// <summary>Размеры персонажа по его модели; null, если объект — не персонаж.</summary>
    public static CharacterBody? CharacterShape(SceneRecords scene, string id, Func<string, ModelBox?> boxOf)
    {
        if (!Characters.Bodies.Any(scene.All[id].Components.ContainsKey)) return null;
        bool file = scene.All[id].Components.TryGetValue("MeshRenderer", out var mesh) && new ComponentReader(mesh).Text("Model", "").Length > 0;
        var box = boxOf(id) ?? new ModelBox(Vector3.Zero, Vector3.One);
        var scale = Vector3.Abs(World(scene, id, out _).Scale);
        var size = box.Size * scale;
        float height = Math.Max(.2f, size.Y);
        return new CharacterBody
        {
            Feet = box.Center.Y * scale.Y - size.Y / 2, Height = height,
            Radius = Math.Clamp(Math.Min(size.X, size.Z) / 2, .05f, height * .45f),
            Front = file ? MathF.PI : 0f,
        };
    }

    private static BodySetup Character(CharacterBody hero, PG.Core.Transform place) => new()
    {
        Shape = Shape.Capsule,
        Motion = Motion.Kinematic,
        Position = place.Position,
        Rotation = place.Rotation,
        Size = new Vector3(hero.Radius * 2, hero.Height, hero.Radius * 2),
        Center = new Vector3(0, hero.Feet + hero.Height / 2, 0),
    };

    private static BodySetup Land(ComponentReader c, Vector3 center)
    {
        float size = c.Float("Size", 100f);
        return new BodySetup
        {
            Shape = Shape.Land,
            Position = center,
            Offset = new Vector3(-size / 2, 0, -size / 2),                  // у физики земля начинается в углу
            Size = new Vector3(size, 1, size),
            Heights = PG.Core.Terrains.LandShape.ReadHeights(c),                             // со сплайнами: дорога ровная и для физики; краска физике не нужна
            Friction = .8f,
        };
    }

    /// <summary>Место объекта в мире по записям сцены, со всеми родителями.</summary>
    public static PG.Core.Transform WorldOf(SceneRecords scene, string id) => World(scene, id, out _);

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
