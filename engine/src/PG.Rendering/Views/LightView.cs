using PG.Core;
using Stride.Core.Mathematics;
using Stride.Engine;
using Stride.Extensions;
using Stride.Graphics;
using Stride.Graphics.GeometricPrimitives;
using Stride.Rendering;
using Stride.Rendering.Colors;
using Stride.Rendering.Lights;

namespace PG.Rendering.Views;

public sealed class LightView(GraphicsDevice device) : IComponentView
{
    public const float SunPower = 2.4f, LampPower = 12f;
    private const float SunRaysSize = 200f, SunRaysScale = .012f;
    private readonly Dictionary<float, MeshDraw> cubes = [];

    public string Component => "Light";

    public void Show(Entity entity, ComponentReader c)
    {
        var color = new ColorRgbProvider(c.Color("Color", System.Numerics.Vector3.One).ToColor());
        var kind = c.Text("Type", "Directional");
        bool shadows = c.Bool("CastShadows", true) && Quality.Now.Shadows != "Off";
        float range = Math.Max(.1f, c.Float("Range", 12f));
        ILight light = kind switch
        {
            "Point" => Point(color, range, shadows),
            "Spot" => Spot(color, range, c.Float("Angle", 45f), c.Float("Softness", .3f), shadows),
            _ => Sun(color, shadows),
        };
        entity.Add(new LightComponent
        {
            Type = light,
            Intensity = Math.Max(0f, c.Float("Intensity", 1f)) * (kind == "Directional" ? SunPower : LampPower),
        });
        // лучи рисуются по карте теней, без теней их не бывает
        if (c.Bool("GodRays", false) && shadows)
        {
            bool sun = kind == "Directional";       // солнце светит сквозь всю толщу воздуха: той же густоты ему слишком много
            AddRays(entity, sun ? SunRaysSize : range * 2, c.Float("RaysDensity", .05f) * (sun ? SunRaysScale : 1f));
        }
    }

    private static LightPoint Point(ColorRgbProvider color, float range, bool shadows)
    {
        var light = new LightPoint { Color = color, Radius = range };
        LampShadow(light.Shadow, shadows);
        return light;
    }

    /// <summary>
    /// Тени лампы. Прежние (две полусферы, без сглаживания) рисовали тень ступеньками; куб из шести сторон и размытый край — ровно.
    /// На «Низком» качестве — по-старому, но с размытым краем: так дешевле.
    /// </summary>
    public static void LampShadow(LightPointShadowMap shadow, bool on)
    {
        bool low = Quality.Now.Shadows == "Low";
        shadow.Enabled = on;
        shadow.Type = low ? LightPointShadowMapType.DualParaboloid : LightPointShadowMapType.CubeMap;
        shadow.Size = LightShadowMapSize.Medium;
        shadow.Filter = new LightShadowMapFilterTypePcf { FilterSize = low ? LightShadowMapFilterTypePcfSize.Filter3x3 : LightShadowMapFilterTypePcfSize.Filter5x5 };
        shadow.BiasParameters.DepthBias = .06f;           // иначе на освещённом полу рябь
        shadow.BiasParameters.NormalOffsetScale = 30f;
    }

    /// <summary>angle — полный угол конуса, softness — какая доля края размыта (0–1).</summary>
    private static LightSpot Spot(ColorRgbProvider color, float range, float angle, float softness, bool shadows)
    {
        angle = Math.Clamp(angle, 1f, 170f);
        var light = new LightSpot
        {
            Color = color, Range = range, AngleOuter = angle, AngleInner = angle * (1f - Math.Clamp(softness, .01f, 1f)),
        };
        light.Shadow.Enabled = shadows;
        light.Shadow.Size = LightShadowMapSize.Medium;
        light.Shadow.Filter = new LightShadowMapFilterTypePcf { FilterSize = LightShadowMapFilterTypePcfSize.Filter5x5 };
        return light;
    }

    private static LightDirectional Sun(ColorRgbProvider color, bool shadows)
    {
        var sun = new LightDirectional { Color = color };
        sun.Shadow.Enabled = shadows;
        sun.Shadow.BiasParameters.DepthBias = .003f;            // обычные .01 пропускали солнце в комнату у края крыши
        sun.Shadow.Size = Quality.Now.Shadows == "Low" ? LightShadowMapSize.Medium : LightShadowMapSize.Large;      // четверть карты теней: LampShadowLimit
        sun.Shadow.Filter = new LightShadowMapFilterTypePcf { FilterSize = LightShadowMapFilterTypePcfSize.Filter5x5 };
        return sun;
    }

    /// <summary>Видимые лучи света внутри куба вокруг источника.</summary>
    private void AddRays(Entity entity, float size, float density)
    {
        var rays = new LightShaftComponent { DensityFactor = Math.Max(0f, density), SampleCount = 48, SeparateBoundingVolumes = false };
        entity.Add(rays);
        var box = new BoundingBox(new Vector3(-size / 2), new Vector3(size / 2));
        if (!cubes.TryGetValue(size, out var cube)) cubes[size] = cube = GeometricPrimitive.Cube.New(device, size).ToMeshDraw();
        var mesh = new Mesh
        {
            Draw = cube,
            BoundingBox = box,
            BoundingSphere = BoundingSphere.FromBox(box),
        };
        entity.Add(new LightShaftBoundingVolumeComponent { Model = new Model { mesh }, LightShaft = rays });
    }
}
