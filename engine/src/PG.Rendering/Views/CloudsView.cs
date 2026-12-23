using PG.Core;

namespace PG.Rendering.Views;

/// <summary>Компонент Clouds: один слой объёмных облаков на сцену (первый включённый). Нет компонента — облаков нет.</summary>
public sealed class CloudsView(SkyClouds clouds) : IWorldView
{
    public string Component => "Clouds";

    public void Show(ComponentReader? values)
    {
        if (values is not { } c)
        {
            clouds.Coverage = 0;
            return;
        }
        float bottom = c.Float("Bottom", 1500f);
        float top = c.Float("Top", 4000f);
        clouds.Coverage = Math.Clamp(c.Float("Coverage", .3f), 0f, 1f);
        clouds.Bottom = Math.Min(bottom, top);
        clouds.Top = Math.Max(Math.Max(bottom, top), Math.Min(bottom, top) + 1f);      // слой хотя бы в метр
        clouds.Density = Math.Max(0f, c.Float("Density", 1f));
        clouds.Size = Math.Clamp(c.Float("Size", 1f), .02f, 10f);
        clouds.Wind = Math.Max(0f, c.Float("Wind", 10f));
        clouds.WindDirection = c.Float("WindDirection", 0f);
    }
}
