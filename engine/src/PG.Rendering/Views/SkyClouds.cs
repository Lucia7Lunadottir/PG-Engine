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
    public static readonly ValueParameterKey<Vector4> PgPastEye = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> PgLayer = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> PgWind = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> PgSize = ParameterKeys.NewValue<Vector4>();
    public static readonly ObjectParameterKey<Texture> PgNoise = ParameterKeys.NewObject<Texture>();
    public static readonly ObjectParameterKey<Texture> PgSkyCube = ParameterKeys.NewObject<Texture>();
}

/// <summary>
/// Объёмные облака (компонент Clouds, CloudsView): слой между высотами Bottom и Top мира, с любым небом. Считаются в четверть
/// экрана (половина ширины и высоты) и копятся из прошлых кадров; луч идёт до первого предмета на экране, поэтому облака
/// внизу закрывают горы и закрываются ими. Итог кладёт на кадр SkyLayers. Солнце — самый сильный Directional Light;
/// у неба Atmosphere его свет у облаков рыжеет на закате. Шум формы (PG.Core/Sky/CloudNoise.cs) считается один раз в
/// своём потоке; пока не готов — облаков нет.
/// </summary>
public sealed class SkyClouds
{
    private const int NoiseSize = 64;
    private const float SunStrength = 30f;          // свет солнца у облаков: освещённый бок ярче неба в 2–3 раза

    private readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
    private Task<byte[]>? noiseWork;
    private Texture? noise;
    private Texture? noSky;          // куб в одну точку на месте неба, когда своего куба нет
    private readonly Dictionary<RenderView, History> histories = [];      // у каждого вида (сцена, игра) свой прошлый итог
    private int frame;
    private ImageEffectShader? shader;
    private (System.Numerics.Vector3 Way, float Haze, float Height) litFor;
    private System.Numerics.Vector3 airLight;

    /// <summary>Прошлый итог одного вида и его камера.</summary>
    private sealed class History
    {
        public Texture? Before;
        public Texture? After;
        public bool Known;
        public Matrix Past;
        public Vector3 PastEye;
    }

    /// <summary>Сколько неба закрыто, 0…1: 0 — облаков нет.</summary>
    public float Coverage { get; set; }

    /// <summary>Слой облаков: нижний и верхний край, метров по высоте мира.</summary>
    public float Bottom { get; set; } = 1500f;

    public float Top { get; set; } = 4000f;

    /// <summary>Густота (1 — обычная) и размер узора (1 — около 14 км).</summary>
    public float Density { get; set; } = 1f;

    public float Size { get; set; } = 1f;

    /// <summary>Ветер, метров в секунду, и куда он дует (градусов вокруг вертикали).</summary>
    public float Wind { get; set; } = 10f;

    public float WindDirection { get; set; }

    /// <summary>Дымка неба Atmosphere (свет солнца у облаков идёт сквозь его воздух); null — другое небо, свет — цвет самой лампы.</summary>
    public float? Haze { get; set; }

    /// <summary>
    /// Туман, закрывающий небо (VolumetricFog → CoverSky): x — густота, y — откуда начинается (метры). Облака тонут в нём
    /// по своему расстоянию: низкие видны сквозь туман, высокие пропадают, как и небо. Ноль — туман небо не закрывает.
    /// </summary>
    public System.Numerics.Vector2 Mist { get; set; }

    /// <summary>Свет неба сверху: им освещены теневые бока. Ставит SkyView.</summary>
    public System.Numerics.Vector3 Ambient { get; set; } = new(.3f, .4f, .6f);

    /// <summary>Куб самого неба и его яркость на экране: в нём тонут дальние облака. null — тонут в свете неба (Ambient).</summary>
    public Texture? SkyCube { get; set; }

    public float SkyBrightness { get; set; } = 1f;

    public bool Wanted => Coverage > 0 && Density > 0;

    /// <summary>Солнце облаков: куда смотреть и сколько света. Нет солнца — светит только небо.</summary>
    private (System.Numerics.Vector3 Way, System.Numerics.Vector3 Light) Sun(RenderContext context)
    {
        var light = SceneSun.Strongest(context);
        if (SceneSun.Way(light) is not { } way)
            return (System.Numerics.Vector3.UnitY, System.Numerics.Vector3.Zero);
        if (Haze is not { } haze)
            return (way, new System.Numerics.Vector3(light!.Color.R, light.Color.G, light.Color.B) * (SunStrength / LightView.SunPower));
        float middle = (Bottom + Top) / 2;
        if (litFor != (way, haze, middle))
        {
            litFor = (way, haze, middle);
            airLight = Atmosphere.SunThrough(way, haze, Math.Max(middle, 0f)) * SunStrength;       // считается только когда солнце сдвинулось
        }
        return (way, airLight);
    }

    /// <summary>Облака этого кадра (rgb — свет, a — сколько неба видно сквозь них); null — нет или шум ещё считается.</summary>
    public Texture? Draw(RenderDrawContext context, Texture color, Texture depth)
    {
        var view = context.RenderContext.RenderView;
        if (!histories.TryGetValue(view, out var history))
            histories[view] = history = new History();
        if (!Wanted || Noise(context.GraphicsDevice) is not { } shape)
        {
            history.Known = false;
            return null;
        }
        Prepare(context.GraphicsDevice, color, history);
        var turn = view.View;
        turn.TranslationVector = Vector3.Zero;
        var now = turn * view.Projection;
        var eye = Matrix.Invert(view.View).TranslationVector;
        var (sunWay, sunLight) = Sun(context.RenderContext);
        float windTurn = MathUtil.DegreesToRadians(WindDirection);
        shader ??= new ImageEffectShader("PgClouds") { DepthStencilState = DepthStencilStates.None };
        var values = shader.Parameters;
        values.Set(PgCloudsKeys.PgUnview, Matrix.Invert(now));
        values.Set(PgCloudsKeys.PgPast, history.Known ? history.Past : now);
        values.Set(PgCloudsKeys.PgEye, new Vector4(eye, (float)clock.Elapsed.TotalSeconds));
        values.Set(PgCloudsKeys.PgPastEye, new Vector4(history.Known ? history.PastEye : eye, 0));
        values.Set(PgCloudsKeys.PgCloud, new Vector4(Coverage, Density, frame++ % 1024, history.Known ? 1 : 0));
        values.Set(PgCloudsKeys.PgLayer, new Vector4(Bottom, Top, Size, 0));
        values.Set(PgCloudsKeys.PgWind, new Vector4(MathF.Cos(windTurn) * Wind, MathF.Sin(windTurn) * Wind, 0, 0));
        values.Set(PgCloudsKeys.PgSize, new Vector4(depth.ViewWidth, depth.ViewHeight, 0, 0));
        values.Set(PgCloudsKeys.PgSunWay, new Vector4(sunWay.X, sunWay.Y, sunWay.Z, 0));
        values.Set(PgCloudsKeys.PgSunLight, new Vector4(sunLight.X, sunLight.Y, sunLight.Z, 0));
        values.Set(PgCloudsKeys.PgAmbient, new Vector4(Ambient.X, Ambient.Y, Ambient.Z, 0));
        values.Set(PgCloudsKeys.PgHorizon, new Vector4(SkyBrightness, SkyCube is null ? 0 : 1, Mist.X, Mist.Y));
        values.Set(PgCloudsKeys.PgSkyCube, SkyCube ?? (noSky ??= Texture.NewCube(context.GraphicsDevice, 1, PixelFormat.R8G8B8A8_UNorm)));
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
        history.PastEye = eye;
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
