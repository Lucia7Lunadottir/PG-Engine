using PG.Core.Sky;
using Stride.Core.Mathematics;
using Stride.Engine;
using Stride.Graphics;
using Stride.Rendering;
using Stride.Rendering.Compositing;
using Stride.Rendering.Images;
using Stride.Rendering.Lights;

namespace PG.Rendering.Views;

/// <summary>Поля шейдера PgAtmosphere.</summary>
public static class PgAtmosphereKeys
{
    public static readonly ValueParameterKey<Vector4> PgSun = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> PgGround = ParameterKeys.NewValue<Vector4>();
}

/// <summary>
/// Небо Sky с Type = Atmosphere: кубическая картинка неба по рассеянию света (PG.Core/Sky/Atmosphere.cs), солнце — самый
/// сильный Directional Light сцены. Стоит в начале кадра. Перерисовывает куб, только когда солнце сдвинулось, и по одной
/// грани за кадр: при смене дня и ночи кадр не платит за всё небо сразу. Фон, отражения и рассеянный свет берут этот куб.
/// </summary>
public sealed class AtmosphereSky : SceneRendererBase
{
    private const int FaceSize = 256;
    private const float Noticed = .99995f;          // косинус ~0,6°: солнце сдвинулось меньше — небо то же

    private static readonly System.Numerics.Vector3 Morning = System.Numerics.Vector3.Normalize(new(.4f, .5f, .3f));      // солнца в сцене нет

    private readonly Texture?[] faces = new Texture?[6];
    private Texture? cube;
    private ImageEffectShader? shader;
    private System.Numerics.Vector3 drawnSun;
    private float drawnHaze = -1;
    private System.Numerics.Vector3 drawnGround;
    private int pending;                            // сколько граней ещё перерисовать

    /// <summary>Есть ли в сцене такое небо: нет — ничего не делать.</summary>
    public bool Wanted { get; set; }

    /// <summary>Дымка 0…1 (поле Haze).</summary>
    public float Haze { get; set; } = .3f;

    /// <summary>Цвет земли ниже горизонта, линейный.</summary>
    public System.Numerics.Vector3 Ground { get; set; } = new(.15f, .15f, .15f);

    /// <summary>Где солнце сейчас (по нему нарисован куб).</summary>
    public System.Numerics.Vector3 Sun => drawnSun;

    /// <summary>Солнце сдвинулось или поменялись поля: свет от неба пора пересчитать.</summary>
    public event Action? Changed;

    /// <summary>Картинка неба для фона: создаётся при первом спросе, дальше одна и та же.</summary>
    public Texture Cube(GraphicsDevice device)
    {
        cube ??= Texture.NewCube(device, FaceSize, PixelFormat.R16G16B16A16_Float, TextureFlags.ShaderResource | TextureFlags.RenderTarget);
        return cube;
    }

    protected override void CollectCore(RenderContext context) { }

    protected override void DrawCore(RenderContext context, RenderDrawContext drawContext)
    {
        if (!Wanted || cube is null)
            return;
        var sun = FindSun(context);
        bool fresh = drawnHaze < 0;
        bool moved = System.Numerics.Vector3.Dot(sun, drawnSun) < Noticed;
        bool edited = Haze != drawnHaze || Ground != drawnGround;
        if (pending == 0 && (fresh || moved || edited))
        {
            (drawnSun, drawnHaze, drawnGround) = (sun, Haze, Ground);
            pending = 6;
            Changed?.Invoke();
        }
        if (pending == 0)
            return;
        int faceCount = fresh ? 6 : 1;          // в первый раз — всё сразу: показать нечего
        for (int i = 0; i < faceCount && pending > 0; i++)
        {
            Draw(drawContext, 6 - pending);
            pending--;
        }
    }

    private void Draw(RenderDrawContext context, int face)
    {
        faces[face] ??= cube!.ToTextureView(ViewType.Single, face, 0);
        shader ??= new ImageEffectShader("PgAtmosphere") { DepthStencilState = DepthStencilStates.None };
        shader.Parameters.Set(PgAtmosphereKeys.PgSun, new Vector4(drawnSun.X, drawnSun.Y, drawnSun.Z, Atmosphere.MieOf(drawnHaze)));
        shader.Parameters.Set(PgAtmosphereKeys.PgGround, new Vector4(drawnGround.X, drawnGround.Y, drawnGround.Z, face));
        using (context.PushRenderTargetsAndRestore())
        {
            shader.SetOutput(faces[face]!);
            using (GpuParts.Measure(context, GpuParts.Sky)) shader.Draw(context);
        }
    }

    /// <summary>Куда смотреть, чтобы увидеть солнце: против направления самого сильного Directional Light.</summary>
    private static System.Numerics.Vector3 FindSun(RenderContext context)
    {
        var lights = SceneInstance.GetCurrent(context)?.GetProcessor<LightProcessor>()?.Lights;
        RenderLight? strongest = null;
        if (lights is not null)
            foreach (var light in lights)
                if (light.Type is LightDirectional && (strongest is null || light.Intensity > strongest.Intensity))
                    strongest = light;
        if (strongest is null)
            return Morning;
        var way = -strongest.Direction;
        return System.Numerics.Vector3.Normalize(new System.Numerics.Vector3(way.X, way.Y, way.Z));
    }
}
