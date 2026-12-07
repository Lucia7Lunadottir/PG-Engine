using System.Numerics;
using System.Text.Json;
using PG.Core;

namespace PG;

/// <summary>Действия игры («Прыжок», «Движение») и их состояние в этом кадре.</summary>
public sealed class InputActions
{
    private const float PressPoint = .5f;       // с какой силы нажатый курок считается кнопкой

    private sealed class Action(List<InputBinding> bindings)
    {
        public readonly List<InputBinding> Bindings = bindings;
        public Vector2 Value;
        public Button Button;
    }

    private Dictionary<string, Action> actions = [];

    public InputSnapshot Now { get; } = new();

    public Vector2 Vector(string action) => actions.TryGetValue(action, out var a) ? a.Value : default;

    public float Axis(string action) => Vector(action).X;

    public Button Button(string action) => actions.TryGetValue(action, out var a) ? a.Button : default;

    /// <summary>list: [{name, bindings: […]}, …]. Можно звать на ходу: переназначили кнопку.</summary>
    public void Load(JsonElement list)
    {
        var loaded = new Dictionary<string, Action>();
        if (list.ValueKind == JsonValueKind.Array)
            foreach (var json in list.EnumerateArray())
            {
                var name = new ComponentReader(json).Text("name", "");
                if (name.Length == 0 || !json.TryGetProperty("bindings", out var bindings) || bindings.ValueKind != JsonValueKind.Array) continue;
                loaded[name] = new Action(bindings.EnumerateArray().Select(InputBinding.Read).OfType<InputBinding>().ToList());
            }
        actions = loaded;
    }

    /// <summary>Раз в кадр, до систем.</summary>
    public void Update(float delta)
    {
        foreach (var action in actions.Values)
        {
            var best = Vector2.Zero;
            foreach (var binding in action.Bindings)
            {
                var v = binding.Get(Now);
                if (v.LengthSquared() > best.LengthSquared()) best = v;     // сильнее всего нажатое устройство главнее
            }
            bool held = best.Length() >= PressPoint, before = action.Button.Held;
            action.Value = best;
            action.Button = new Button
            {
                Held = held, Pressed = held && !before, Released = !held && before,
                Time = held ? (before ? action.Button.Time + delta : 0f) : 0f,
            };
        }
    }
}
