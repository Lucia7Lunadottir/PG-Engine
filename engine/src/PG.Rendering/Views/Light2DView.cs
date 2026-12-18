using PG.Core;
using Stride.Core.Mathematics;
using Stride.Engine;
using Stride.Rendering.Colors;
using Stride.Rendering.Lights;

namespace PG.Rendering.Views;

/// <summary>
/// Компонент Light2D: обычная лампа движка, поставленная перед плоскостью 2D-игры (на Height к камере), — поэтому она
/// работает с картами нормалей спрайтов. Global — солнце, светящее прямо в экран; Point — лампа, чей свет кончается
/// ровно на Radius в плоскости; Spot — прожектор, наклонённый вперёд по оси X объекта. Теней у света 2D нет.
/// </summary>
public sealed class Light2DView : IComponentView
{
    public string Component => "Light2D";

    public void Show(Entity entity, ComponentReader values)
    {
        var color = new ColorRgbProvider(values.Color("Color", System.Numerics.Vector3.One).ToColor());
        string kind = values.Text("Type", "Point");
        float power = Math.Max(0, values.Float("Intensity", 1));
        float radius = Math.Max(.1f, values.Float("Radius", 4));
        float height = Math.Max(.05f, values.Float("Height", 1));
        var holder = new Entity("Light 2D");
        if (kind == "Global")
        {
            holder.Add(new LightComponent { Type = new LightDirectional { Color = color }, Intensity = power * LightView.SunPower });
        }
        else
        {
            holder.Transform.Position = new Vector3(0, 0, height);
            float reach = MathF.Sqrt(radius * radius + height * height);       // до края круга в плоскости — по косой
            ILight light = kind == "Spot" ? Spot(color, radius, height, values.Float("Angle", 60), holder) : new Lights2D.FlatLightPoint { Color = color, Radius = reach };
            if (light is LightPoint point) point.Shadow.Enabled = false;
            // свет лампы гаснет с квадратом расстояния: на половине Radius должно быть так же светло, как в метре от обычной лампы
            float spread = Math.Max(1, radius * radius / 4);
            holder.Add(new LightComponent { Type = light, Intensity = power * LightView.LampPower * spread });
        }
        entity.AddChild(holder);
    }

    /// <summary>Фонарик: смотрит вперёд по X и вниз на плоскость так, что середина пятна — на половине радиуса.</summary>
    private static Lights2D.FlatLightSpot Spot(ColorRgbProvider color, float radius, float height, float angle, Entity holder)
    {
        var toward = Vector3.Normalize(new Vector3(radius / 2, 0, -height));
        holder.Transform.Rotation = Quaternion.BetweenDirections(-Vector3.UnitZ, toward);
        angle = Math.Clamp(angle, 1f, 170f);
        var spot = new Lights2D.FlatLightSpot { Color = color, Range = MathF.Sqrt(radius * radius + height * height), AngleOuter = angle, AngleInner = angle * .7f };
        spot.Shadow.Enabled = false;
        return spot;
    }
}
