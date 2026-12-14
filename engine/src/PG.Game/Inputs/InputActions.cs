using System.Collections.Concurrent;
using System.Numerics;
using System.Text.Json;
using PG.Core;

namespace PG;

/// <summary>Действия игры («Прыжок», «Движение») и их состояние в этом кадре. Из кода игры ими управляет <see cref="Controls"/>.</summary>
public sealed class InputActions
{
    private readonly ConcurrentQueue<Action<InputActions>> orders = new();      // системы игры работают в нескольких потоках
    private readonly HashSet<string> maps = [];
    private Dictionary<string, InputAction> actions = [];
    private JsonElement source;

    public InputActions() => Rebinds = new InputRebinds(this);

    public InputSnapshot Now { get; } = new();

    public InputRebinds Rebinds { get; }

    /// <summary>Включённые наборы действий. Сначала — только первый.</summary>
    public IReadOnlyCollection<string> Maps => maps;

    /// <summary>Имена всех действий.</summary>
    public IReadOnlyCollection<string> Names => actions.Keys;

    /// <summary>Чем трясти геймпад; забирает тот, кто умеет.</summary>
    public (float Low, float High, float Time)? Rumble { get; set; }

    public Vector2 Vector(string action) => actions.TryGetValue(action, out var a) ? a.Value : default;

    public float Axis(string action) => Vector(action).X;

    /// <summary>Три числа (Control Type Vector3): гироскоп, ускорение.</summary>
    public Vector3 Vector3(string action) => actions.TryGetValue(action, out var a) ? new Vector3(a.Full.X, a.Full.Y, a.Full.Z) : default;

    /// <summary>Поворот (Control Type Quaternion): ориентация геймпада. Ничего — без поворота.</summary>
    public Quaternion Rotation(string action) => actions.TryGetValue(action, out var a) && a.Full != Vector4.Zero ? new Quaternion(a.Full.X, a.Full.Y, a.Full.Z, a.Full.W) : Quaternion.Identity;

    /// <summary>Целое (Control Type Integer): фаза касания, номер.</summary>
    public int Integer(string action) => (int)MathF.Round(Axis(action));

    /// <summary>Есть ли такое действие в управлении проекта.</summary>
    public bool Has(string action) => actions.ContainsKey(action);

    public ButtonControl Button(string action) => actions.TryGetValue(action, out var a) ? a.Button : default;

    /// <summary>Чем вызвать действие на устройстве, которым играют: «Space», «A», «✕».</summary>
    public string Label(string action)
    {
        if (!actions.TryGetValue(action, out var a)) return "";
        bool pad = Now.Device != DeviceKind.Keyboard;
        var binding = a.Bindings.FirstOrDefault(b => b.Paths.Any(p => p.StartsWith("Pad/", StringComparison.Ordinal) == pad));
        return binding is null ? "" : string.Join(" ", binding.Paths.Select(p => ControlNames.Of(p, Now.Device)));
    }

    /// <summary>list: [{name, map, interaction, bindings: […]}, …]. Можно звать на ходу: переназначили кнопку.</summary>
    public void Load(JsonElement list)
    {
        source = list;
        var loaded = new Dictionary<string, InputAction>();
        var known = new List<string>();
        if (list.ValueKind == JsonValueKind.Array)
            foreach (var json in list.EnumerateArray())
            {
                var c = new ComponentReader(json);
                var name = c.Text("name", "");
                if (name.Length == 0 || !json.TryGetProperty("bindings", out var bindings) || bindings.ValueKind != JsonValueKind.Array)
                    continue;
                var read = bindings.EnumerateArray().Select(b => InputBinding.Read(b, path => Rebinds.Find(name, path))).OfType<InputBinding>().ToList();
                var action = loaded[name] = new InputAction(c.Text("map", "Game"), InputGesture.Read(c, json), read, InputProcessors.Read(json), c.Bool("initial", false));
                if (actions.TryGetValue(name, out var old)) action.Continue(old);
                known.Add(action.Map);
            }
        actions = loaded;
        maps.IntersectWith(known);
        if (maps.Count == 0 && known.Count > 0) maps.Add(known[0]);
    }

    internal void Reload() => Load(source);

    /// <summary>Назначения действия, как они записаны на вкладке «Управление».</summary>
    internal IEnumerable<JsonElement> Written(string action) => source.ValueKind != JsonValueKind.Array ? [] : source.EnumerateArray()
        .Where(a => new ComponentReader(a).Text("name", "") == action && a.TryGetProperty("bindings", out var b) && b.ValueKind == JsonValueKind.Array)
        .SelectMany(a => a.GetProperty("bindings").EnumerateArray());

    public void Enable(string map, bool on)
    {
        if (!on) maps.Remove(map);
        else if (actions.Values.Any(a => a.Map == map)) maps.Add(map);
    }

    /// <summary>Выполнить в начале следующего кадра: посреди кадра управление не меняется.</summary>
    public void Later(Action<InputActions> order) => orders.Enqueue(order);

    /// <summary>Раз в кадр, до систем.</summary>
    public void Update(float delta)
    {
        while (orders.TryDequeue(out var order)) order(this);
        bool listening = Rebinds.Listen();      // выбирают кнопку — игра на неё не отвечает
        foreach (var action in actions.Values)
            action.Update(Now, !listening && maps.Contains(action.Map), delta);
    }
}
