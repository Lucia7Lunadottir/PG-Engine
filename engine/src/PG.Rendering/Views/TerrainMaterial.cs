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
    public static readonly ValueParameterKey<Vector4> Tint4 = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> Tint5 = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> Tint6 = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> Tint7 = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> Soft = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> Soft2 = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> TrackArea = ParameterKeys.NewValue<Vector4>();
    public static readonly ObjectParameterKey<Texture> Tracks = ParameterKeys.NewObject<Texture>();
    public static readonly ObjectParameterKey<Texture> Picture0 = ParameterKeys.NewObject<Texture>();
    public static readonly ObjectParameterKey<Texture> Picture1 = ParameterKeys.NewObject<Texture>();
    public static readonly ObjectParameterKey<Texture> Picture2 = ParameterKeys.NewObject<Texture>();
    public static readonly ObjectParameterKey<Texture> Picture3 = ParameterKeys.NewObject<Texture>();
    public static readonly ObjectParameterKey<Texture> Picture4 = ParameterKeys.NewObject<Texture>();
    public static readonly ObjectParameterKey<Texture> Picture5 = ParameterKeys.NewObject<Texture>();
    public static readonly ObjectParameterKey<Texture> Picture6 = ParameterKeys.NewObject<Texture>();
    public static readonly ObjectParameterKey<Texture> Picture7 = ParameterKeys.NewObject<Texture>();
}

/// <summary>Материал земли: до восьми слоёв краски, у каждого свой цвет и своя картинка.</summary>
public sealed class TerrainMaterial(GraphicsDevice device)
{
    // не поля: статические поля с ключами Stride регистрирует сам и на массиве падает
    private static ValueParameterKey<Vector4>[] Tints => [PgTerrainColorKeys.Tint0, PgTerrainColorKeys.Tint1, PgTerrainColorKeys.Tint2, PgTerrainColorKeys.Tint3,
                                                          PgTerrainColorKeys.Tint4, PgTerrainColorKeys.Tint5, PgTerrainColorKeys.Tint6, PgTerrainColorKeys.Tint7];
    private static ObjectParameterKey<Texture>[] Pictures => [PgTerrainColorKeys.Picture0, PgTerrainColorKeys.Picture1, PgTerrainColorKeys.Picture2, PgTerrainColorKeys.Picture3,
                                                              PgTerrainColorKeys.Picture4, PgTerrainColorKeys.Picture5, PgTerrainColorKeys.Picture6, PgTerrainColorKeys.Picture7];

    public Material Material { get; } = Material.New(device, new MaterialDescriptor
    {
        Attributes = new MaterialAttributes
        {
            Diffuse = new MaterialDiffuseMapFeature(new ComputeShaderClassColor { MixinReference = "PgTerrainColor" }),
            DiffuseModel = new MaterialDiffuseLambertModelFeature(),
            MicroSurface = new MaterialGlossinessMapFeature(new ComputeFloat(.1f)),
            Specular = new MaterialMetalnessMapFeature(new ComputeFloat(0f)),
            SpecularModel = new MaterialSpecularMicrofacetModelFeature(),
            // с обеих сторон: отражение смотрит на сушу снизу, из-под воды, — изнанка земли должна загораживать то,
            // что за берегом (иначе трава и деревья видны в воде сквозь землю и рисуются зря; её 16.12)
            CullMode = CullMode.None,
        },
    });

    /// <summary>Показать слои из компонента Terrain.</summary>
    /// <remarks>tracks — следы вокруг камеры.</remarks>
    public void Show(ComponentReader c, Func<string, Texture?> find, Texture tracks)
    {
        foreach (var pass in Material.Passes)
        {
            pass.Parameters.Set(PgTerrainColorKeys.Soft, new Vector4(Soft(c, 1), Soft(c, 2), Soft(c, 3), Soft(c, 4)));
            pass.Parameters.Set(PgTerrainColorKeys.Soft2, new Vector4(Soft(c, 5), Soft(c, 6), Soft(c, 7), Soft(c, 8)));
            pass.Parameters.Set(PgTerrainColorKeys.TrackArea, new Vector4(PG.Core.Terrains.TrackMap.Area, PG.Core.Terrains.TrackMap.Cell, 0, 0));
            pass.Parameters.Set(PgTerrainColorKeys.Tracks, tracks);
        }
        for (int i = 0; i < TerrainData.Layers; i++)
        {
            var color = c.Color($"Layer{i + 1}", Usual[i]);
            var picture = find(c.Text($"Texture{i + 1}", ""));
            foreach (var pass in Material.Passes)
            {
                pass.Parameters.Set(Tints[i], new Vector4(color.X, color.Y, color.Z, 1 / Math.Max(.05f, c.Float($"Tiling{i + 1}", 4))));
                pass.Parameters.Set(Pictures[i], picture ?? device.GetSharedWhiteTexture());
            }
        }
    }

    // как в PG.Game/Components/Terrain.cs: слои 5–8 тоже с цветом, пока картинку не выбрали
    private static readonly Vector3[] Usual = [new(.44f, .6f, .31f), new(.54f, .42f, .28f), new(.54f, .54f, .57f), new(.93f, .95f, .97f),
                                               new(.76f, .7f, .5f), new(.29f, .42f, .23f), new(.42f, .36f, .29f), new(.25f, .29f, .35f)];

    private static float Soft(ComponentReader c, int layer) => Math.Clamp(c.Float($"Softness{layer}", 0), 0, 1);
}
