using System.Numerics;
using PG.Core;
using PG.Core.Baking;
using PG.Rendering;
using PG.Rendering.Assets;
using PG.Rendering.Views;

namespace PG.EditorHost;

/// <summary>Собирает сцену для запекания: неподвижные предметы, лампы и небо.</summary>
public sealed class SceneBaker(SceneView view, AssetLibrary assets, TerrainView lands)
{
    private const int TerrainSkip = 2;          // земле хватит каждой второй точки
    private static readonly string[] Moving = ["RigidBody", "Rigidbody2D", "Animator", "Door", "Joint", "ParticleSystem", .. Characters.Bodies];

    /// <summary>Сетка точек по настройкам компонента LightProbes. most — сколько точек можно.</summary>
    public static ProbeGrid GridOf(Stride.Engine.Entity entity, ComponentReader c, int most)
    {
        var size = SizeOf(c);
        float step = Math.Max(.1f, c.Float("Step", 1));
        while (size.X / step * (size.Y / step) * (size.Z / step) > most) step *= 1.26f;
        entity.Transform.UpdateWorldMatrix();
        return new ProbeGrid(entity.Transform.WorldMatrix.TranslationVector.ToNumerics() - size / 2, (int)(size.X / step) + 2, (int)(size.Y / step) + 2, (int)(size.Z / step) + 2, step);
    }

    public static Vector3 SizeOf(ComponentReader c) => Vector3.Max(c.Vector("Size", new(20, 6, 20)), new Vector3(.5f));

    /// <summary>Только лампы: они движутся, и их надо спрашивать каждый кадр.</summary>
    public void Lamps(List<BakeLamp> lamps)
    {
        lamps.Clear();
        foreach (var (id, record) in view.Records.With("Light"))
            if (view.Records.IsActive(id) && view.Find(id) is { } entity)
            {
                entity.Transform.UpdateWorldMatrix();
                lamps.Add(LampOf(new ComponentReader(record.Components["Light"]), entity.Transform.WorldMatrix.ToNumerics()));
            }
        emitters.Clear();
        foreach (var (id, glow) in glowing)
        {
            if (emitters.Count >= GlowLamps.Most) break;
            if (!view.Records.All.ContainsKey(id) || !view.Records.IsActive(id) || view.Find(id) is not { } entity || view.BoxOf(id) is not { } box)
                continue;
            entity.Transform.UpdateWorldMatrix();
            var world = entity.Transform.WorldMatrix.ToNumerics();
            AddGlow(box, world, glow, lamps);
        }
    }

    /// <summary>Светящийся предмет — это одна лампа посередине, а вытянутый — несколько вдоль него.</summary>
    private void AddGlow(Stride.Core.Mathematics.BoundingBox box, in Matrix4x4 world, Vector3 glow, List<BakeLamp> lamps)
    {
        var (half, extent) = (HalfOf(box, world), Vector3.Abs(box.Extent.ToNumerics()));
        var (longest, along) = half.X >= half.Y && half.X >= half.Z ? (half.X, Vector3.UnitX * extent.X) : half.Y >= half.Z ? (half.Y, Vector3.UnitY * extent.Y) : (half.Z, Vector3.UnitZ * extent.Z);
        float second = half.X + half.Y + half.Z - longest - Math.Min(half.X, Math.Min(half.Y, half.Z));
        int count = Math.Clamp((int)MathF.Round(longest / Math.Max(second, .01f)), 1, Math.Max(1, Math.Min(MostParts, GlowLamps.Most - emitters.Count)));
        float size = SizeOf(half);
        for (int i = 0; i < count; i++)
        {
            var place = Vector3.Transform(box.Center.ToNumerics() + along * ((2 * i + 1f) / count - 1), world);
            var lamp = new GlowSource(place, glow * size * size / count, Math.Clamp(size * MathF.Sqrt(Brightest(glow) / Dimmest), size * 4, 60));
            emitters.Add(lamp);
            lamps.Add(new BakeLamp(lamp.Place, Vector3.Zero, lamp.Color, lamp.Range, -1, -1));
        }
    }

    private const int MostParts = 3;

    /// <summary>Радиус шара с такой же поверхностью: сколько поверхности, столько и света.</summary>
    private static float SizeOf(Vector3 half) => Math.Max(.01f, MathF.Sqrt((half.X * half.Y + half.Y * half.Z + half.Z * half.X) / 3));

    private const float Dimmest = .005f;                // тусклее глаз не заметит: дальше лампа не светит

