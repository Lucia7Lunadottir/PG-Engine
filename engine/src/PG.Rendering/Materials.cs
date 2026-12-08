using Stride.Core.Mathematics;
using Stride.Graphics;
using Stride.Rendering;
using Stride.Rendering.Materials;
using Stride.Rendering.Materials.ComputeColors;

namespace PG.Rendering;

/// <summary>Как выглядит поверхность.</summary>
public sealed record MaterialLook
{
    public Color3 Color { get; init; } = new(1f, 1f, 1f);
    public Texture? Texture { get; init; }
    public float Tiling { get; init; } = 1f;
    public float Metallic { get; init; }
    public float Roughness { get; init; } = .6f;
    public Color3 Emission { get; init; }
    public float EmissionPower { get; init; }
    public float Opacity { get; init; } = 1f;
}

/// <summary>Материалы. Одинаковый вид — один и тот же материал: видеокарта рисует их пачкой.</summary>
public sealed class Materials(GraphicsDevice device)
{
    private readonly Dictionary<MaterialLook, Material> cache = [];

    /// <summary>Эти картинки сейчас исчезнут: материалы с ними больше не нужны.</summary>
    public void Forget(IReadOnlySet<Texture> textures)
    {
        foreach (var look in cache.Keys.Where(l => l.Texture is { } t && textures.Contains(t)).ToList()) cache.Remove(look);
    }

    public Material Create(MaterialLook look)
    {
        if (cache.TryGetValue(look, out var found)) return found;
        IComputeColor color = new ComputeColor(new Color4(look.Color, 1f));
        if (look.Texture is not null)
        {
            var picture = new ComputeTextureColor(look.Texture) { Scale = new Vector2(look.Tiling) };
            color = new ComputeBinaryColor(picture, color, BinaryOperator.Multiply);
        }
        return cache[look] = Create(color, look);
    }

    private Material Create(IComputeColor diffuse, MaterialLook look)
    {
        var parts = new MaterialAttributes
        {
            Diffuse = new MaterialDiffuseMapFeature(diffuse),
            DiffuseModel = new MaterialDiffuseLambertModelFeature(),
            MicroSurface = new MaterialGlossinessMapFeature(new ComputeFloat(1f - Math.Clamp(look.Roughness, .05f, 1f))),
            Specular = new MaterialMetalnessMapFeature(new ComputeFloat(Math.Clamp(look.Metallic, 0f, 1f))),
            SpecularModel = new MaterialSpecularMicrofacetModelFeature(),
        };
        if (look.EmissionPower > 0f)
            parts.Emissive = new MaterialEmissiveMapFeature(new ComputeColor(new Color4(look.Emission, 1f))) { Intensity = new ComputeFloat(look.EmissionPower) };
        if (look.Opacity < 1f)
            parts.Transparency = new MaterialTransparencyBlendFeature { Alpha = new ComputeFloat(Math.Max(0f, look.Opacity)) };
        return Material.New(device, new MaterialDescriptor { Attributes = parts });
    }
}
