using Stride.Rendering;

namespace PG.Rendering.Water;

/// <summary>Шаги ряби на видеокарте — один раз за кадр, до рисования (Prepare): шейдер воды читает уже новую сетку.</summary>
public sealed class RippleFeature(WaterRipples ripples) : SubRenderFeature
{
    public override void Prepare(RenderDrawContext context) => ripples.Run(context);
}
