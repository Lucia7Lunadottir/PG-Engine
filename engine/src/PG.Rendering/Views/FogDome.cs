using Stride.Core.Mathematics;
using Stride.Engine;
using Stride.Graphics;
using Stride.Rendering;
using Stride.Rendering.Materials;
using Stride.Rendering.Materials.ComputeColors;

namespace PG.Rendering.Views;

/// <summary>Поле шейдера MaterialSurfacePixelStageCompositor.</summary>
public static class MaterialSurfacePixelStageCompositorKeys
{
    public static readonly ValueParameterKey<float> PgSkyDome = ParameterKeys.NewValue<float>();
}

/// <summary>
/// Лучи на фоне неба. Небо — картинка, а не предмет: свет тумана перед ним некому посчитать. Купол вокруг камеры, почти у дальней
/// границы, виден только там, где за ним ничего нет, и складывает с небом свет в тумане (MaterialSurfacePixelStageCompositor, PgSkyDome).
/// </summary>
public sealed class FogDome(GraphicsDevice device, Scene scene, Primitives primitives)
{
    private Entity? dome;

    /// <summary>Перед кадром. on — туман с лучами есть.</summary>
    public void Update(Vector3 eye, float far, bool on)
    {
        if (!on)
        {
            if (dome?.Scene is not null) scene.Entities.Remove(dome);
            return;
        }
        dome ??= Make();
        if (dome.Scene is null) scene.Entities.Add(dome);
        dome.Transform.Position = eye;
        dome.Transform.Scale = new Vector3(far * .9f);
    }

    private Entity Make()
    {
        var material = Material.New(device, new MaterialDescriptor
        {
            Attributes = new MaterialAttributes
            {
                Diffuse = new MaterialDiffuseMapFeature(new ComputeColor(Color4.Black)),
                DiffuseModel = new MaterialDiffuseLambertModelFeature(),
                Transparency = new MaterialTransparencyAdditiveFeature { Alpha = new ComputeFloat(0) },
                CullMode = CullMode.None,                   // камера внутри
            },
        });
        foreach (var pass in material.Passes)
        {
            pass.Parameters.Set(MaterialSurfacePixelStageCompositorKeys.PgSkyDome, 1f);
            pass.HasTransparency = true;
        }
        var model = new Model { primitives.Get("Sphere") };
        model.Materials.Add(material);
        var entity = new Entity("FogDome") { new ModelComponent(model) { IsShadowCaster = false } };
        return entity;
    }
}
