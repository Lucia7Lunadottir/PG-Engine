using PG.Core;
using PG.Rendering.Assets;
using Stride.Engine;
using Stride.Rendering;

namespace PG.Rendering.Views;

/// <summary>Готовая форма или модель из файла.</summary>
public sealed class MeshView(Primitives primitives, AssetLibrary assets) : IComponentView
{
    public string Component => "MeshRenderer";

    public void Show(Entity entity, ComponentReader c)
    {
        var own = assets.Look(c.Text("Material", ""));      // материал из файла главнее цвета объекта
        var file = assets.Model(c.Text("Model", ""));
        var model = new Model();
        if (file is null) Add(model, primitives.Get(c.Text("Mesh", "Cube")), assets.Materials.Create(own ?? Plain(c)));
        else
            foreach (var (mesh, material) in file.Parts)
                Add(model, mesh, own is null ? material : assets.Materials.Create(own));
        entity.Add(new ModelComponent(model) { IsShadowCaster = c.Bool("CastShadows", true) });
    }

    private static MaterialLook Plain(ComponentReader c) => new()
    {
        Color = c.Color("Color", System.Numerics.Vector3.One).ToColor(),
        Metallic = c.Float("Metallic", 0f),
        Roughness = c.Float("Roughness", .6f),
    };

    private static void Add(Model model, Mesh mesh, Material material)
    {
        // одна и та же сетка бывает в разных моделях, а номер материала у неё свой в каждой
        model.Meshes.Add(new Mesh(mesh) { MaterialIndex = model.Materials.Count });
        model.Materials.Add(material);
    }
}
