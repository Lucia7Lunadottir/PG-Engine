using PG.Core.Sky;
using Stride.Core.Mathematics;
using Stride.Graphics;
using Stride.Rendering;
using Stride.Rendering.Images;

namespace PG.Rendering.Views;

/// <summary>Поля шейдера PgClouds.</summary>
public static class PgCloudsKeys
{
    public static readonly ValueParameterKey<Matrix> PgUnview = ParameterKeys.NewValue<Matrix>();
    public static readonly ValueParameterKey<Matrix> PgPast = ParameterKeys.NewValue<Matrix>();
    public static readonly ValueParameterKey<Vector4> PgEye = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> PgCloud = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> PgSunWay = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> PgSunLight = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> PgAmbient = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> PgHorizon = ParameterKeys.NewValue<Vector4>();
    public static readonly ObjectParameterKey<Texture> PgNoise = ParameterKeys.NewObject<Texture>();
    public static readonly ObjectParameterKey<Texture> PgSkyCube = ParameterKeys.NewObject<Texture>();
}

/// <summary>
/// Объёмные облака неба Atmosphere (поля Clouds и Wind у Sky). Считаются в четверть экрана (половина ширины и высоты)
/// и копятся из прошлых кадров, где неба не видно — не считаются вовсе. Итог кладёт поверх неба SkyLayers.
/// Шум формы (PG.Core/Sky/CloudNoise.cs) считается один раз в своём потоке; пока не готов — облаков нет.
/// </summary>
public sealed class SkyClouds
{
    private const int NoiseSize = 64;
    private const float CloudHeight = 2500f;        // середина слоя облаков (PgClouds: 1,5–4 км)
    private const float SunStrength = 30f;          // свет солнца у облаков: подобрано, чтобы освещённый бок был ярче неба в 2–3 раза

    private readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
    private Task<byte[]>? noiseWork;
    private Texture? noise;
    private readonly Dictionary<RenderView, History> histories = [];      // у каждого вида (сцена, игра) свой прошлый итог
    private int frame;
    private ImageEffectShader? shader;

    /// <summary>Прошлый итог одного вида и его камера.</summary>
    private sealed class History
    {
        public Texture? Before;
        public Texture? After;
        public bool Known;
        public Matrix Past;
    }

    /// <summary>Сколько неба закрыто облаками, 0…1 (поле Clouds): 0 — облаков нет.</summary>
    public float Coverage { get; set; }

    /// <summary>Ветер, метров в секунду (поле Wind).</summary>
    public float Wind { get; set; } = 10f;

    /// <summary>Куда смотреть, чтобы увидеть солнце.</summary>
    public System.Numerics.Vector3 Sun { get; set; } = System.Numerics.Vector3.UnitY;

    /// <summary>Свет солнца у облаков (ослабленный воздухом) и свет неба сверху — ставит SkyView, когда сдвинулось солнце.</summary>
    public System.Numerics.Vector3 SunLight { get; set; }

    public System.Numerics.Vector3 Ambient { get; set; }

    /// <summary>Само небо (куб AtmosphereSky) и его яркость на экране: в нём тонут дальние облака.</summary>
    public Texture? SkyCube { get; set; }

    public float SkyBrightness { get; set; } = 1f;

    public bool Wanted => Coverage > 0;

    /// <summary>Солнце и свет неба: из него же считаются облака.</summary>
    public void Light(System.Numerics.Vector3 sun, float haze, (System.Numerics.Vector3 Top, System.Numerics.Vector3 Horizon, System.Numerics.Vector3 Ground) bands)
    {
        Sun = sun;
        SunLight = Atmosphere.SunThrough(sun, haze, CloudHeight) * SunStrength;
        Ambient = bands.Top;
    }

