using System.Numerics;

namespace PG;

/// <summary>Одно действие: чем вызывается и что с ним сейчас.</summary>
internal sealed class InputAction(string map, InputGesture gesture, List<InputBinding> bindings)
{
    private const float PressPoint = .5f;       // с какой силы нажатый курок считается кнопкой

    private readonly bool hasButton = bindings.Any(b => b.IsButton);
    private bool waitRelease;                   // набор включили, пока кнопку держат: сначала отпусти

    public string Map { get; } = map;
    public IReadOnlyList<InputBinding> Bindings { get; } = bindings;
    public Vector2 Value { get; private set; }
    public ButtonControl Button { get; private set; }

    /// <summary>Настройки сменили на ходу: зажатая кнопка не нажимается второй раз.</summary>
    public void Continue(InputAction old) => (Value, Button, waitRelease) = (old.Value, old.Button with { Pressed = false, Released = false }, old.waitRelease);

    public void Update(InputSnapshot now, bool on, float delta)
    {
        var best = Vector2.Zero;
        foreach (var binding in bindings)
        {
            var v = binding.Get(now);
            if (v.LengthSquared() > best.LengthSquared()) best = v;     // сильнее всего нажатое устройство главнее
        }
        // движение мыши и лёгкий наклон стика отпускать не надо
        waitRelease = best.Length() >= PressPoint && hasButton && (waitRelease || !on);
        Value = on && !waitRelease ? best : Vector2.Zero;

        bool held = Value.Length() >= PressPoint, before = Button.Held;
        float time = before ? Button.Time + delta : 0f;
        var b = new ButtonControl { Held = held, Pressed = held && !before, Released = !held && before, Time = held ? time : 0f };
        gesture.Step(ref b, time, delta);
        if (!on) b.Performed = false;           // меню открыли посреди жеста
        Button = b;
    }
}
