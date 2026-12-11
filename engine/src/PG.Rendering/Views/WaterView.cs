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
public sealed class WaterView(Primitives primitives, Materials materials) : IComponentView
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
        var values = graph.Values.Select(v => v.IsColor ? Linear(c.Color(v.Name, new System.Numerics.Vector3(v.Value.X, v.Value.Y, v.Value.Z))) : new Vector4(c.Float(v.Name, v.Value.X))).ToArray();
        // EmissionPower 1: дно сквозь воду и отражение — её Emission; с нулём (по умолчанию) их не было видно вовсе (11.12)
        var look = new MaterialLook { Graph = new GraphLook(graph, values, []), Style = "Lit", Blend = "Transparent", Roughness = .05f, EmissionPower = 1 };
        var model = new Model();
        var mesh = new Mesh(primitives.Get("Water")) { MaterialIndex = 0 };
        model.Meshes.Add(mesh);
        var material = materials.Create(look);
        model.Materials.Add(material);
        // в снимок отражения сама вода не попадает: иначе она отражала бы себя (SidePass не рисует слой Glass)
        entity.Add(new ModelComponent(model) { IsShadowCaster = false, RenderGroup = Mirrors.SidePass.Glass });
    }

    private static Vector4 Linear(System.Numerics.Vector3 srgb)
    {
        var c = new Color3(srgb.X, srgb.Y, srgb.Z).ToLinear();
        return new Vector4(c.R, c.G, c.B, 1);
    }
}
