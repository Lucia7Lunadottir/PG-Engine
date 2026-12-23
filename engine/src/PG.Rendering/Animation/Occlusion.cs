using Stride.Core.Mathematics;
using Stride.Graphics;
using Stride.Rendering;
using Stride.Rendering.Compositing;
using Stride.Rendering.ComputeEffect;
using Stride.Rendering.Images;
using Buffer = Stride.Graphics.Buffer;

namespace PG.Rendering.Animation;

/// <summary>Поля шейдера PgDepth.</summary>
public static class PgDepthKeys
{
    public static readonly ValueParameterKey<Vector4> Sizes = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> Starts = ParameterKeys.NewValue<Vector4>();
    public static readonly ObjectParameterKey<Texture> Source = ParameterKeys.NewObject<Texture>();
    public static readonly ObjectParameterKey<Buffer> Depths = ParameterKeys.NewObject<Buffer>();
}

/// <summary>Наше поле в шейдере затенения Stride.</summary>
public static class AmbientOcclusionRawAOShaderKeys
{
    public static readonly ValueParameterKey<Vector4> PgMist = ParameterKeys.NewValue<Vector4>();
}

/// <summary>
/// Глубина прошлого кадра, ужатая в пирамиду: в каждой клетке — самая далёкая точка. Кто дальше неё, тот за стеной, и рисовать его незачем.
/// Появившийся из-за угла виден на кадр позже, поэтому работает только в идущей игре.
/// </summary>
public sealed class Occlusion
{
    public const int Width = 256, Height = 128, Levels = 8;
    private const int GroupSize = 8;

    private ComputeEffectShader? shader;
    private Buffer? depths;

    public bool Enabled { get; set; }

    /// <summary>Дальше этого, метров, всё скрыл туман (FogView.Veil): лес там не рисуется.</summary>
    public float Veil { get; set; } = float.MaxValue;

    /// <summary>Чужие взгляды — из отражений. Кто за стеной для камеры, тот в отражении может быть виден.</summary>
    public HashSet<RenderView> Strangers { get; } = [];

    /// <summary>Для профайлера: сколько раз глубина сохранилась и почему нет (её 16.12: «то 1 100 000 треугольников, то 300 000»).</summary>
    public int Kept { get; set; }

    public Dictionary<string, int> Skips { get; } = [];

    /// <summary>Глубина прошлого кадра есть.</summary>
    public bool Ready { get; private set; }

    /// <summary>
    /// Этот кадр — для другой камеры (в игре «Сцена» смотрит камерой редактора). Глубина игры к ней не подходит: судить по
    /// ней — значит прятать видимое и рисовать невидимое (её 16.12: в Play треугольников то 300 000, то 1 100 000). Такой кадр
    /// рисуется без отсечения за стенами и пирамиду игры не трогает: следующий кадр Game найдёт её своей.
    /// </summary>
    public bool Aside { get; set; }

    /// <summary>Откуда смотрела камера в прошлом кадре.</summary>
    public Matrix Past { get; private set; }

    public Buffer Depths(GraphicsDevice device) => depths ??= Buffer.New<float>(device, Start(Levels), BufferFlags.UnorderedAccess | BufferFlags.ShaderResource | BufferFlags.StructuredBuffer, GraphicsResourceUsage.Default);

    /// <summary>С какого места в списке начинается уровень пирамиды.</summary>
    private static int Start(int level)
    {
        int start = 0;
        for (int i = 0; i < level; i++) start += (Width >> i) * (Height >> i);
        return start;
    }

    /// <summary>Картинка готова: запомнить её глубину.</summary>
    /// <param name="past">Откуда смотрели; null — вид, который сейчас рисуется (у зеркала проекция своя, подрезанная).</param>
    public void Keep(RenderDrawContext context, Texture? depth, Matrix? past = null)
    {
        string? skipped = Aside ? "aside" : !Enabled ? "off" : depth is null ? "no depth" : depth.IsMultiSampled ? "msaa" : !depth.IsShaderResource ? "not readable" : null;
        if (skipped is not null)
        {
            Skips[skipped] = Skips.GetValueOrDefault(skipped) + 1;
            if (Aside) return;
            Ready = false;
            return;
        }
        Ready = false;
        var picture = depth!;                   // проверено выше: есть, без сглаживания, читается
        var list = Depths(context.GraphicsDevice);
        using var _ = context.PushRenderTargetsAndRestore();        // пока глубину пишут, читать её нельзя
        context.CommandList.SetRenderTarget(null, null);
        shader ??= new ComputeEffectShader(context.RenderContext) { ShaderSourceName = "PgDepth", ThreadNumbers = new Int3(GroupSize, GroupSize, 1) };
        shader.Parameters.Set(PgDepthKeys.Source, picture);
        shader.Parameters.Set(PgDepthKeys.Depths, list);
        for (int level = 0; level < Levels; level++)
        {
            int width = Width >> level, height = Height >> level;
            shader.ThreadGroupCounts = new Int3((width + GroupSize - 1) / GroupSize, (height + GroupSize - 1) / GroupSize, 1);
            shader.Parameters.Set(PgDepthKeys.Sizes, new Vector4(width, height, picture.ViewWidth, picture.ViewHeight));
            shader.Parameters.Set(PgDepthKeys.Starts, new Vector4(Start(level), level == 0 ? -1 : Start(level - 1), 0, 0));
            using (GpuParts.Measure(context, GpuParts.Occlusion)) shader.Draw(context);
            context.CommandList.UnorderedAccessBarrier(list);
        }
        context.CommandList.ResourceBarrierTransition(list, BarrierLayout.ShaderResource);
        Past = past ?? context.RenderContext.RenderView.ViewProjection;
        Ready = true;
        Kept++;
    }
}

