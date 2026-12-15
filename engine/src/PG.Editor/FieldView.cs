using System.Numerics;
using PG.UIElements;

namespace PG.Editor;

/// <summary>
/// Вид поля, которое двигают и увеличивают: граф, холст интерфейса. Точка поля → точка окна: <c>точка * Zoom + Pan</c>.
/// </summary>
public class FieldView
{
    public Vector2 Pan { get; set; }
    public float Zoom { get; protected set; } = 1;

    public Vector2 ToField(Vector2 onScreen) => (onScreen - Pan) / Zoom;

    public Vector2 ToScreen(Vector2 onField) => onField * Zoom + Pan;

    /// <summary>Колесо: крупнее или мельче так, чтобы точка под мышью осталась под мышью.</summary>
    public void ZoomAt(float notches, Vector2 onScreen)
    {
        float wanted = Math.Clamp(Zoom * MathF.Pow(1.15f, notches), .1f, 4);
        var under = ToField(onScreen);
        Zoom = wanted;
        Pan = onScreen - under * Zoom;
    }

    /// <summary>
    /// Показать прямоугольник поля целиком в окне размером size; масштаб — не мельче least и не крупнее most.
    /// Не помещается и при least — посередине окажется точка anchor (начало графа видно крупно).
    /// </summary>
    public void Fit(Rect box, Vector2 size, float least, float most, Vector2 anchor)
    {
        float wanted = Math.Min(size.X / Math.Max(1, box.width), size.Y / Math.Max(1, box.height));
        Zoom = Math.Clamp(wanted, least, most);
        var middle = new Vector2(box.x + box.width / 2, box.y + box.height / 2);
        CentreOn(wanted < least ? anchor : middle, size);
    }

    /// <summary>Подвинуть вид так, чтобы точка поля оказалась посередине окна размером size.</summary>
    public void CentreOn(Vector2 onField, Vector2 size) => Pan = size / 2 - onField * Zoom;
}
