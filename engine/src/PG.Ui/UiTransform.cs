using System.Numerics;

namespace PG.Pages;

/// <summary>
/// CSS transform (translate, scale, rotate) сдвигает элемент только на экране, разметка остаётся прежней. Чтобы мышь
/// попадала туда, где кнопку видно, точку экрана переводят обратно в разметку — тем же расчётом, что у UiPainter.
/// </summary>
public static class UiTransform
{
    /// <summary>Точка, вокруг которой масштаб и поворот: середина элемента (у холстов — его pivot).</summary>
    public static Vector2 Middle(UiElement element)
    {
        var pivot = element.Rect?.Pivot ?? new Vector2(.5f);
        return new(element.Box.X + element.Box.Width * pivot.X, element.Box.Y + element.Box.Height * (1 - pivot.Y));
    }

    /// <summary>Точка из координат родителя — в разметку элемента: его собственный transform снят.</summary>
    public static Vector2 Undo(UiElement element, Vector2 point)
    {
        var style = element.Style;
        var middle = Middle(element);
        if (style.Turn != 0)
            point = Vector2.Transform(point, Matrix3x2.CreateRotation(-style.Turn * MathF.PI / 180, middle + style.Move));
        if (style.Scale == 1 && style.Move == default) return point;
        if (MathF.Abs(style.Scale) < 1e-6f) return new Vector2(float.NaN);          // сжат в точку: мимо
        return (point - middle * (1 - style.Scale) - style.Move) / style.Scale;
    }

    /// <summary>Точка страницы — в разметку элемента: снят transform его и всех родителей.</summary>
    public static Vector2 Local(UiElement element, Vector2 point)
    {
        var chain = new List<UiElement>();
        for (var current = element; current is not null; current = current.Parent) chain.Add(current);
        for (int index = chain.Count - 1; index >= 0; index--) point = Undo(chain[index], point);
        return point;
    }
}
