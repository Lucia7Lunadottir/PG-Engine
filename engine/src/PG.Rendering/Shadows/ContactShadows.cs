using Stride.Core.Mathematics;
using Stride.Core.Storage;
using Stride.Graphics;
using Stride.Rendering;
using Buffer = Stride.Graphics.Buffer;

namespace PG.Rendering.Shadows;

/// <summary>
/// Контактные тени солнца: мелкие тени, которые карта теней не ловит (копыта на траве, камень на земле, складки).
/// Сразу после прохода глубины (DepthPrepass) глубина кадра копируется; шейдер ShadowMapReceiverDirectional шагает от точки
/// к солнцу и смотрит, не загораживает ли его что-то на экране. В проходе глубины — модели пачками (пони, деревья, камни):
/// они и бросают контактные тени. Земля и трава — только принимают.
/// </summary>
public sealed class ContactShadows(GraphicsDevice device)
{
    /// <summary>Длина пути к солнцу, метров (Light → Contact Shadows солнца); 0 — выключено.</summary>
    public static float Length { get; set; }

    private const int Rows = 2;
    private const int Forgotten = 120;          // кадров без рисования — вид больше не нужен, память вернуть
    private const int InFlight = 8;             // столько кадров старую копию ещё может читать видеокарта: вернуть позже
    private const int Most = 4;                 // видов с копией глубины не больше (сцена, игра, запас): память видеокарты не бесконечна

    private sealed class Seen
    {
        public Texture? Depth;
        public Buffer? Data;
        public int Unused;
    }

    private readonly Dictionary<RenderView, Seen> views = [];
    private readonly List<(IDisposable Thing, int Frame)> retired = [];
    private Buffer? off;
    private int frame;

    /// <summary>Только что нарисован проход глубины вида: копия его глубины для шагов к солнцу.</summary>
    public void Keep(RenderDrawContext context, RenderView view)
    {
        if (Length <= 0 || context.CommandList.DepthStencilBuffer is not { } depth || depth.IsMultiSampled) return;
        if (!views.TryGetValue(view, out var seen))
        {
            if (views.Count >= Most)
                return;
            views[view] = seen = new Seen();
        }
        seen.Unused = 0;
        if (seen.Depth is null || seen.Depth.Width != depth.Width || seen.Depth.Height != depth.Height || seen.Depth.Format != depth.Format)
        {
            if (seen.Depth is not null) retired.Add((seen.Depth, frame));      // на старую ещё смотрят наборы этого и прошлых кадров
            seen.Depth = Texture.New2D(device, depth.Width, depth.Height, depth.Format, TextureFlags.DepthStencil | TextureFlags.ShaderResource);
        }
        using (context.PushRenderTargetsAndRestore())
        {
            context.CommandList.SetRenderTarget(null, null);
            context.CommandList.Copy(depth, seen.Depth);
        }
        context.CommandList.ResourceBarrierTransition(seen.Depth, BarrierLayout.ShaderResource);
    }

    /// <summary>Что получит шейдер этого вида: своя глубина и числа или «выключено».</summary>
    public (Texture Depth, Buffer Data) For(CommandList commands, RenderView view)
    {
        off ??= Buffer.New(device, new Vector4[Rows], BufferFlags.ShaderResource | BufferFlags.StructuredBuffer, GraphicsResourceUsage.Default);
        if (Length <= 0 || !views.TryGetValue(view, out var seen) || seen.Depth is not { } depth) return (device.GetSharedWhiteTexture(), off);
        seen.Data ??= Buffer.New<Vector4>(device, Rows, BufferFlags.ShaderResource | BufferFlags.StructuredBuffer);
        Span<Vector4> rows = [new(1, Length, depth.Width, depth.Height), new(frame % 64, 0, 0, 0)];
        seen.Data.SetData(commands, (ReadOnlySpan<Vector4>)rows);
        return (depth, seen.Data);
    }

    /// <summary>Раз в кадр, до раздачи: вернуть память старых копий и забытых видов.</summary>
    public void Tick()
    {
        frame++;
        retired.RemoveAll(old =>
        {
            if (frame - old.Frame < InFlight) return false;
            old.Thing.Dispose();
            return true;
        });
        foreach (var (view, seen) in views.Where(pair => ++pair.Value.Unused > Forgotten).ToList())
        {
            if (seen.Depth is not null) retired.Add((seen.Depth, frame));
            if (seen.Data is not null) retired.Add((seen.Data, frame));
            views.Remove(view);
        }
    }
}

/// <summary>
/// Отдаёт копию глубины и числа контактных теней каждому виду, который их читает. Глубина и числа — в разных группах
/// (PerView.PgContactPicture и PerView.PgContactNumbers): в группе по одному месту, перепутать их нельзя.
/// </summary>
public sealed class ContactShadowFeature(ContactShadows contact) : SubRenderFeature
{
    private LogicalGroupReference picture, numbers;

    protected override void InitializeCore()
    {
        var root = (RootEffectRenderFeature)RootRenderFeature;
        picture = root.CreateViewLogicalGroup("PgContactPicture");
        numbers = root.CreateViewLogicalGroup("PgContactNumbers");
    }

    public override void Prepare(RenderDrawContext context)
    {
        contact.Tick();
        foreach (var view in RenderSystem.Views)
            foreach (var layout in view.Features[RootRenderFeature.Index].Layouts)
            {
                var picturePlace = layout.GetLogicalGroup(picture);
                var numbersPlace = layout.GetLogicalGroup(numbers);
                if (picturePlace.Hash == ObjectId.Empty || numbersPlace.Hash == ObjectId.Empty) continue;
                var (depth, data) = contact.For(context.CommandList, view);
                var set = layout.Entries[view.Index].Resources.DescriptorSet;
                set.SetShaderResourceView(picturePlace.DescriptorSlotStart, depth);
                set.SetShaderResourceView(numbersPlace.DescriptorSlotStart, data);
            }
    }
}
