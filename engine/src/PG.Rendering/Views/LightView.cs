using PG.Core;
using Stride.Core.Mathematics;
using Stride.Engine;
using Stride.Rendering.Colors;
using Stride.Rendering.Lights;

namespace PG.Rendering.Views;

public sealed class LightView : IComponentView
{
    private const float SunPower = 2.4f, LampPower = 12f;

    public string Component => "Light";

    public void Show(Entity entity, ComponentReader c)
    {
        var color = new ColorRgbProvider(c.Color("Color", System.Numerics.Vector3.One).ToColor());
        var kind = c.Text("Type", "Directional");
        ILight light = kind switch
        {
            "Point" => new LightPoint { Color = color, Radius = 12f },
            "Spot" => new LightSpot { Color = color, Range = 20f, AngleInner = 25f, AngleOuter = 40f },
            _ => Sun(color),
        };
        entity.Add(new LightComponent
        {
            Type = light,
            Intensity = c.Float("Intensity", 1f) * (kind == "Directional" ? SunPower : LampPower),
        });
    }

    private static LightDirectional Sun(ColorRgbProvider color)
    {
        var sun = new LightDirectional { Color = color };
        sun.Shadow.Enabled = true;
        sun.Shadow.Size = LightShadowMapSize.XLarge;
        sun.Shadow.Filter = new LightShadowMapFilterTypePcf { FilterSize = LightShadowMapFilterTypePcfSize.Filter5x5 };
        return sun;
    }
}
