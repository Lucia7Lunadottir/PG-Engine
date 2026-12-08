using PG.Core;
using Stride.Core.Mathematics;
using Stride.Graphics;
using Stride.Rendering;
using Stride.Rendering.Materials;
using Stride.Rendering.Materials.ComputeColors;

namespace PG.Rendering.Views;

/// <summary>Поля шейдера PgTerrainColor.</summary>
public static class PgTerrainColorKeys
{
    public static readonly ValueParameterKey<Vector4> Tint0 = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> Tint1 = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> Tint2 = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> Tint3 = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> Soft = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> TrackArea = ParameterKeys.NewValue<Vector4>();
    public static readonly ObjectParameterKey<Texture> Tracks = ParameterKeys.NewObject<Texture>();
    public static readonly ObjectParameterKey<Texture> Picture0 = ParameterKeys.NewObject<Texture>();
    public static readonly ObjectParameterKey<Texture> Picture1 = ParameterKeys.NewObject<Texture>();
    public static readonly ObjectParameterKey<Texture> Picture2 = ParameterKeys.NewObject<Texture>();
    public static readonly ObjectParameterKey<Texture> Picture3 = ParameterKeys.NewObject<Texture>();
}

/// <summary>Материал земли: четыре слоя краски, у каждого свой цвет и своя картинка.</summary>
public sealed class TerrainMaterial(GraphicsDevice device)
{
    // не поля: статические поля с ключами Stride регистрирует сам и на массиве падает
    private static ValueParameterKey<Vector4>[] Tints => [PgTerrainColorKeys.Tint0, PgTerrainColorKeys.Tint1, PgTerrainColorKeys.Tint2, PgTerrainColorKeys.Tint3];
    private static ObjectParameterKey<Texture>[] Pictures => [PgTerrainColorKeys.Picture0, PgTerrainColorKeys.Picture1, PgTerrainColorKeys.Picture2, PgTerrainColorKeys.Picture3];

    public Material Material { get; } = Material.New(device, new MaterialDescriptor
    {
        Attributes = new MaterialAttributes
        {
            Diffuse = new MaterialDiffuseMapFeature(new ComputeShaderClassColor { MixinReference = "PgTerrainColor" }),
            DiffuseModel = new MaterialDiffuseLambertModelFeature(),
            MicroSurface = new MaterialGlossinessMapFeature(new ComputeFloat(.1f)),
            Specular = new MaterialMetalnessMapFeature(new ComputeFloat(0f)),
            SpecularModel = new MaterialSpecularMicrofacetModelFeature(),
        },
    });

    /// <summary>Показать слои из компонента Terrain.</summary>
    /// <remarks>tracks — следы вокруг камеры.</remarks>
    public void Show(ComponentReader c, Func<string, Texture?> find, Texture tracks)
    {
        foreach (var pass in Material.Passes)
        {
            pass.Parameters.Set(PgTerrainColorKeys.Soft, new Vector4(Soft(c, 1), Soft(c, 2), Soft(c, 3), Soft(c, 4)));
            pass.Parameters.Set(PgTerrainColorKeys.TrackArea, new Vector4(PG.Core.Terrains.TrackMap.Area, PG.Core.Terrains.TrackMap.Cell, 0, 0));
            pass.Parameters.Set(PgTerrainColorKeys.Tracks, tracks);
        }
        for (int i = 0; i < TerrainData.Layers; i++)
        {
            var color = c.Color($"Layer{i + 1}", new(.4f, .6f, .3f));
            var picture = find(c.Text($"Texture{i + 1}", ""));
            foreach (var pass in Material.Passes)
            {
                pass.Parameters.Set(Tints[i], new Vector4(color.X, color.Y, color.Z, 1 / Math.Max(.05f, c.Float($"Tiling{i + 1}", 4))));
                pass.Parameters.Set(Pictures[i], picture ?? device.GetSharedWhiteTexture());
            }
        }
    }

    private static float Soft(ComponentReader c, int layer) => Math.Clamp(c.Float($"Softness{layer}", 0), 0, 1);
}