    private static float Brightest(Vector3 c) => Math.Max(c.X, Math.Max(c.Y, c.Z));

    /// <summary>Небольшой: лампа внутри его заменит. Пол или стена — нет, они светят через кубики.</summary>
    private static bool IsSmall(Vector3 half) => Brightest(half) <= MostCompact;

    private const float MostCompact = 2;                // метров от середины до края

    private static Vector3 HalfOf(Stride.Core.Mathematics.BoundingBox box, in Matrix4x4 world) =>
        Vector3.Abs(box.Extent.ToNumerics()) * new Vector3(Vector3.TransformNormal(Vector3.UnitX, world).Length(), Vector3.TransformNormal(Vector3.UnitY, world).Length(), Vector3.TransformNormal(Vector3.UnitZ, world).Length());

    private readonly List<GlowSource> emitters = [];

    /// <summary>Светящиеся предметы, которым положена настоящая лампа. Обновляется в Lamps.</summary>
    public IReadOnlyList<GlowSource> Emitters => emitters;

    /// <summary>Самые яркие предметы, светящиеся целиком.</summary>
    private readonly List<(string Id, Vector3 Glow)> glowing = [];

    /// <summary>Сколько света даёт предмет; ноль, если светится только его часть: окно дома светит через кубики, а не лампой посреди дома.</summary>
    private Vector3 WholeGlow(ComponentReader c)
    {
        var (name, material) = (c.Text("Model", ""), c.Text("Material", ""));
        if (assets.Model(name) is not { } file)
            return assets.Look(material) is { } own ? Materials.Glow(own) : default;
        var all = assets.MaterialsOf(name, file, material, new ComponentReader(c.Json("Materials"))).Select(assets.Materials.Glow).ToArray();
        return all.Length > 0 && all.All(g => g != Vector3.Zero) ? all.Aggregate(Vector3.Zero, (sum, g) => sum + g) / all.Length : default;
    }

    private void ChooseGlowing()
    {
        glowing.Clear();
        var found = new List<(string Id, Vector3 Glow, float Power)>();
        foreach (var (id, record) in view.Records.With("MeshRenderer"))
        {
            if (!view.Records.IsActive(id) || view.Find(id) is not { } entity || WholeGlow(new ComponentReader(record.Components["MeshRenderer"])) is var glow && glow == Vector3.Zero || view.BoxOf(id) is not { } box)
                continue;
            entity.Transform.UpdateWorldMatrix();
            var half = HalfOf(box, entity.Transform.WorldMatrix.ToNumerics());
            if (IsSmall(half)) found.Add((id, glow, Brightest(glow) * SizeOf(half) * SizeOf(half)));
        }
        glowing.AddRange(found.OrderByDescending(f => f.Power).Take(GlowLamps.Most).Select(f => (f.Id, f.Glow)));
    }

    private object? knownRecords;
    private readonly List<(string Id, Vector3 Color, Vector3 Glow)> crowd = [];

    /// <summary>Движущиеся предметы, ближние первыми: для Plasma они — коробки.</summary>
    public void Movers(List<LightMover> to, Vector3 eye)
    {
        to.Clear();
        Crowd();
        var found = new List<(LightMover Mover, float Far)>();
        foreach (var (id, color, glow) in crowd)
        {
            if (!view.Records.IsActive(id) || view.Find(id) is not { } entity || view.BoxOf(id) is not { } box)
                continue;
            entity.Transform.UpdateWorldMatrix();
            var place = Matrix4x4.CreateScale(Vector3.Abs(box.Extent.ToNumerics())) * Matrix4x4.CreateTranslation(box.Center.ToNumerics()) * entity.Transform.WorldMatrix.ToNumerics();
            float far = Vector3.Distance(place.Translation, eye);
            if (far < FarthestMover) found.Add((new LightMover(place, color, glow), far));
        }
        found.Sort(static (a, b) => a.Far.CompareTo(b.Far));
        foreach (var (mover, _) in found) to.Add(mover);
    }

    private const float FarthestMover = 40;

