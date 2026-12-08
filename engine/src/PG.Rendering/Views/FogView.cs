using PG.Core;
using Stride.Rendering.Images;

namespace PG.Rendering.Views;

/// <summary>Туман, который густеет с расстоянием. Лучи в нём дают источники света с GodRays.</summary>
public sealed class FogView(PostProcessingEffects effects) : IWorldView
{
    private System.Numerics.Vector3 color, light = System.Numerics.Vector3.One;

    public string Component => "VolumetricFog";

    public void Show(ComponentReader? values)
    {
        effects.Fog.Enabled = values is not null;
        if (values is not { } c) return;
        color = c.Color("Color", new(.7f, .78f, .88f));
        effects.Fog.Density = Math.Max(0f, c.Float("Density", .02f));
        effects.Fog.FogStart = Math.Max(0f, c.Float("Start", 2f));
        effects.Fog.SkipBackground = !c.Bool("CoverSky", true);
        Paint();
    }

    /// <summary>Насколько светло вокруг: сам туман не светится, в тёмной комнате он тёмный.</summary>
    public void Light(System.Numerics.Vector3 around)
    {
        if (light == around) return;
        light = around;
        Paint();
    }

    private void Paint() => effects.Fog.Color = (color * light).ToColor();
}
