using System.Text.Json;
using PG.Core;

namespace PG;

/// <summary>
/// Как нажимать, чтобы действие сработало (Interactions): «interactions»: [{"name": "Hold", "duration": 0.4, "pressPoint": 0.5}].
/// Press (behavior: PressOnly / ReleaseOnly / PressAndRelease), Hold (duration), Tap (duration), SlowTap (duration),
/// MultiTap (tapTime, tapDelay, tapCount). Ноль или нет числа — из «Настроек проекта». Действует первый в списке.
/// Старые файлы с «interaction», «time», «count» читаются так же. Новый жест = новый класс + строка в <see cref="Read"/>.
/// </summary>
internal abstract class InputGesture
{
    /// <summary>С какой силы нажатие считается нажатием у этого жеста; null — общий порог.</summary>
    public float? PressPoint { get; private init; }

    public static InputGesture Read(ComponentReader action, JsonElement json)
    {
        if (json.ValueKind == JsonValueKind.Object && json.TryGetProperty("interactions", out var list) && list.ValueKind == JsonValueKind.Array
            && list.EnumerateArray().FirstOrDefault() is { ValueKind: JsonValueKind.Object } first)
            return Make(new ComponentReader(first), first.GetProperty("name").ValueKind == JsonValueKind.String ? first.GetProperty("name").GetString()! : "");
        var c = action;
        return c.Text("interaction", "") switch       // старые файлы
        {
            "Hold" => new HoldGesture(Time(c, "time", InputDefaults.Now.HoldTime)),
            "Tap" => new TapGesture(Time(c, "time", InputDefaults.Now.TapTime)),
            "MultiTap" => new MultiTapGesture(InputDefaults.Now.TapTime, Time(c, "time", InputDefaults.Now.MultiTapDelay), (int)Math.Clamp(c.Float("count", 2), 2, 10)),
            _ => new PressGesture("PressOnly"),
        };
    }

    private static InputGesture Make(ComponentReader p, string name)
    {
        InputGesture made = name switch
        {
            "Hold" => new HoldGesture(Time(p, "duration", InputDefaults.Now.HoldTime)),
            "Tap" => new TapGesture(Time(p, "duration", InputDefaults.Now.TapTime)),
            "SlowTap" => new SlowTapGesture(Time(p, "duration", InputDefaults.Now.SlowTapTime)),
            "MultiTap" => new MultiTapGesture(Time(p, "tapTime", InputDefaults.Now.TapTime), Time(p, "tapDelay", InputDefaults.Now.MultiTapDelay), (int)Math.Clamp(p.Float("tapCount", 2), 2, 10)),
            _ => new PressGesture(p.Text("behavior", "PressOnly")),
        };
        float point = p.Float("pressPoint", 0);
        return point > 0 ? WithPoint(made, point) : made;
    }

    private static InputGesture WithPoint(InputGesture g, float point) => g switch
    {
        PressGesture x => new PressGesture(x.Behavior) { PressPoint = point },
        HoldGesture x => new HoldGesture(x.Time) { PressPoint = point },
        TapGesture x => new TapGesture(x.Time) { PressPoint = point },
        SlowTapGesture x => new SlowTapGesture(x.Time) { PressPoint = point },
        MultiTapGesture x => new MultiTapGesture(x.TapTime, x.Gap, x.Count) { PressPoint = point },
        _ => g,
    };

    private static float Time(ComponentReader c, string name, float usual) => c.Float(name, 0) is var t && t > 0 ? Math.Max(.01f, t) : usual;

    /// <summary>b уже знает, нажата ли кнопка; held — сколько её держали, и в кадре отпускания тоже.</summary>
    public abstract void Step(ref ButtonControl b, float held, float delta);
}

/// <summary>Сразу: при нажатии (PressOnly), при отпускании (ReleaseOnly) или и то и другое (PressAndRelease).</summary>
internal sealed class PressGesture(string behavior) : InputGesture
{
    public string Behavior { get; } = behavior;

    public override void Step(ref ButtonControl b, float held, float delta)
    {
        bool fire = Behavior switch { "ReleaseOnly" => b.Released, "PressAndRelease" => b.Pressed || b.Released, _ => b.Pressed };
        (b.Started, b.Performed, b.Canceled, b.Progress) = (b.Pressed, fire, b.Released, b.Held ? 1 : 0);
    }
}

internal sealed class HoldGesture(float time) : InputGesture
{
    private bool done;

    public float Time { get; } = time;

    public override void Step(ref ButtonControl b, float held, float delta)
    {
        if (b.Pressed) done = false;
        b.Started = b.Pressed;
        b.Progress = b.Held ? Math.Min(1, held / Time) : 0;
        b.Performed = b.Held && !done && held >= Time;
        b.Canceled = b.Released;
        done |= b.Performed;
    }
}

/// <summary>Нажать и отпустить быстрее Time.</summary>
internal sealed class TapGesture(float time) : InputGesture
{
    public float Time { get; } = time;

    public override void Step(ref ButtonControl b, float held, float delta)
    {
        b.Started = b.Pressed;
        b.Performed = b.Released && held <= Time;
        b.Canceled = b.Released && held > Time;
    }
}

/// <summary>Подержать не меньше Time и отпустить: срабатывает при отпускании.</summary>
internal sealed class SlowTapGesture(float time) : InputGesture
{
    public float Time { get; } = time;

    public override void Step(ref ButtonControl b, float held, float delta)
    {
        b.Started = b.Pressed;
        b.Progress = b.Held ? Math.Min(1, held / Time) : 0;
        b.Performed = b.Released && held >= Time;
        b.Canceled = b.Released && held < Time;
    }
}

/// <summary>Count нажатий подряд: каждое короче TapTime, между ними не дольше Gap.</summary>
internal sealed class MultiTapGesture(float tapTime, float gap, int count) : InputGesture
{
    private int taps;
    private float since;

    public float TapTime { get; } = tapTime;
    public float Gap { get; } = gap;
    public int Count { get; } = count;

    public override void Step(ref ButtonControl b, float held, float delta)
    {
        since += delta;
        if (taps > 0 && (since > Gap || b.Held && held > TapTime))
        {
            taps = 0;
            b.Canceled = true;
        }
        if (b.Pressed)
        {
            since = 0;
            b.Started = ++taps == 1;
            b.Performed = taps >= Count;
            if (b.Performed) taps = 0;
        }
        b.Progress = (float)taps / Count;
    }
}
