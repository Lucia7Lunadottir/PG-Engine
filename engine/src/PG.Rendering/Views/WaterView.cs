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
        var look = new MaterialLook { Graph = new GraphLook(graph, values, []), Style = "Lit", Blend = "Transparent", Roughness = .05f };
        var model = new Model();
        var mesh = new Mesh(primitives.Get("Water")) { MaterialIndex = 0 };
        model.Meshes.Add(mesh);
        model.Materials.Add(materials.Create(look));
        entity.Add(new ModelComponent(model) { IsShadowCaster = false });
    }

    private static Vector4 Linear(System.Numerics.Vector3 srgb)
    {
        var c = new Color3(srgb.X, srgb.Y, srgb.Z).ToLinear();
        return new Vector4(c.R, c.G, c.B, 1);
    }
}
