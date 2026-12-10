using System.Numerics;

namespace PG;

/// <summary>Одно действие: чем вызывается и что с ним сейчас. processors — обработка действия, после обработки назначения; initial — Initial State Check: набор включили, пока кнопку
/// держат, — действие сразу видит её нажатой (без этого сначала надо отпустить).</summary>
internal sealed class InputAction(string map, InputGesture gesture, List<InputBinding> bindings, InputProcessors? processors = null, bool initial = false)
{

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
        best = (processors ?? InputProcessors.None).Apply(best);
        float press = gesture.PressPoint ?? InputDefaults.Now.PressPoint;
        waitRelease = !initial && best.Length() >= press && hasButton && (waitRelease || !on);
        Value = on && !waitRelease ? best : Vector2.Zero;

        // отпускается ниже порога нажатия (Button Release Threshold): курок у порога не дрожит «нажат — отпущен»
        bool before = Button.Held, held = Value.Length() >= (before ? press * InputDefaults.Now.ReleaseThreshold : press);
        float time = before ? Button.Time + delta : 0f;
        var b = new ButtonControl { Held = held, Pressed = held && !before, Released = !held && before, Time = held ? time : 0f };
        gesture.Step(ref b, time, delta);
        if (!on) b.Performed = false;           // меню открыли посреди жеста
        Button = b;
    }
}
