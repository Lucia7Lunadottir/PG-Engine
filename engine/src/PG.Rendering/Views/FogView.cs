using PG.Core;
using Stride.Core.Mathematics;

namespace PG.Rendering.Views;

/// <summary>
/// Туман, который густеет с расстоянием. Считается в шейдере каждой точки (MaterialSurfacePixelStageCompositor), поэтому частицы
/// и прозрачное тонут в нём правильно. Небо при CoverSky становится цветом тумана. Лучи в нём дают источники света с GodRays.
/// </summary>
public sealed class FogView(ProbeLight probes) : IWorldView
{
    private System.Numerics.Vector3 color, light = System.Numerics.Vector3.One;
    private float density, start;

    public string Component => "VolumetricFog";

    /// <summary>Чем закрыть небо; null — небо видно как есть. Цвет sRGB, как у неба.</summary>
    public Vector3? Sky { get; private set; }

    /// <summary>Туман или его небо поменялись.</summary>
    public event Action? Changed;

    public void Show(ComponentReader? values)
    {
        density = 0;
        bool cover = false;
        if (values is { } c)
        {
            var srgb = c.Color("Color", new(.7f, .78f, .88f));
            var linear = new Color3(srgb.X, srgb.Y, srgb.Z).ToLinear();
            color = new(linear.R, linear.G, linear.B);
            density = Math.Max(0f, c.Float("Density", .02f));
            start = Math.Max(0f, c.Float("Start", 2f));
            cover = c.Bool("CoverSky", true) && density > 0;
        }
        Paint(cover);
    }

    /// <summary>Насколько светло вокруг: сам туман не светится, в тёмной комнате он тёмный.</summary>
    public void Light(System.Numerics.Vector3 around)
    {
        if (light == around) return;
        light = around;
        Paint(Sky is not null);
    }

    private void Paint(bool cover)
    {
        var lit = color * light;
        probes.ShowFog(lit, density, start);
        var sky = cover ? new Color3(lit.X, lit.Y, lit.Z).ToSRgb() : (Color3?)null;
        var next = sky is { } s ? new Vector3(MathF.Round(s.R, 2), MathF.Round(s.G, 2), MathF.Round(s.B, 2)) : (Vector3?)null;
        if (next == Sky) return;
        Sky = next;
        Changed?.Invoke();
    }
}
