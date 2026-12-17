using PG.Core;
using Stride.Core.Mathematics;

namespace PG.Rendering.Views;

/// <summary>
/// Туман, который густеет с расстоянием. Считается в шейдере каждой точки (MaterialSurfacePixelStageCompositor), поэтому частицы
/// и прозрачное тонут в нём правильно. Небо при CoverSky становится цветом тумана. Лучи — свет источников в самом тумане, с их тенями.
/// </summary>
public sealed class FogView(ProbeLight probes) : IWorldView
{
    private System.Numerics.Vector3 color, light = System.Numerics.Vector3.One;
    private float density, start, scattering, anisotropy, reach, ambient = 1;
    private int painted = -1;
    private bool covered;
    private (System.Numerics.Vector3 Color, float Density)? under;

    /// <summary>
    /// Камера под водой (WaterView.Under): туман — толща воды её цвета, небо закрыто, свет сверху — лучами. null — снова обычный
    /// туман сцены (VolumetricFog или никакого).
    /// </summary>
    public void Underwater((System.Numerics.Vector3 Color, float Density)? water, float level = 0, Vector2 middle = default, Vector2 half = default)
    {
        probes.ShowUnderwater(water is null ? null : level, middle, half);
        if (water == under) return;
        under = water;
        Paint(covered);
    }

    public string Component => "VolumetricFog";

    /// <summary>Чем закрыть небо; null — небо видно как есть. Цвет sRGB, как у неба.</summary>
    public Vector3? Sky { get; private set; }

    /// <summary>В тумане видны лучи света: тогда работает проход FogRays.</summary>
    public bool HasRays => (under is not null || density > 0 && scattering > 0) && Quality.Now.FogSteps > 0;

    /// <summary>Дальше этого, метров, за туманом ничего не видно (осталась тысячная доля). Небо не закрыто — силуэты на нём видны всегда.</summary>
    public float Veil => under is not null ? float.MaxValue : density > 0 && Sky is not null ? start + 7 / density : float.MaxValue;

    /// <summary>Для затенения (AmbientOcclusion): густота и откуда начинается.</summary>
    public Vector4 Mist => under is { } w ? new(w.Density, 0, 0, 0) : new(density, start, 0, 0);

    /// <summary>Туман или его небо поменялись.</summary>
    public event Action? Changed;

    public void Show(ComponentReader? values)
    {
        (density, scattering) = (0, 0);
        bool cover = false;
        if (values is { } c)
        {
            var srgb = c.Color("Color", new(.7f, .78f, .88f));
            var linear = new Color3(srgb.X, srgb.Y, srgb.Z).ToLinear();
            color = new(linear.R, linear.G, linear.B);
            density = Math.Max(0f, c.Float("Density", .02f));
            start = Math.Max(0f, c.Float("Start", 2f));
            cover = c.Bool("CoverSky", true) && density > 0;
            // свет в тумане, как Volumetric Fog: лучи — это туман, освещённый светом с тенями
            scattering = c.Bool("LightRays", true) ? Math.Max(0f, c.Float("RaysStrength", 1f)) : 0;
            anisotropy = Math.Clamp(c.Float("Anisotropy", .6f), -.95f, .95f);
            reach = Math.Max(1f, c.Float("RaysDistance", 60f));
            ambient = Math.Clamp(c.Float("Ambient", .35f), 0, 1);
        }
        Paint(cover);
    }

    /// <summary>Насколько светло вокруг: сам туман не светится, в тёмной комнате он тёмный.</summary>
    public void Light(System.Numerics.Vector3 around)
    {
        if (light == around && painted == Quality.Now.FogSteps) return;     // качество лучей могли поменять в «Настройках»
        light = around;
        Paint(Sky is not null);
    }

    private void Paint(bool cover)
    {
        covered = cover;
        if (under is { } w)
        {
            var deep = new Color3(w.Color.X, w.Color.Y, w.Color.Z).ToLinear();
            var tint = new System.Numerics.Vector3(deep.R, deep.G, deep.B);
            var glow = tint * light;
            painted = Quality.Now.FogSteps;
            int raySteps = painted;
            probes.ShowFog(glow, w.Density, 0, new Vector4(raySteps > 0 ? 1.5f : 0, .7f, 30, raySteps), tint / Math.Max(.001f, Math.Max(tint.X, Math.Max(tint.Y, tint.Z))));
            // небо не закрываем: оно над водой, его и так закрывает поверхность снизу (окно Снелла видит его сквозь воду)
            if (Sky is null) return;
            Sky = null;
            Changed?.Invoke();
            return;
        }
        var lit = color * light * (HasRays ? ambient : 1);      // с лучами туман светится и сам по себе слабее: его место занимает свет источников
        painted = Quality.Now.FogSteps;
        int steps = scattering > 0 ? painted : 0;
        probes.ShowFog(lit, density, start, new Vector4(steps > 0 ? scattering : 0, anisotropy, reach, steps), color / Math.Max(.001f, Math.Max(color.X, Math.Max(color.Y, color.Z))));     // оттенок тумана, яркость — от RaysStrength
        var sky = cover ? new Color3(lit.X, lit.Y, lit.Z).ToSRgb() : (Color3?)null;
        var next = sky is { } s ? new Vector3(Step(s.R), Step(s.G), Step(s.B)) : (Vector3?)null;
        if (next == Sky) return;
        Sky = next;
        Changed?.Invoke();
    }

    /// <summary>Цвет неба — до одной ступени экрана: грубее — у горизонта видна граница между туманом и небом.</summary>
    private static float Step(float channel) => MathF.Round(channel * 255) / 255;
}
