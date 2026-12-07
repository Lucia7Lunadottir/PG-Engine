using Stride.Core.Mathematics;
using Stride.Graphics;
using Stride.Rendering;
using Stride.Rendering.Materials;
using Stride.Rendering.Materials.ComputeColors;

namespace PG.Rendering;

/// <summary>Материалы. Одинаковые настройки — один и тот же материал: видеокарта рисует их пачкой.</summary>
public sealed class Materials(GraphicsDevice device)
{
    private readonly Dictionary<(Color3, float, float), Material> cache = [];

    public Material Get(Color3 color, float metallic, float roughness)
    {
        var key = (color, metallic, roughness);
        if (cache.TryGetValue(key, out var found)) return found;
        return cache[key] = Create(new ComputeColor(new Color4(color, 1f)), metallic, roughness);
    }

    /// <summary>Материал, который красит по цвету вершин (ландшафт).</summary>
    public Material VertexColored() => Create(new ComputeVertexStreamColor(), 0f, .9f);

    private Material Create(IComputeColor diffuse, float metallic, float roughness) =>
        Material.New(device, new MaterialDescriptor
        {
            Attributes =
            {
                Diffuse = new MaterialDiffuseMapFeature(diffuse),
                DiffuseModel = new MaterialDiffuseLambertModelFeature(),
                MicroSurface = new MaterialGlossinessMapFeature(new ComputeFloat(1f - roughness)),
                Specular = new MaterialMetalnessMapFeature(new ComputeFloat(metallic)),
                SpecularModel = new MaterialSpecularMicrofacetModelFeature(),
            },
        });
}