    /// <summary>Кто движется и какого он цвета: узнаём заново, только когда объекты поменялись. Кому досталась настоящая лампа, тот себя не загораживает.</summary>
    private void Crowd()
    {
        var all = view.Records.With("MeshRenderer");
        if (ReferenceEquals(all, knownRecords)) return;
        knownRecords = all;
        crowd.Clear();
        foreach (var (id, record) in all)
        {
            if (!Moving.Any(record.Components.ContainsKey) || glowing.Any(g => g.Id == id)) continue;
            var c = new ComponentReader(record.Components["MeshRenderer"]);
            var (name, material) = (c.Text("Model", ""), c.Text("Material", ""));
            if (assets.Model(name) is { } file)
            {
                var looks = assets.MaterialsOf(name, file, material, new ComponentReader(c.Json("Materials")));
                var colors = looks.Select(assets.Materials.Average).DefaultIfEmpty(Vector3.One).ToArray();
                var glows = looks.Select(assets.Materials.Glow).DefaultIfEmpty().ToArray();
                crowd.Add((id, colors.Aggregate(Vector3.Add) / colors.Length, glows.Aggregate(Vector3.Add) / glows.Length));
            }
            else if (assets.Look(material) is { } look)
                crowd.Add((id, assets.Materials.Average(look), Materials.Glow(look)));
            else crowd.Add((id, Linear(c.Color("Color", Vector3.One)), Vector3.Zero));
        }
    }

    /// <summary>Что собрали: по три точки, цвету и свечению на треугольник.</summary>
    private sealed record Surfaces(List<Vector3> Points, List<Vector3> Colors, List<Vector3> Glows);

    public BakeScene Collect()
    {
        ChooseGlowing();
        knownRecords = null;            // и цвета движущихся могли поменяться
        var lit = glowing.Select(g => g.Id).ToHashSet();          // их прямой свет считают лампы: в кубики они не идут
        var (to, lamps) = (new Surfaces([], [], []), new List<BakeLamp>());
        ComponentReader? skyValues = null;
        foreach (var (id, record) in view.Records.All)
        {
            if (!view.Records.IsActive(id) || view.Find(id) is not { } entity) continue;
            entity.Transform.UpdateWorldMatrix();
            var world = entity.Transform.WorldMatrix.ToNumerics();
            if (record.Components.TryGetValue("Sky", out var above))
                skyValues = new ComponentReader(above);
            if (record.Components.TryGetValue("Light", out var lamp))
                lamps.Add(LampOf(new ComponentReader(lamp), world));
            if (record.Components.TryGetValue("Terrain", out var land) && lands.GridOf(entity) is { } grid)
                AddLand(grid, new ComponentReader(land), world, to);
            if (!record.Components.TryGetValue("MeshRenderer", out var mesh)) continue;
            if (!lit.Contains(id) && !Moving.Any(record.Components.ContainsKey))
                AddMesh(new ComponentReader(mesh), world, to);
        }
        Func<Vector3, Vector3> sky = skyValues is { } values ? SkyOf(values, assets.Find, lamps) : _ => Vector3.Zero;
        return new BakeScene([.. to.Points], [.. to.Colors], lamps, sky, [.. to.Glows]);
    }

    private static Vector3 Linear(Vector3 color)
    {
        var c = color.ToColor().ToLinear();
        return new Vector3(c.R, c.G, c.B);
    }

    private static Func<Vector3, Vector3> SkyOf(ComponentReader c, Func<string, string?> find, List<BakeLamp> lamps)
    {
        if (c.Text("Type", "Gradient") == "Atmosphere")          // небо по рассеянию: солнце — самая сильная лампа без дальности
        {
            float strength = Math.Max(0, c.Float("Intensity", 1)) * SkyView.LightPower;
            float haze = Math.Clamp(c.Float("Haze", .3f), 0, 1);
            var land = Linear(c.Color("GroundColor", new(.4f, .4f, .4f)));
            var suns = lamps.Where(lamp => lamp.Range == 0).ToList();
            var sun = suns.Count > 0 ? -suns.MaxBy(lamp => lamp.Color.Length()).Way : Vector3.Normalize(new Vector3(.4f, .5f, .3f));
            var table = PG.Core.Sky.Atmosphere.Table(sun, haze, land);
            return way => table(way) * strength;
        }
        if (PG.Rendering.Views.SkyPicture.Of(c, find) is { } picture)          // небо картинкой: свет — из неё
        {
            float strength = Math.Max(0, c.Float("Intensity", 1)) * SkyView.LightPower;
            return way => picture.Sample(way) * strength;
        }
        Vector3 top = Linear(c.Color("TopColor", new(.25f, .5f, .9f))), horizon = Linear(c.Color("HorizonColor", new(.8f, .88f, .95f))), ground = Linear(c.Color("GroundColor", new(.4f, .4f, .4f)));
        float power = Math.Max(0, c.Float("Intensity", 1)) * SkyView.LightPower;
        return way => power * (way.Y >= 0 ? Vector3.Lerp(horizon, top, MathF.Pow(way.Y, .55f)) : Vector3.Lerp(horizon, ground, MathF.Min(1, -way.Y * 6)));
    }