    /// <summary>Облака этого кадра (rgb — свет, a — сколько неба видно сквозь них); null — нет или шум ещё считается.</summary>
    public Texture? Draw(RenderDrawContext context, Texture color, Texture depth)
    {
        var view = context.RenderContext.RenderView;
        if (!histories.TryGetValue(view, out var history))
            histories[view] = history = new History();
        if (!Wanted || SkyCube is not { } sky || Noise(context.GraphicsDevice) is not { } shape)
        {
            history.Known = false;
            return null;
        }
        Prepare(context.GraphicsDevice, color, history);
        var turn = view.View;
        turn.TranslationVector = Vector3.Zero;
        var now = turn * view.Projection;
        var eye = Matrix.Invert(view.View).TranslationVector;
        shader ??= new ImageEffectShader("PgClouds") { DepthStencilState = DepthStencilStates.None };
        var values = shader.Parameters;
        values.Set(PgCloudsKeys.PgUnview, Matrix.Invert(now));
        values.Set(PgCloudsKeys.PgPast, history.Known ? history.Past : now);
        values.Set(PgCloudsKeys.PgEye, new Vector4(eye, (float)clock.Elapsed.TotalSeconds));
        values.Set(PgCloudsKeys.PgCloud, new Vector4(Coverage, Wind, frame++ % 1024, history.Known ? 1 : 0));
        values.Set(PgCloudsKeys.PgSunWay, new Vector4(Sun.X, Sun.Y, Sun.Z, 0));
        values.Set(PgCloudsKeys.PgSunLight, new Vector4(SunLight.X, SunLight.Y, SunLight.Z, 0));
        values.Set(PgCloudsKeys.PgAmbient, new Vector4(Ambient.X, Ambient.Y, Ambient.Z, 0));
        values.Set(PgCloudsKeys.PgHorizon, new Vector4(SkyBrightness, 0, 0, 0));
        values.Set(PgCloudsKeys.PgSkyCube, sky);
        values.Set(PgCloudsKeys.PgNoise, shape);
        var commands = context.CommandList;
        using (context.PushRenderTargetsAndRestore())
        {
            commands.ResourceBarrierTransition(history.Before!, BarrierLayout.ShaderResource);
            commands.ResourceBarrierTransition(depth, BarrierLayout.ShaderResource);
            commands.ResourceBarrierTransition(history.After!, BarrierLayout.RenderTarget);
            shader.SetInput(0, history.Before!);
            shader.SetInput(1, depth);
            shader.SetOutput(history.After!);
            using (GpuParts.Measure(context, GpuParts.Clouds)) shader.Draw(context);
            commands.ResourceBarrierTransition(history.After!, BarrierLayout.ShaderResource);
        }
        (history.Before, history.After) = (history.After, history.Before);
        history.Past = now;
        history.Known = true;
        return history.Before;
    }

    /// <summary>Шум формы: в первый раз запускает подсчёт в своём потоке, готов — переносит на видеокарту.</summary>
    private Texture? Noise(GraphicsDevice device)
    {
        if (noise is not null)
            return noise;
        noiseWork ??= Task.Run(() => CloudNoise.Make(NoiseSize));
        if (!noiseWork.IsCompleted)
            return null;
        noise = Texture.New3D(device, NoiseSize, NoiseSize, NoiseSize, PixelFormat.R8G8B8A8_UNorm, noiseWork.Result, TextureFlags.ShaderResource);
        return noise;
    }

    private static void Prepare(GraphicsDevice device, Texture like, History history)
    {
        int width = Math.Max(1, (like.ViewWidth + 1) / 2);
        int height = Math.Max(1, (like.ViewHeight + 1) / 2);
        if (history.Before is { } kept && kept.Width == width && kept.Height == height)
            return;
        Freed.Swap(ref history.Before, New(device, width, height));
        Freed.Swap(ref history.After, New(device, width, height));
        history.Known = false;
    }

    private static Texture New(GraphicsDevice device, int width, int height) =>
        Texture.New2D(device, width, height, PixelFormat.R16G16B16A16_Float, TextureFlags.RenderTarget | TextureFlags.ShaderResource);
}
