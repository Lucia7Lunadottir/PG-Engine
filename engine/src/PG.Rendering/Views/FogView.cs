using PG.Core;
using Stride.Rendering.Images;

namespace PG.Rendering.Views;

/// <summary>Туман, который густеет с расстоянием. Лучи в нём дают источники света с GodRays.</summary>
public sealed class FogView(PostProcessingEffects effects) : IWorldView
{
    public string Component => "VolumetricFog";

    public void Show(ComponentReader? values)
    {
        effects.Fog.Enabled = values is not null;
        if (values is not { } c) return;
        effects.Fog.Color = c.Color("Color", new(.7f, .78f, .88f)).ToColor();
        effects.Fog.Density = Math.Max(0f, c.Float("Density", .02f));
        effects.Fog.FogStart = Math.Max(0f, c.Float("Start", 2f));
        effects.Fog.SkipBackground = !c.Bool("CoverSky", true);
    }
}
