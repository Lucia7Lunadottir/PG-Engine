using PG.Core;
using Stride.Engine;
using Stride.Rendering;

namespace PG.Rendering.Views;

public sealed class MeshView(Primitives primitives, Materials materials) : IComponentView
{
    public string Component => "MeshRenderer";

    public void Show(Entity entity, ComponentReader c)
    {
        var model = new Model { primitives.Get(c.Text("Mesh", "Cube")) };
        model.Materials.Add(materials.Get(
            c.Color("Color", System.Numerics.Vector3.One).ToColor(),
            Math.Clamp(c.Float("Metallic", 0f), 0f, 1f),
            Math.Clamp(c.Float("Roughness", .6f), .05f, 1f)));
        entity.Add(new ModelComponent(model) { IsShadowCaster = c.Bool("CastShadows", true) });
    }
}
