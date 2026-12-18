using System.Numerics;
using PG.Core;

namespace PG.Rendering.Views;

/// <summary>Как выглядит лента LineRenderer или TrailRenderer: ширина и цвет от начала к концу, смешивание, картинка.</summary>
public sealed record RibbonLook(float StartWidth, float EndWidth, Vector4 StartColor, Vector4 EndColor, bool Additive, bool SoftEdges, string Texture)
{
    /// <summary>Поля компонента; endOpacity — прозрачность конца по умолчанию (у следа хвост тает).</summary>
    public static RibbonLook Read(ComponentReader values, float endWidth, float endOpacity, string blend, bool softEdges)
    {
        var startColor = new Vector4(values.Color("StartColor", Vector3.One), values.Float("StartOpacity", 1));
        var endColor = new Vector4(values.Color("EndColor", Vector3.One), values.Float("EndOpacity", endOpacity));
        return new RibbonLook(
            values.Float("StartWidth", .1f),
            values.Float("EndWidth", endWidth),
            startColor,
            endColor,
            values.Text("Blend", blend) == "Additive",
            values.Bool("SoftEdges", softEdges),
            values.Text("Texture", ""));
    }

    public float WidthAt(float part) => StartWidth + (EndWidth - StartWidth) * part;

    public Vector4 ColorAt(float part) => Vector4.Lerp(StartColor, EndColor, part);
}
