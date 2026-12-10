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

    /// <summary>Все четыре числа: Vector3 — x, y, z; кватернион — x, y, z, w.</summary>
    public Vector4 Full { get; private set; }
    public ButtonControl Button { get; private set; }

    /// <summary>Настройки сменили на ходу: зажатая кнопка не нажимается второй раз.</summary>
    public void Continue(InputAction old) => (Value, Button, waitRelease) = (old.Value, old.Button with { Pressed = false, Released = false }, old.waitRelease);

    /// <summary>Насколько сильно: у кватерниона «покой» — w = 1, поэтому только x, y, z.</summary>
    private static float Strength(Vector4 v) => new Vector3(v.X, v.Y, v.Z).LengthSquared() + (v.W != 0 && v.X == 0 && v.Y == 0 && v.Z == 0 ? 1e-6f : 0);

    public void Update(InputSnapshot now, bool on, float delta)
    {
        var full = Vector4.Zero;
        foreach (var binding in bindings)
        {
            var v = binding.Get(now);
            if (Strength(v) > Strength(full)) full = v;     // сильнее всего нажатое устройство главнее
        }
        // движение мыши и лёгкий наклон стика отпускать не надо
        full = (processors ?? InputProcessors.None).Apply(full);
        var best = new Vector2(full.X, full.Y);
        float press = gesture.PressPoint ?? InputDefaults.Now.PressPoint;
        waitRelease = !initial && best.Length() >= press && hasButton && (waitRelease || !on);
        bool open = on && !waitRelease;
        (Value, Full) = (open ? best : Vector2.Zero, open ? full : Vector4.Zero);

        // отпускается ниже порога нажатия (Button Release Threshold): курок у порога не дрожит «нажат — отпущен»
        bool before = Button.Held, held = Value.Length() >= (before ? press * InputDefaults.Now.ReleaseThreshold : press);
        float time = before ? Button.Time + delta : 0f;
        var b = new ButtonControl { Held = held, Pressed = held && !before, Released = !held && before, Time = held ? time : 0f };
        gesture.Step(ref b, time, delta);
        if (!on) b.Performed = false;           // меню открыли посреди жеста
        Button = b;
    }
}
