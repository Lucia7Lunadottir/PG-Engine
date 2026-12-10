using PG.Core;
using Stride.Core.Mathematics;
using Stride.Rendering;

namespace PG.Rendering.Fur;

/// <summary>
/// Поле шейдера TransformationSkinning: насколько раздуть оболочку (x — высота 0…1, y — длина меха, z — провисание).
/// Класс зовётся по шейдеру — так Stride находит параметр (TransformationSkinning.PgFurShell); с другим именем он молча не доходил.
/// </summary>
public static class TransformationSkinningKeys
{
    public static readonly ValueParameterKey<Vector4> PgFurShell = ParameterKeys.NewValue<Vector4>();
}

/// <summary>
/// Оболочки меха материала. Вершины двигает TransformationSkinning (по нормали после костей и места копии — мех растёт
/// правильно у бегущей пони), волоски вырезает встроенный шейдер кодом ниже: клетки развёртки, у каждой своя высота.
/// </summary>
public static class FurShells
{
    private const string Code = """
        Properties
        {
            Texture Main;
            Texture Mask;
            Color Tint = #ffffff;
            Float Shell = 0.5;
            Float Density = 400;
            Float Thickness = 0.8;
            Float Shade = 0.5;
            Float Tiling = 1;
        }

        Options
        {
            Style = Lit;
            Blend = Cutout;
            Cutoff = 0.5;
        }

        Surface
        {
            float2 cell = UV * Tiling * Density;
            float2 id = floor(cell);
            float tall = frac(sin(dot(id, float2(127.1, 311.7))) * 43758.5453) * 0.8 + 0.2;    // у волоска своя высота
            float2 spot = float2(frac(tall * 17.13), frac(tall * 31.71)) * 0.5 - 0.25;         // и своё место в клетке: не сеткой
            float2 f = frac(cell) - 0.5 - spot;
            float wide = Thickness * (1 - Shell / tall);                                       // к кончику тоньше
            float grow = Mask.Sample(UV).r;                                                    // маска: где и насколько длинный мех
            Alpha = step(Shell, tall * grow) * step(length(f) * 2, wide);
            Color = Main.Sample(UV * Tiling).rgb * Tint * lerp(1 - Shade, 1, Shell);           // у корня темнее
            Roughness = 0.8;
        }
        """;

    private static readonly Lazy<ShaderGraph> Graph = new(() => ShaderCode.Read(Code, [])!);

    /// <summary>Материалы оболочек, от корня к кончикам. Пусто — меха нет.</summary>
    public static Material[] Of(MaterialLook look, Materials materials)
    {
        var fur = look.Fur;
        if (!fur.On) return [];
        var result = new Material[fur.Shells];
        for (int k = 0; k < fur.Shells; k++)
        {
            float height = (k + 1f) / fur.Shells;
            var shell = materials.Create(Look(look, height));
            foreach (var pass in shell.Passes) pass.Parameters.Set(TransformationSkinningKeys.PgFurShell, new Vector4(height, fur.Length, fur.Gravity, 0));
            result[k] = shell;
        }
        return result;
    }

    private static MaterialLook Look(MaterialLook look, float height)
    {
        var graph = Graph.Value;
        var tint = look.Color.ToLinear();
        var values = graph.Values.Select(v => v.Name switch
        {
            "Tint" => new Vector4(tint.R, tint.G, tint.B, 1),
            "Shell" => new Vector4(height),
            "Density" => new Vector4(look.Fur.Density),
            "Thickness" => new Vector4(look.Fur.Thickness),
            "Shade" => new Vector4(look.Fur.Shade),
            "Tiling" => new Vector4(look.Tiling),
            _ => new Vector4(v.Value.X),
        }).ToArray();
        return new MaterialLook { Graph = new GraphLook(graph, values, [look.Texture, look.Fur.Mask]), Style = look.Style is "Unlit" ? "Unlit" : "Lit", Blend = "Cutout", Cutoff = .5f, Roughness = .8f, FurShell = height };
    }
}