/// <summary>Постобработка Stride, которая по пути отдаёт глубину кадра.</summary>
public sealed class DepthKeepingEffects(PostProcessingEffects inner, Occlusion occlusion, ScreenCopy screen, GizmoLayer gizmos, Views.FogRays fog, TemporalAntialiasing temporal, MotionBlur motion, MotionVectors vectors, Views.SkyLayers sky) : IPostProcessingEffects
{
    private Texture[] smoothed = [];

    public PostProcessingEffects Inner => inner;

    /// <summary>Размытие в движении: силу ставит PostProcessingView.</summary>
    public MotionBlur Motion => motion;
    public Guid Id { get => inner.Id; set => inner.Id = value; }
    public bool Enabled { get => inner.Enabled; set => inner.Enabled = value; }
    public bool Initialized => inner.Initialized;
    public bool RequiresVelocityBuffer => inner.RequiresVelocityBuffer;
    public bool RequiresNormalBuffer => inner.RequiresNormalBuffer;
    public bool RequiresSpecularRoughnessBuffer => inner.RequiresSpecularRoughnessBuffer;

    public void Initialize(RenderContext context) => inner.Initialize(context);

    public string Name => inner.Name;

    public void Draw(RenderDrawContext context) => inner.Draw(context);

    public void Collect(RenderContext context)
    {
        motion.Remember(context.RenderView);           // до сдвига TAA: размытию нужна настоящая камера
        vectors.Collect(context, motion.Enabled && !motion.Aside && motion.Strangers?.Contains(context.RenderView) != true);
        temporal.Jitter(context.RenderView);
        inner.Collect(context);
        gizmos.Collect(context);
        fog.Collect(context);
    }

    public void Draw(RenderDrawContext context, RenderOutputValidator output, Span<Texture> inputs, Texture depth, Texture target)
    {
        occlusion.Keep(context, depth);
        screen.Keep(context, depth);
        sky.Draw(context, inputs[0], depth);                // звёзды — до лучей тумана: туман перед ними
        fog.Draw(context, inputs[0], depth);
        if (Shade(inner.AmbientOcclusion) is { } shade)
            shade.Parameters.Set(AmbientOcclusionRawAOShaderKeys.PgMist, Mist);
        inner.Draw(context, output, Smooth(context, inputs, depth), depth, target);
        gizmos.Draw(context, target);
    }

    /// <summary>
    /// Кадр со сглаживанием TAA и размытием в движении (до свечения и цвета: так яркие края не дрожат). Без них — тот же кадр.
    /// </summary>
    private Span<Texture> Smooth(RenderDrawContext context, Span<Texture> inputs, Texture depth)
    {
        var smooth = temporal.Resolve(context, inputs[0], depth);
        var speeds = motion.Enabled ? vectors.Draw(context, depth) : null;
        var color = motion.Apply(context, smooth, depth, speeds);
        if (color == inputs[0])
            return inputs;
        if (smoothed.Length != inputs.Length)
            smoothed = new Texture[inputs.Length];
        inputs.CopyTo(smoothed);
        smoothed[0] = color;
        return smoothed;
    }

    /// <summary>Туман для затенения: густота и откуда начинается (FogView).</summary>
    public Vector4 Mist { get; set; }

    [System.Runtime.CompilerServices.UnsafeAccessor(System.Runtime.CompilerServices.UnsafeAccessorKind.Field, Name = "aoRawImageEffect")]
    private static extern ref ImageEffectShader? Shade(AmbientOcclusion effect);

    public void Dispose() => inner.Dispose();
}
