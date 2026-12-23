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

public sealed class LightView : IComponentView
{
    public const float SunPower = 2.4f, LampPower = 12f;

    /// <summary>Экспозиция камеры для света в настоящих величинах (PostProcessing → Physical Exposure).</summary>
    public static float Ev100 { get; set; } = LightPhysics.DayEv100;

    /// <summary>Солнце 100 000 лк при EV100 15 — наше обычное солнце (Intensity 1). Лампы — по той же мерке.</summary>
    private static readonly float Calibration = SunPower / LightPhysics.Exposed(100000, "Lux", LightPhysics.DayEv100);

    /// <summary>Яркость для Stride: в наших единицах — как раньше, в настоящих — через экспозицию.</summary>
    public static float Power(ComponentReader c, string kind)
    {
        float value = Math.Max(0f, c.Float("Intensity", 1f));
        var units = c.Text("Units", "Engine");
        if (units == "Engine") return value * (kind == "Directional" ? SunPower : LampPower);
        // у солнца бывают только люксы; у лампы люксов нет — это канделы
        units = kind == "Directional" ? "Lux" : units == "Lux" ? "Candela" : units;
        return LightPhysics.Exposed(value, units, Ev100) * Calibration;
    }

    /// <summary>Цвет: обычный или фильтр поверх температуры.</summary>
    public static System.Numerics.Vector3 Tint(ComponentReader c)
    {
        var color = c.Color("Color", System.Numerics.Vector3.One);
        if (c.Text("Appearance", "Color") != "Temperature") return color;
        var linear = new Color3(color.X, color.Y, color.Z).ToLinear();                 // фильтр — цвет sRGB, температура — линейная
        var mixed = new System.Numerics.Vector3(linear.R, linear.G, linear.B) * LightPhysics.Temperature(c.Float("Temperature", 6570));
        var back = new Color3(mixed.X, mixed.Y, mixed.Z).ToSRgb();
        return new System.Numerics.Vector3(back.R, back.G, back.B);
    }

    public string Component => "Light";

    public void Show(Entity entity, ComponentReader c)
    {
        var color = new ColorRgbProvider(Tint(c).ToColor());
        var kind = c.Text("Type", "Directional");
        bool shadows = c.Bool("CastShadows", true) && Quality.Now.Shadows != "Off";
        float range = Math.Max(.1f, c.Float("Range", 12f));
        ILight light = kind switch
        {
            "Point" => Point(color, range, shadows),
            "Spot" => Spot(color, range, c.Float("Angle", 45f), c.Float("Softness", .3f), shadows),
            "Rect" => Rect(color, range, c.Float("Width", 1f), c.Float("Height", 1f), shadows),
            _ => Sun(color, shadows),
        };
        if (kind == "Directional") PG.Rendering.Shadows.ContactShadows.Length = shadows ? Math.Max(0f, c.Float("ContactShadows", 0f)) : 0f;
        entity.Add(new LightComponent
        {
            Type = light,
            Intensity = Power(c, kind),
        });
    }

    private static LightPoint Point(ColorRgbProvider color, float range, bool shadows)
    {
        var light = new LightPoint { Color = color, Radius = range };
        LampShadow(light.Shadow, shadows);
        return light;
    }

    /// <summary>Прямоугольная лампа (окно, экран): светит вперёд, блик повторяет её форму; тень — из середины, как у точечной.</summary>
    private static AreaLights.LightRect Rect(ColorRgbProvider color, float range, float width, float height, bool shadows)
    {
        var light = new AreaLights.LightRect { Color = color, Radius = range, Width = Math.Max(.01f, width), Height = Math.Max(.01f, height) };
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
            Color = color,
            Range = range,
            AngleOuter = angle,
            AngleInner = angle * (1f - Math.Clamp(softness, .01f, 1f)),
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
}
