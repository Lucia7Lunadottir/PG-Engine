using System.Text.Json;
using PG.Core;

namespace PG.EditorHost;

/// <summary>Объекты, которые во время игры создаёт и убирает её код.</summary>
public sealed partial class PlayGame
{
    /// <summary>Код игры убрал объекты: пусть исчезнут и с экрана.</summary>
    private void Gone(IReadOnlyList<string> ids)
    {
        Dictionary<string, string?>? others = null;
        for (int i = 0; i < ids.Count; i++)
        {
            if (Spawner.Keeps(ids[i])) SceneView.Rest(ids[i]);
            else (others ??= [])[ids[i]] = null;
        }
        if (others is not null) SceneView.Apply(JsonSerializer.SerializeToElement(others));
        for (int i = 0; i < ids.Count; i++)
        {
            physics?.Update(ids[i]);
            animators?.Update(ids[i]);
        }
        if (others is not null) cameras?.Find();
    }

    private readonly Dictionary<(string Id, string Component), (JsonElement Json, object? Value)> switchedOff = [];

    /// <summary>
    /// Клип выключил компонент («Light.Enabled» = 0): его нет ни на экране, ни в мире игры, но значения и состояние
    /// компонента из кода ждут. Включил — вернулся тем же. Выключенный в сцене (галочка карточки) включается из Off.
    /// </summary>
    private void SwitchComponent(string id, string component, bool on)
    {
        if (world is null || !SceneView.Records.All.TryGetValue(id, out var record)) return;
        if (!on && record.Components.TryGetValue(component, out var json))
        {
            switchedOff[(id, component)] = (json, world.Find(id) is { IsNull: false } entity ? world.Take(entity, component) : null);
            var without = new Dictionary<string, JsonElement>(record.Components);
            without.Remove(component);
            Replace(id, component, record with { Components = without });
        }
        else if (on && !record.Components.ContainsKey(component))
        {
            var (back, value) = switchedOff.Remove((id, component), out var kept) ? kept : (record.Off.GetValueOrDefault(component), null);
            if (back.ValueKind != JsonValueKind.Object) return;
            Replace(id, component, record with { Components = new Dictionary<string, JsonElement>(record.Components) { [component] = back } });
            if (value is not null && world.Find(id) is { IsNull: false } entity)
                world.Give(entity, component, value);
        }
    }

    /// <summary>
    /// Запись объекта без компонента или с ним. Аниматор и физику трогаем, только если переключили их самих:
    /// иначе аниматор начал бы клип заново — и тот, что выключил компонент, тут же включил бы его обратно.
    /// </summary>
    private void Replace(string id, string component, EntityRecord record)
    {
        SceneView.Change(id, record);
        world!.Put(id, record);
        if (component is "RigidBody" or "Collider" or "Rigidbody2D" or "Collider2D" or "CharacterController" or "Joint") physics?.Update(id);
        if (component == "Animator") animators?.Update(id);
    }

    /// <summary>Код игры включил или выключил объект вместе с детьми. Выключенный не исчезает: его числа ждут.</summary>
    private void SetActive(string id, bool on)
    {
        if (world is null || !SceneView.SetActive(id, on)) return;
        foreach (var one in SceneView.Below(id))
        {
            bool active = SceneView.Records.IsActive(one);
            if (world.Find(one) is { IsNull: false } entity)
            {
                bool changed = entity.Enabled != active;
                entity.Enabled = active;
                if (changed) world.Switched(entity, active);        // OnEnable / OnDisable
            }
            else if (active) world.Put(one, SceneView.Records.All[one]);
            physics?.Switch(one, active);
            if (SceneView.Records.All[one].Components.ContainsKey(Animators.Name)) animators?.Update(one);
        }
        cameras?.Find();
    }

    /// <summary>Код игры попросил копии префабов.</summary>
    private void Appear(IReadOnlyList<SpawnOrder> orders)
    {
        for (int i = 0; i < orders.Count; i++)
        {
            var order = orders[i];
            if (Spawner.Get(order) is not { } copy) continue;
            if (copy.Simple) ShowSimple(copy, order);
            else ShowComplex(copy, order);
            if (order.Velocity != default && world!.Find(order.Id) is { IsNull: false } root && root.HasComponent<Velocity>())
                root.GetComponent<Velocity>().Linear = order.Velocity;
        }
    }

    private void ShowSimple(SpawnCopy copy, in SpawnOrder order)
    {
        for (int i = 0; i < copy.Ids.Length; i++) SceneView.Wake(copy.Ids[i], copy.Records[i]);
        for (int i = 0; i < copy.Ids.Length; i++)
        {
            SceneView.Join(copy.Ids[i]);
            if (SceneView.Records.IsActive(copy.Ids[i])) world!.Put(copy.Ids[i], copy.Records[i]);
        }
        Turn(order);
        for (int i = 0; i < copy.Ids.Length; i++)
        {
            if (copy.Character[i]) ScenePhysics.MeasureCharacter(world!, SceneView, copy.Ids[i]);
            physics?.Appear(copy.Ids[i], copy.Records[i]);
            if (copy.Records[i].Components.ContainsKey(Animators.Name)) animators?.Update(copy.Ids[i]);
        }
    }

    private void ShowComplex(SpawnCopy copy, in SpawnOrder order)
    {
        SceneView.Apply(copy.Json);
        foreach (var id in copy.Ids)
            if (SceneView.Records.IsActive(id)) world!.Put(id, SceneView.Records.All[id]);
        Turn(order);
        SceneChanged(copy.Ids);
    }

    private void Turn(in SpawnOrder order)
    {
        if (world!.Find(order.Id) is not { IsNull: false } root) return;
        ref var place = ref root.GetComponent<Transform>();
        place.Position = order.Position;
        if (order.Rotation is { } turn) place.Rotation = turn;
    }

    protected override bool FollowsEditor => scenes is not { LeftEditorScene: true };

    /// <summary>Сменилась сцена.</summary>
    private void SceneReplaced(IReadOnlyCollection<string> ids)
    {
        foreach (var id in ids) ScenePhysics.MeasureCharacter(world!, SceneView, id);
        nav?.Changed();
        physics?.UpdateAll(ids);
        foreach (var id in ids) animators?.Update(id);
        cameras?.Find();
        clock.Restart();            // долгая загрузка — не повод миру прыгнуть вперёд
    }
}
