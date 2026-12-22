using Stride.Core.Mathematics;
using Stride.Graphics;
using Stride.Rendering;
using Stride.Rendering.Images;

namespace PG.Rendering;

/// <summary>Поля шейдера PgTemporal.</summary>
public static class PgTemporalKeys
{
    public static readonly ValueParameterKey<Matrix> PgBack = ParameterKeys.NewValue<Matrix>();
    public static readonly ValueParameterKey<Vector4> PgMix = ParameterKeys.NewValue<Vector4>();
}

/// <summary>
/// Временное сглаживание (TAA). Камера каждый кадр сдвигается на долю точки, поэтому край предмета попадает в точку
/// экрана то так, то иначе. Итог копится из прошлых кадров: за 8–16 кадров край становится гладким, как при сглаживании ×8,
/// а кадр стоит как одна картинка без сглаживания. Прошлый итог переносится туда, где эта точка мира видна сейчас,
/// и не может уйти дальше цветов её соседей — так от ушедшего предмета не остаётся следа.
/// </summary>
public sealed class TemporalAntialiasing
{
    private const int Steps = 8;
    private const float NewShare = .1f;         // доля нового кадра: меньше — глаже, но дольше тянется след

    private readonly Picture picture = new();
    private ImageEffectShader? shader;
    private int frame;

    /// <summary>Включено в «Настройках»: Antialiasing = TAA.</summary>
    public bool Enabled { get; set; }

    /// <summary>Чужие взгляды — зеркала и снимки: их не сдвигать и не сглаживать.</summary>
    public HashSet<RenderView>? Strangers { get; set; }

    /// <summary>Этот кадр — для «Сцены» в идущей игре: камера редактора не дрожит, итог игры не трогается.</summary>
    public bool Aside { get; set; }

    /// <summary>Перед кадром: запомнить настоящую проекцию и сдвинуть камеру на долю точки.</summary>
    public void Jitter(RenderView view)
    {
        if (!Enabled || Aside || Strangers?.Contains(view) == true || view.ViewSize.X < 1 || view.ViewSize.Y < 1)
            return;
        picture.Plain = view.View * view.Projection;
        frame++;
        int step = frame % Steps + 1;
        float shiftX = (Halton(step, 2) - .5f) * 2 / view.ViewSize.X;
        float shiftY = (Halton(step, 3) - .5f) * 2 / view.ViewSize.Y;
        view.Projection *= Matrix.Translation(shiftX, shiftY, 0);
        view.ViewProjection = view.View * view.Projection;
        picture.Shifted = true;
    }

    /// <summary>Кадр нарисован: смешать его с прошлым итогом. Возвращает новый итог или сам кадр, если сглаживать нечего.</summary>
    public Texture Resolve(RenderDrawContext context, Texture color, Texture? depth)
    {
        if (Aside)
            return color;
        if (!picture.Shifted || depth is null || !depth.IsShaderResource || depth.IsMultiSampled)
        {
            picture.Forget();
            return color;
        }
        picture.Shifted = false;
        picture.Prepare(context.GraphicsDevice, color);
        bool known = picture.Ready;
        var back = Matrix.Invert(picture.Plain) * picture.Past;
        shader ??= new ImageEffectShader("PgTemporal") { DepthStencilState = DepthStencilStates.None };
        shader.Parameters.Set(PgTemporalKeys.PgBack, back);
        shader.Parameters.Set(PgTemporalKeys.PgMix, new Vector4(NewShare, known ? 1 : 0, 0, 0));
        var commands = context.CommandList;
        using (context.PushRenderTargetsAndRestore())
        {
            commands.ResourceBarrierTransition(color, BarrierLayout.ShaderResource);
            commands.ResourceBarrierTransition(picture.Before!, BarrierLayout.ShaderResource);
            commands.ResourceBarrierTransition(depth, BarrierLayout.ShaderResource);
            commands.ResourceBarrierTransition(picture.After!, BarrierLayout.RenderTarget);
            shader.SetInput(0, color);
            shader.SetInput(1, picture.Before!);
            shader.SetInput(2, depth);
            shader.SetOutput(picture.After!);
            using (GpuParts.Measure(context, GpuParts.Temporal)) shader.Draw(context);
            commands.ResourceBarrierTransition(picture.After!, BarrierLayout.ShaderResource);
        }
        picture.Past = picture.Plain;
        return picture.Swap();
    }

    /// <summary>Число от 0 до 1, которое с каждым шагом ложится между прежними: сдвиги покрывают точку ровно.</summary>
    private static float Halton(int index, int radix)
    {
        float result = 0;
        float part = 1;
        while (index > 0)
        {
            part /= radix;
            result += part * (index % radix);
            index /= radix;
        }
        return result;
    }

    /// <summary>Итог одной камеры: прошлый и новый, они меняются местами каждый кадр.</summary>
    private sealed class Picture
    {
        private Texture? before;
        private Texture? after;

        /// <summary>Прошлый итог: его читают.</summary>
        public Texture? Before => before;

        /// <summary>Новый итог: в него пишут.</summary>
        public Texture? After => after;

        /// <summary>Мир → экран этого кадра без сдвига.</summary>
        public Matrix Plain { get; set; }

        /// <summary>Мир → экран прошлого кадра без сдвига.</summary>
        public Matrix Past { get; set; }

        /// <summary>Камеру этого кадра сдвинули: итог надо собрать.</summary>
        public bool Shifted { get; set; }

        /// <summary>Прошлый итог есть.</summary>
        public bool Ready { get; private set; }

        public void Prepare(GraphicsDevice device, Texture like)
        {
            bool fits = before is not null && before.Width == like.ViewWidth && before.Height == like.ViewHeight && before.Format == like.Format;
            if (fits)
                return;
            Freed.Swap(ref before, New(device, like));
            Freed.Swap(ref after, New(device, like));
            Ready = false;
        }

        /// <summary>Новый итог готов: он становится прошлым для следующего кадра.</summary>
        public Texture Swap()
        {
            (before, after) = (after, before);
            Ready = true;
            return before!;
        }

        /// <summary>Сглаживание прервалось: следующий итог начнётся с чистого кадра.</summary>
        public void Forget()
        {
            Shifted = false;
            Ready = false;
        }

        private static Texture New(GraphicsDevice device, Texture like) =>
            Texture.New2D(device, like.ViewWidth, like.ViewHeight, like.Format, TextureFlags.RenderTarget | TextureFlags.ShaderResource);
    }
}