    private static BakeLamp LampOf(ComponentReader c, in Matrix4x4 world)
    {
        var kind = c.Text("Type", "Directional");
        bool sun = kind is not ("Point" or "Spot" or "Rect");          // прямоугольная лампа в отражённом свете — как точечная той же силы
        // тот же цвет (с температурой) и та же сила (в любых единицах), что у прямого света; Indirect Multiplier — сколько его
        // идёт в отражённый свет (её 10.12: температура не доходила до стен, множителя не было)
        var color = Linear(LightView.Tint(c)) * LightView.Power(c, kind) * Math.Max(0, c.Float("IndirectMultiplier", 1));
        var way = Vector3.Normalize(Vector3.TransformNormal(-Vector3.UnitZ, world));
        float angle = Math.Clamp(c.Float("Angle", 45), 1, 170) * MathF.PI / 360, soft = Math.Clamp(c.Float("Softness", .3f), .01f, 1);
        float range = sun ? 0 : Math.Max(.1f, c.Float("Range", 12));
        if (kind == "Rect") return new BakeLamp(world.Translation, way, color, range, 0, 1);      // светит вперёд полусферой, к краям слабее
        return new BakeLamp(world.Translation, way, color, range, kind == "Spot" ? MathF.Cos(angle) : -1, MathF.Cos(angle * (1 - soft)));
    }

    private void AddMesh(ComponentReader c, in Matrix4x4 world, Surfaces to)
    {
        var (name, own) = (c.Text("Model", ""), assets.Look(c.Text("Material", "")));
        if (assets.Model(name) is { } file)
        {
            if (file.Solid.Value is not { } solid) return;
            var looks = assets.MaterialsOf(name, file, c.Text("Material", ""), new ComponentReader(c.Json("Materials")));         // у каждой детали свой: светится окно, а не весь дом
            for (int part = 0, start = 0; part < Math.Min(looks.Length, solid.Ends.Length); start = solid.Ends[part++])
                Add(solid.Points, solid.Indices.AsSpan(start..solid.Ends[part]), world, assets.Materials.Average(looks[part]), assets.Materials.Glow(looks[part]), to);
            return;
        }
        var (shape, indices) = Primitives.Solid(c.Text("Mesh", "Cube"));
        Add(shape, indices, world, own is null ? Linear(c.Color("Color", Vector3.One)) : assets.Materials.Average(own), own is null ? default : Materials.Glow(own), to);
    }

    private static void Add(Vector3[] from, ReadOnlySpan<int> indices, in Matrix4x4 world, Vector3 color, Vector3 glow, Surfaces to, bool clockwise = true)
    {
        // у Stride лицо треугольника — по часовой стрелке, у лучей — наоборот
        bool mirrored = clockwise != world.GetDeterminant() < 0;
        for (int i = 0; i + 2 < indices.Length; i += 3)
        {
            to.Points.Add(Vector3.Transform(from[indices[i]], world));
            to.Points.Add(Vector3.Transform(from[indices[mirrored ? i + 2 : i + 1]], world));
            to.Points.Add(Vector3.Transform(from[indices[mirrored ? i + 1 : i + 2]], world));
            to.Colors.Add(color);
            to.Glows.Add(glow);
        }
    }

    private static void AddLand(TerrainGrid grid, ComponentReader c, in Matrix4x4 world, Surfaces to)
    {
        int side = grid.Side;
        float step = grid.Size / (side - 1);
        var shape = new Vector3[side * side];
        for (int i = 0; i < shape.Length; i++)
            shape[i] = new Vector3(i % side * step - grid.Size / 2, grid.Heights[i], i / side * step - grid.Size / 2);
        var indices = new List<int>();
        for (int y = 0; y + TerrainSkip < side; y += TerrainSkip)
            for (int x = 0; x + TerrainSkip < side; x += TerrainSkip)
            {
                int a = y * side + x, b = a + TerrainSkip, d = a + TerrainSkip * side;
                indices.AddRange([a, d, b, b, d, d + TerrainSkip]);
            }
        Add(shape, [.. indices], world, Linear(c.Color("Layer1", new(.4f, .6f, .3f))), default, to, clockwise: false);
    }
}
