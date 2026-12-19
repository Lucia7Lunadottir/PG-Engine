using System.Numerics;
using System.Text.Json;
using Friflo.Engine.ECS;

namespace PG;

/// <summary>Значение, вписанное в событие в «Свойствах».</summary>
public readonly struct EventArgument(JsonElement value)
{
    public float Float => value.ValueKind == JsonValueKind.Number ? value.GetSingle() : 0;
    public int Int => (int)Float;
    public bool Bool => value.ValueKind == JsonValueKind.True;
    public string Text => value.ValueKind == JsonValueKind.String ? value.GetString()! : "";
    public ObjectLink Link => new(Text);
}

/// <summary>Что вызвать: у какого объекта, какой метод и с каким значением.</summary>
public sealed record EventCall(ObjectLink Object, string Method, EventArgument Argument);

/// <summary>Метод, который событие умеет вызвать. Kind — что ему нужно: "", float, int, bool, str или entity.</summary>
public sealed record GameCall(string Component, string Method, string Kind, Action<Entity, EventArgument> Run);

/// <summary>
/// Событие: <c>public GameEvent OnOpen;</c> в компоненте. Что вызвать, выбирают в «Свойствах»; в коде — <c>OnOpen.Invoke()</c>.
/// Вызовы выполняются в конце кадра по одному, поэтому звать можно из любой системы.
/// </summary>
public struct GameEvent
{
    private EventCall[]? calls;
    private Action? listeners;

    /// <summary>Сколько вызовов настроено в «Свойствах».</summary>
    public readonly int Count => calls?.Length ?? 0;

    public void AddListener(Action listener) => listeners += listener;

    public void RemoveListener(Action listener) => listeners -= listener;

    public readonly void Invoke()
    {
        if (World.Current is not { } world) return;
        foreach (var call in calls ?? []) world.Call(call);
        if (listeners is not null) world.Call(listeners);
    }

    /// <summary>Вызвать со значением: ползунок передаёт, куда его сдвинули. Оно заменяет вписанное в «Свойствах».</summary>
    public readonly void Invoke(JsonElement value)
    {
        if (World.Current is not { } world) return;
        foreach (var call in calls ?? []) world.Call(call with { Argument = new EventArgument(value) });
        if (listeners is not null) world.Call(listeners);
    }

    /// <summary>Вызвать и передать объект: <c>OnDroppedOnCard.Invoke(target)</c> — методу достанется, на какую карту бросили.</summary>
    public readonly void Invoke(ObjectLink value) => Invoke(JsonSerializer.SerializeToElement(value.Id));

    /// <summary>[{"object": "id", "call": "Door.Open", "value": 1}]; испорченное пропускается.</summary>
    public static GameEvent Read(JsonElement list)
    {
        if (list.ValueKind != JsonValueKind.Array) return default;
        var found = new List<EventCall>();
        foreach (var one in list.EnumerateArray())
        {
            var r = new PG.Core.ComponentReader(one);
            if (r.Text("call", "") is { Length: > 0 } call)
                found.Add(new EventCall(new ObjectLink(r.Text("object", "")), call, new EventArgument(one.TryGetProperty("value", out var v) ? v : default)));
        }
        return new GameEvent { calls = [.. found] };
    }
}
