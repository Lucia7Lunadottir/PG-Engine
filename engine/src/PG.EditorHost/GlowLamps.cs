using PG.Rendering;
using Stride.Core.Mathematics;
using Stride.Engine;
using Stride.Rendering.Colors;
using Stride.Rendering.Lights;

namespace PG.EditorHost;

/// <summary>Светящийся предмет: где он сейчас, сколько света даёт (как лампа) и докуда достаёт.</summary>
public readonly record struct GlowSource(System.Numerics.Vector3 Place, System.Numerics.Vector3 Color, float Range);

/// <summary>
/// Настоящие лампы внутри светящихся предметов. Прямой свет они считают точно, для каждой точки экрана и с тенями;
/// Plasma остаётся только отражённый свет, поэтому пятен нет.
/// </summary>
/// <remarks>shadows — дают ли они тени: это дороже.</remarks>
public sealed class GlowLamps(Scene scene, bool shadows = true)
{
    /// <summary>Столько предметов светит точно; остальные, послабее, — через кубики Plasma.</summary>
    public const int Most = 4;

    private readonly List<(Entity Entity, LightComponent Light, LightPoint Point)> lamps = [];

    public void Show(IReadOnlyList<GlowSource> emitters)
    {
        while (lamps.Count < emitters.Count) lamps.Add(Make());
        for (int i = 0; i < lamps.Count; i++)
        {
            var (entity, light, point) = lamps[i];
            light.Enabled = i < emitters.Count;
            if (!light.Enabled) continue;
            var e = emitters[i];
            entity.Transform.Position = e.Place.ToStride();
            float power = Math.Max(e.Color.X, Math.Max(e.Color.Y, e.Color.Z));
            // цвет лампы Stride ждёт обычный, а наш — линейный
            ((ColorRgbProvider)point.Color).Value = (new Color3(e.Color.X, e.Color.Y, e.Color.Z) * (1 / Math.Max(power, 1e-6f))).ToSRgb();
            (point.Radius, light.Intensity) = (e.Range, power * MathF.PI);        // Stride делит свет лампы на π
        }
    }

    private (Entity, LightComponent, LightPoint) Make()
    {
        var point = new LightPoint { Color = new ColorRgbProvider(new Color3(1, 1, 1)) };
        point.Shadow.Enabled = shadows;
        point.Shadow.Type = LightPointShadowMapType.DualParaboloid;
        point.Shadow.Size = LightShadowMapSize.Medium;
        point.Shadow.BiasParameters.DepthBias = .06f;
        point.Shadow.BiasParameters.NormalOffsetScale = 30f;
        var light = new LightComponent { Type = point };
        var entity = new Entity("Glow") { light };
        entity.Scene = scene;
        return (entity, light, point);
    }
}
