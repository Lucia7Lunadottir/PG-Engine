using PG.Core;

namespace PG;

/// <summary>Как нажимать, чтобы действие сработало. Новый жест = новый класс + строка в <see cref="Read"/>.</summary>
internal abstract class InputGesture
{
    public static InputGesture Read(ComponentReader c)
    {
        float Time(float usual) => Math.Max(.01f, c.Float("time", usual));
        return c.Text("interaction", "") switch
        {
            "Hold" => new HoldGesture(Time(InputDefaults.Now.HoldTime)),
            "Tap" => new TapGesture(Time(InputDefaults.Now.TapTime)),
            "MultiTap" => new MultiTapGesture(Time(InputDefaults.Now.MultiTapDelay), (int)Math.Clamp(c.Float("count", 2), 2, 10)),
            _ => new PressGesture(),
        };
    }

    /// <summary>b уже знает, нажата ли кнопка; held — сколько её держали, и в кадре отпускания тоже.</summary>
    public abstract void Step(ref ButtonControl b, float held, float delta);
}

internal sealed class PressGesture : InputGesture
{
    public override void Step(ref ButtonControl b, float held, float delta) =>
        (b.Started, b.Performed, b.Canceled, b.Progress) = (b.Pressed, b.Pressed, b.Released, b.Held ? 1 : 0);
}

internal sealed class HoldGesture(float time) : InputGesture
{
    private bool done;

    public override void Step(ref ButtonControl b, float held, float delta)
    {
        if (b.Pressed) done = false;
        b.Started = b.Pressed;
        b.Progress = b.Held ? Math.Min(1, held / time) : 0;
        b.Performed = b.Held && !done && held >= time;
        b.Canceled = b.Released;
        done |= b.Performed;
    }
}

internal sealed class TapGesture(float time) : InputGesture
{
    public override void Step(ref ButtonControl b, float held, float delta)
    {
        b.Started = b.Pressed;
        b.Performed = b.Released && held <= time;
        b.Canceled = b.Released && held > time;
    }
}

internal sealed class MultiTapGesture(float gap, int count) : InputGesture
{
    private int taps;
    private float since;

    public override void Step(ref ButtonControl b, float held, float delta)
    {
        since += delta;
        if (taps > 0 && since > gap)
        {
            taps = 0;
            b.Canceled = true;
        }
        if (b.Pressed)
        {
            since = 0;
            b.Started = ++taps == 1;
            b.Performed = taps >= count;
            if (b.Performed) taps = 0;
        }
        b.Progress = (float)taps / count;
    }
}
