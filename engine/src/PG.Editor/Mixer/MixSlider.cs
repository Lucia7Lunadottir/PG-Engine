using System.Numerics;
using PG.Editor.Timeline;
using PG.UIElements;

namespace PG.Editor.Mixer;

/// <summary>
/// Ползунок микшера: вертикальный (громкость группы) или горизонтальный (ручка эффекта).
/// Тянут мышью; двойной щелчок возвращает обычное значение. У герц шкала не ровная, а «в разах» (steep):
/// ухо слышит разницу между 100 и 200 Гц так же, как между 5000 и 10 000.
/// </summary>
public sealed class MixSlider : VisualElement
{
    private const float Thumb = 12;
    private const int DoubleClickMs = 400;

    private readonly bool vertical;
    private readonly double low;
    private readonly double high;
    private readonly double usual;
    private readonly bool steep;
    private long lastDown;

    /// <param name="vertical">Стоит (громкость) или лежит (ручка эффекта).</param>
    /// <param name="low">Наименьшее значение.</param>
    /// <param name="high">Наибольшее значение.</param>
    /// <param name="usual">Значение по двойному щелчку.</param>
    public MixSlider(bool vertical, double low, double high, double usual)
    {
        (this.vertical, this.low, this.high, this.usual) = (vertical, low, high, usual);
        steep = high / Math.Max(low, 1) > 50;
        AddToClassList(vertical ? "mx-fader" : "mx-knob");
        RegisterCallback<GeometryChangedEvent>(_ => Redraw());
        RegisterCallback<PointerDownEvent>(e => Down(e.localPosition));
        RegisterCallback<PointerMoveEvent>(e => { if (e.pressed) Changed?.Invoke(At(e.localPosition)); });
    }

    /// <summary>Значение, которое показано.</summary>
    public double Value { get; private set; }

    /// <summary>Ползунок двигают мышью (или вернули двойным щелчком): новое значение.</summary>
    public event Action<double>? Changed;

    /// <summary>Показать значение, никому о нём не говоря.</summary>
    public void Show(double value)
    {
        Value = Math.Clamp(value, low, high);
        Redraw();
    }

    /// <summary>Доля пути ползунка (0…1) → значение.</summary>
    public double ValueAt(double part)
    {
        part = Math.Clamp(part, 0, 1);
        return steep ? low * Math.Pow(high / low, part) : low + (high - low) * part;
    }

    /// <summary>Значение → доля пути ползунка (0…1).</summary>
    public double PartOf(double value)
    {
        value = Math.Clamp(value, low, high);
        return steep ? Math.Log(value / low) / Math.Log(high / low) : (value - low) / (high - low);
    }

    private double At(Vector2 at)
    {
        float room = Math.Max(1, (vertical ? layout.height : layout.width) - Thumb);
        float along = vertical ? layout.height - at.Y : at.X;
        return ValueAt((along - Thumb / 2) / room);
    }

    private void Down(Vector2 at)
    {
        long now = Environment.TickCount64;
        bool twice = now - lastDown <= DoubleClickMs;
        lastDown = twice ? 0 : now;
        Changed?.Invoke(twice ? usual : At(at));
    }

    private void Redraw()
    {
        Clear();
        float wide = layout.width;
        float tall = layout.height;
        if (wide < 2 || tall < 2) return;
        float part = (float)PartOf(Value);
        if (vertical)
        {
            Add(StripShapes.Box(new Rect(wide / 2 - 2, 0, 4, tall), "mx-track"));
            float y = (tall - Thumb) * (1 - part);
            Add(StripShapes.Box(new Rect(wide / 2 - 2, y + Thumb / 2, 4, tall - y - Thumb / 2), "mx-filled"));
            Add(StripShapes.Box(new Rect(0, y, wide, Thumb), "mx-thumb"));
            return;
        }
        Add(StripShapes.Box(new Rect(0, tall / 2 - 2, wide, 4), "mx-track"));
        float x = (wide - Thumb) * part;
        Add(StripShapes.Box(new Rect(0, tall / 2 - 2, x + Thumb / 2, 4), "mx-filled"));
        Add(StripShapes.Box(new Rect(x, tall / 2 - 8, Thumb, 16), "mx-thumb"));
    }
}
