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
    private static readonly string[] Moving = ["RigidBody", "Animator", "Door", "Joint", "ParticleSystem", .. Characters.Bodies];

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
        foreach (var (id, glow) in glowing)
            if (view.Records.All.ContainsKey(id) && view.Records.IsActive(id) && view.Find(id) is { } entity && view.BoxOf(id) is { } box)
            {
                entity.Transform.UpdateWorldMatrix();
                var world = entity.Transform.WorldMatrix.ToNumerics();
                var half = Vector3.Abs(box.Extent.ToNumerics());
                float radius = (half.X * Vector3.TransformNormal(Vector3.UnitX, world).Length() + half.Y * Vector3.TransformNormal(Vector3.UnitY, world).Length() + half.Z * Vector3.TransformNormal(Vector3.UnitZ, world).Length()) / 3;
                lamps.Add(BakeLamp.Ball(Vector3.Transform(box.Center.ToNumerics(), world), glow, Math.Max(radius, .01f)));
            }
    }

    /// <summary>Что собрали: по три точки, цвету и свечению на треугольник.</summary>
    private sealed record Surfaces(List<Vector3> Points, List<Vector3> Colors, List<Vector3> Glows);

    /// <summary>Движущиеся предметы, которые светятся сами.</summary>
    private readonly List<(string Id, Vector3 Glow)> glowing = [];

    private Vector3 GlowOf(ComponentReader c)
    {
        var (name, material) = (c.Text("Model", ""), c.Text("Material", ""));
        if (assets.Model(name) is not { } file) return assets.Look(material) is { } own ? Materials.Glow(own) : default;
        var all = assets.MaterialsOf(name, file, material, new ComponentReader(c.Json("Materials")));
        return all.Aggregate(Vector3.Zero, (sum, m) => sum + assets.Materials.Glow(m)) / Math.Max(1, all.Length);
    }

    public BakeScene Collect()
    {
        glowing.Clear();
        var (to, lamps) = (new Surfaces([], [], []), new List<BakeLamp>());
        Func<Vector3, Vector3> sky = _ => Vector3.Zero;
        foreach (var (id, record) in view.Records.All)
        {
            if (!view.Records.IsActive(id) || view.Find(id) is not { } entity) continue;
            entity.Transform.UpdateWorldMatrix();
            var world = entity.Transform.WorldMatrix.ToNumerics();
            if (record.Components.TryGetValue("Sky", out var above)) sky = SkyOf(new ComponentReader(above));
            if (record.Components.TryGetValue("Light", out var lamp)) lamps.Add(LampOf(new ComponentReader(lamp), world));
            if (record.Components.TryGetValue("Terrain", out var land) && lands.GridOf(entity) is { } grid) AddLand(grid, new ComponentReader(land), world, to);
            if (!record.Components.TryGetValue("MeshRenderer", out var mesh)) continue;
            if (!Moving.Any(record.Components.ContainsKey)) AddMesh(new ComponentReader(mesh), world, to);
            else if (GlowOf(new ComponentReader(mesh)) is var glow && glow != Vector3.Zero) glowing.Add((id, glow));
        }
        return new BakeScene([.. to.Points], [.. to.Colors], lamps, sky, [.. to.Glows]);
    }

    private static Vector3 Linear(Vector3 color)
    {
        var c = color.ToColor().ToLinear();
        return new Vector3(c.R, c.G, c.B);
    }

    private static Func<Vector3, Vector3> SkyOf(ComponentReader c)
    {
        Vector3 top = Linear(c.Color("TopColor", new(.25f, .5f, .9f))), horizon = Linear(c.Color("HorizonColor", new(.8f, .88f, .95f))), ground = Linear(c.Color("GroundColor", new(.4f, .4f, .4f)));
        float power = Math.Max(0, c.Float("Intensity", 1)) * SkyView.LightPower;
        return way => power * (way.Y >= 0 ? Vector3.Lerp(horizon, top, MathF.Pow(way.Y, .55f)) : Vector3.Lerp(horizon, ground, MathF.Min(1, -way.Y * 6)));
    }

    private static BakeLamp LampOf(ComponentReader c, in Matrix4x4 world)
    {
        var kind = c.Text("Type", "Directional");
        bool sun = kind is not ("Point" or "Spot");
        var color = Linear(c.Color("Color", Vector3.One)) * Math.Max(0, c.Float("Intensity", 1)) * (sun ? LightView.SunPower : LightView.LampPower);
        var way = Vector3.Normalize(Vector3.TransformNormal(-Vector3.UnitZ, world));
        float angle = Math.Clamp(c.Float("Angle", 45), 1, 170) * MathF.PI / 360, soft = Math.Clamp(c.Float("Softness", .3f), .01f, 1);
        return new BakeLamp(world.Translation, way, color, sun ? 0 : Math.Max(.1f, c.Float("Range", 12)), kind == "Spot" ? MathF.Cos(angle) : -1, MathF.Cos(angle * (1 - soft)));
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
        for (int i = 0; i < shape.Length; i++) shape[i] = new Vector3(i % side * step - grid.Size / 2, grid.Heights[i], i / side * step - grid.Size / 2);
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
