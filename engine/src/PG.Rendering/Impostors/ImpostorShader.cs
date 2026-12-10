namespace PG.Rendering.Impostors;

/// <summary>
/// Шейдер impostor — обычный шейдер кодом (docs/SHADERS.md), только встроенный. Квадрат уже повёрнут к камере
/// (TransformationSkinning, Impostor), а в InstanceData — куда смотрит камера в осях модели. Отсюда — три ближайших
/// кадра атласа (октаэдр, как PG.Core.Impostors.Octahedron) и смесь их цвета, прозрачности и нормали. Свет — как у всех.
/// </summary>
public static class ImpostorShader
{
    public const string Code = """
        Properties
        {
            Texture Colors;
            Texture Normals;
            Float Frames = 12;
            Float Inset = 0.004;
        }

        Options
        {
            Style = Lit;
            Blend = Cutout;
            Cutoff = 0.5;
            TwoSided = true;
            Roughness = 1;
        }

        Surface
        {
            float3 d = normalize(InstanceData.xyz + float3(0, 0.00001, 0));
            float2 o = d.xz / (abs(d.x) + abs(d.y) + abs(d.z));
            if (d.y < 0)
            {
                o = (1 - abs(o.yx)) * float2(o.x >= 0 ? 1 : -1, o.y >= 0 ? 1 : -1);
            }
            float last = Frames - 1;
            float2 g = (o * 0.5 + 0.5) * last;
            float2 cell = min(floor(g), last - 1);
            float2 t = g - cell;
            float2 f0 = cell;
            float2 f1 = cell + float2(1, 0);
            float2 f2 = cell + float2(0, 1);
            float3 w = float3(1 - t.x - t.y, t.x, t.y);
            if (t.x + t.y > 1)
            {
                f0 = cell + float2(1, 1);
                f1 = cell + float2(0, 1);
                f2 = cell + float2(1, 0);
                w = float3(t.x + t.y - 1, 1 - t.x, 1 - t.y);
            }
            float2 inside = UV * (1 - 2 * Inset) + Inset;
            float4 c = Colors.Sample((f0 + inside) / Frames) * w.x + Colors.Sample((f1 + inside) / Frames) * w.y + Colors.Sample((f2 + inside) / Frames) * w.z;
            float4 n = Normals.Sample((f0 + inside) / Frames) * w.x + Normals.Sample((f1 + inside) / Frames) * w.y + Normals.Sample((f2 + inside) / Frames) * w.z;
            Color = c.rgb;
            Alpha = c.a;
            Normal = normalize(n.xyz * 2 - 1);
        }
        """;
}
