using PG.Core;
using Stride.Core.Mathematics;
using Stride.Engine;
using Stride.Rendering;

namespace PG.Rendering.Views;

/// <summary>
/// Компонент Water: вода, встроенная в движок (её 10.12). Плоскость Water мелкой сеткой (волны двигают вершины) и встроенный
/// шейдер Shaders/Water.pgsl; его Properties — поля компонента: цвет мелководья и глубины, волны, рябь, пена.
/// Размер — масштабом объекта (10 × 10 м при масштабе 1).
/// </summary>
public sealed class WaterView(Primitives primitives, Materials materials, Water.WaterRipples ripples, Water.SplashSpray spray, Water.GpuSplash gpuSpray) : IComponentView
{
    private static readonly Lazy<ShaderGraph> Shader = new(() =>
    {
        using var stream = typeof(WaterView).Assembly.GetManifestResourceStream("Water.pgsl")!;
        return ShaderCode.Read(new StreamReader(stream).ReadToEnd(), []) ?? throw new InvalidDataException("Water.pgsl");
    });

    public string Component => "Water";

    public void Show(Entity entity, ComponentReader c)
    {
        var graph = Shader.Value;
        drops[entity] = (Water.SplashShape.Many(Math.Clamp(c.Float("SplashDrops", 300), 0, 30000)), c.Bool("SplashOnGpu", false));
        if (drops[entity].Gpu) gpuSpray.Warm(entity.Transform.Position);
        var values = graph.Values.Select(v => v.IsColor ? Linear(c.Color(v.Name, new System.Numerics.Vector3(v.Value.X, v.Value.Y, v.Value.Z))) : new Vector4(c.Float(v.Name, v.Value.X))).ToArray();
        // EmissionPower 1: дно сквозь воду и отражение — её Emission; с нулём (по умолчанию) их не было видно вовсе (11.12)
        int map = graph.Pictures.ToList().FindIndex(p => p.Name == "RippleMap");
        var pictures = new Stride.Graphics.Texture?[Math.Max(0, map + 1)];
        if (map >= 0) pictures[map] = ripples.Map;          // сетка ряби: движок обновляет её каждый кадр
        var graphLook = new GraphLook(graph, values, pictures);
        var look = new MaterialLook { Graph = graphLook, Style = "Lit", Blend = "Transparent", Roughness = .05f, EmissionPower = 1 };
        var model = new Model();
        var mesh = new Mesh(primitives.Get("Water")) { MaterialIndex = 0 };
        model.Meshes.Add(mesh);
        var material = materials.Create(look);
        model.Materials.Add(material);
        int Slot(string name) => graph.Values.ToList().FindIndex(v => v.Name == name);
        if (map >= 0 && Slot("RippleArea") >= 0)
        {
            ripples.Use(material, graphLook.Copy(), Slot("RippleX"), Slot("RippleZ"), Slot("RippleArea"));
            ripples.Picture(material, map);
        }
        // в снимок отражения сама вода не попадает: иначе она отражала бы себя (SidePass не рисует слой Glass)
        entity.Add(new ModelComponent(model) { IsShadowCaster = false, RenderGroup = Mirrors.SidePass.Glass });
    }

    /// <summary>
    /// Перед кадром: где вода и кто в ней — рябь (Water/WaterRipples.cs). Кто может тронуть воду — объекты с MeshRenderer: ноги
    /// и размер — по коробке модели, у кого её нет (герой пачкой) — по месту и обычному росту.
    /// </summary>
    public void Step(SceneView view, System.Numerics.Vector3 eye, float delta)
    {
        surfaces.Clear();
        foreach (var (id, _) in view.Records.With("Water"))
            if (view.Records.IsActive(id) && view.Find(id) is { } water)
            {
                water.Transform.UpdateWorldMatrix();
                var m = water.Transform.WorldMatrix;
                surfaces.Add((m.TranslationVector, m.TranslationVector.Y, new Vector2(m.Row1.XYZ().Length(), m.Row3.XYZ().Length()) * 5, drops.GetValueOrDefault(water, (1, false))));
            }
        if (surfaces.Count > 0) ripples.Look(new Vector3(eye.X, eye.Y, eye.Z), delta, surfaces, Movers(view));
        else ripples.Splashes.Clear();
        foreach (var (place, surface, strength, size, (many, gpu)) in ripples.Splashes) ((Water.ISplash)(gpu ? gpuSpray : spray)).Burst(place, surface, strength, size, many);
        spray.Step(delta);
        gpuSpray.Step(delta);
        foreach (var (place, size) in spray.Landed) ripples.Drip(place, size);
    }

    private readonly List<(Vector3 Center, float Y, Vector2 Half, (float Many, bool Gpu) Drops)> surfaces = [];
    private readonly Dictionary<Entity, (float Many, bool Gpu)> drops = [];

    /// <summary>Кто может тронуть воду: и рябь, и вода в коробке (Fluid/FluidView.cs) берут их отсюда.</summary>
    public static IEnumerable<Mover> Movers(SceneView view)
    {
        foreach (var (id, _) in view.Records.With("MeshRenderer"))
        {
            if (!view.Records.IsActive(id) || view.Find(id) is not { } entity) continue;
            entity.Transform.UpdateWorldMatrix();           // Stride пересчитает мир только при рисовании — а нам нужно сейчас
            var world = entity.Transform.WorldMatrix;
            // габариты — общим SceneView.BoxOf: он знает и модели пачкой на видеокарте (у них нет своей ModelComponent —
            // без этого каждый предмет был заглушкой 0,8 × 1,5 м, 17.12)
            if (view.BoxOf(id) is { } local)
            {
                BoundingBox.Transform(ref local, ref world, out var box);
                yield return new(id, new Vector3(box.Center.X, box.Minimum.Y, box.Center.Z), box.Maximum.Y - box.Minimum.Y, Math.Max(box.Extent.X, box.Extent.Z), new Vector2(box.Extent.X, box.Extent.Z));
            }
            else yield return new(id, world.TranslationVector, 1.5f, .4f, new Vector2(.4f));
        }
    }

    private static Vector4 Linear(System.Numerics.Vector3 srgb)
    {
        var c = new Color3(srgb.X, srgb.Y, srgb.Z).ToLinear();
        return new Vector4(c.R, c.G, c.B, 1);
    }
}

/// <summary>Кто в воде: где ноги, рост, радиус (для ряби) и половины коробки по X и Z в мире (для воды Fluid).</summary>
public readonly record struct Mover(string Id, Vector3 Feet, float Height, float Radius, Vector2 Half);
