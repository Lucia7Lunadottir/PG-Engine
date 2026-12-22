using PG.Core;
using Stride.Graphics;
using Stride.Rendering.Compositing;
using Stride.Rendering.Images;

namespace PG.Rendering.Views;

/// <summary>Обработка готовой картинки: свечение, яркость, виньетка, сглаживание.</summary>
public sealed class PostProcessingView : IWorldView
{
    private const float BaseExposure = -.6f;        // чтобы ноль в редакторе выглядел нормально
    private const float ContrastScale = .2f;
    private readonly ForwardRenderer renderer;
    private readonly PostProcessingEffects effects;
    private readonly ToneMap tone;
    private readonly Vignetting vignette = new() { Enabled = false };
    private readonly FilmGrain grain = new() { Enabled = false, Animate = true };
    private readonly MotionBlur motion;

    public PostProcessingView(ForwardRenderer renderer)
    {
        // сглаживание MSAA или TAA (TemporalAntialiasing.cs); FXAA (effects.Antialiasing) в Stride 4.4.3 под Vulkan даёт чёрный кадр
        this.renderer = renderer;
        var wrapper = (Animation.DepthKeepingEffects)renderer.PostEffects;
        effects = wrapper.Inner;
        motion = wrapper.Motion;
        effects.Antialiasing.Enabled = false;
        effects.Fog.Enabled = false;          // туман считают сами материалы: FogView
        tone = effects.ColorTransforms.Transforms.Get<ToneMap>() ?? new ToneMap();
        if (!effects.ColorTransforms.Transforms.Contains(tone)) effects.ColorTransforms.Transforms.Add(tone);
        effects.ColorTransforms.Transforms.Add(vignette);
        effects.ColorTransforms.Transforms.Add(grain);
    }

    public string Component => "PostProcessing";

    /// <summary>Поменялась экспозиция для света в настоящих величинах.</summary>
    public event Action? ExposureChanged;

    public void Show(ComponentReader? values)
    {
        renderer.MSAALevel = Quality.Now.Antialiasing switch { "Off" or "TAA" => MultisampleCount.None, "X2" => MultisampleCount.X2, "X8" => MultisampleCount.X8, _ => MultisampleCount.X4 };
        var c = values ?? new ComponentReader();        // пустой: все значения по умолчанию
        float ev = c.Float("PhysicalExposure", LightPhysics.DayEv100);
        if (ev != LightView.Ev100)
        {
            LightView.Ev100 = ev;
            ExposureChanged?.Invoke();                  // свет в люксах и люменах пересчитать
        }
        float bloom = c.Float("Bloom", .3f), shade = c.Float("Vignette", 0f), noise = c.Float("FilmGrain", 0f);
        effects.Bloom.Enabled = effects.BrightFilter.Enabled = bloom > 0f;
        effects.Bloom.Amount = bloom;
        effects.BrightFilter.Threshold = c.Float("BloomThreshold", 1f);
        tone.AutoExposure = c.Bool("AutoExposure", false);
        // У Stride яркость подстраивается под кадр и без AutoExposure (AutoKeyValue, TemporalAdaptation включены сами):
        // вышла камера на улицу и вернулась в тёмную комнату — секунды серой пересветки (её жалоба 10.12, «пересборка»)
        tone.AutoKeyValue = tone.TemporalAdaptation = tone.AutoExposure;
        tone.Exposure = c.Float("Exposure", 0f) + BaseExposure;
        tone.Contrast = c.Float("Contrast", 0f) * ContrastScale;
        tone.Brightness = c.Float("Brightness", 0f);
        vignette.Enabled = shade > 0f;
        vignette.Amount = shade;
        grain.Enabled = noise > 0f;
        grain.Amount = noise;
        motion.Strength = c.Float("MotionBlur", 0f);
        effects.AmbientOcclusion.Enabled = c.Bool("AmbientOcclusion", false);
        effects.DepthOfField.Enabled = c.Bool("DepthOfField", false);
        effects.DepthOfField.AutoFocus = true;
        effects.LightStreak.Enabled = effects.LensFlare.Enabled = c.Bool("LensFlare", false);
        var quality = Quality.Now.ReflectionsFor(c.Text("Reflections", "Off"));
        effects.LocalReflections.Enabled = quality != "Off";
        // Full — чётко, Half — вдвое меньше точек, Low — лучи и сборка вдвое меньше
        effects.LocalReflections.RayTracePassResolution = quality == "Full" ? LocalReflections.ResolutionMode.Full : LocalReflections.ResolutionMode.Half;
        effects.LocalReflections.ResolvePassResolution = quality == "Low" ? LocalReflections.ResolutionMode.Half : LocalReflections.ResolutionMode.Full;
        effects.Outline.Enabled = false;
    }
}
