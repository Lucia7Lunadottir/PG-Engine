using System.Numerics;
using Friflo.Engine.ECS;

namespace PG;

/// <summary>Ссылка на объект сцены. В «Свойствах» — поле, куда объект перетаскивают. Параметр метода — «я сам».</summary>
public readonly struct ObjectLink
{
    private readonly string? id;
    private readonly Entity direct;
    private readonly int life;          // которая по счёту жизнь копии префаба; 0 — неважно

    public ObjectLink(string id) => this.id = id;

    internal ObjectLink(string id, int life) => (this.id, this.life) = (id, life);

    public ObjectLink(Entity entity) => direct = entity;

    internal Entity Entity => !direct.IsNull ? direct : World.Current is { } world && id is { Length: > 0 } && (life == 0 || world.Copies.LifeOf(id) == life) && world.Find(id) is { IsNull: false } found ? found : default;

    /// <summary>
    /// Первый объект с таким именем; нет — пустая ссылка (<c>Exists</c> — false).
    /// Ищет по всем объектам, поэтому лучше найти один раз и запомнить в поле, а не искать каждый кадр.
    /// </summary>
    public static ObjectLink Find(string name) => FindAll(name) is [var first, ..] ? first : default;

    /// <summary>Все объекты с таким именем.</summary>
    public static IReadOnlyList<ObjectLink> FindAll(string name) => World.Current?.Named(name) ?? [];

    /// <summary>На ком висит; пусто — объект в корне сцены.</summary>
    public ObjectLink Parent => World.Current?.ParentOf(Entity) is { IsNull: false } parent ? new ObjectLink(parent) : default;

    /// <summary>Объект выбран и ещё жив.</summary>
    public bool Exists => !Entity.IsNull;

    /// <summary>Имя в списке объектов.</summary>
    public string Name => World.Current?.NameOf(Entity) ?? "";

    /// <summary>Слой: <c>if (link.Layer == Layers.Enemy)</c>.</summary>
    public Layer Layer => new(World.Current?.LayerOf(Entity) ?? PG.Layer.Usual);

    /// <summary>Есть ли метка: <c>link.HasTag(Tags.Player)</c>.</summary>
    public bool HasTag(Tag tag) => World.Current?.TagsOf(Entity).Contains(tag.Name) == true;

    /// <summary>Где он; ноль, если его нет.</summary>
    public Vector3 Position => Has<Transform>() ? Entity.GetComponent<Transform>().Position : Vector3.Zero;

    public bool Has<T>() where T : struct, IComponent => Entity is { IsNull: false } e && e.HasComponent<T>();

    /// <summary>Компонент объекта: <c>Target.Get&lt;Health&gt;().Value</c>. Сначала проверь Has или Exists.</summary>
    public T Get<T>() where T : struct, IComponent => Has<T>() ? Entity.GetComponent<T>() : default;

    /// <summary>Записать компонент обратно: <c>var h = link.Get&lt;Health&gt;(); h.Value -= 1; link.Set(h);</c>. Нет такого — ничего не делает.</summary>
    public void Set<T>(T value) where T : struct, IComponent
    {
        if (Has<T>()) Entity.GetComponent<T>() = value;
    }

    /// <summary>Добавить компонент, как AddComponent в Unity: <c>door.Add&lt;Health&gt;()</c>. Поля — как у нового
    /// (из объявления); value — уже готовый. Сработает в конце кадра. Уже есть — ничего не делает.</summary>
    public void Add<T>(T? value = null) where T : struct, IComponent
    {
        var entity = Entity;
        World.Current?.Later(() =>
        {
            if (entity.IsNull || entity.HasComponent<T>()) return;
            entity.AddComponent(value ?? new T());
            World.Current?.ComponentAdded(entity, typeof(T));
        });
    }

    /// <summary>Убрать компонент, как Destroy(GetComponent&lt;T&gt;()) в Unity. Сработает в конце кадра.</summary>
    public void Remove<T>() where T : struct, IComponent
    {
        var entity = Entity;
        World.Current?.Later(() =>
        {
            if (!entity.IsNull && entity.HasComponent<T>()) entity.RemoveComponent<T>();
        });
    }

    /// <summary>Есть ли у объекта компонент с этим интерфейсом: <c>door.Implements("IInteractable")</c>.</summary>
    public bool Implements(string face) =>
        Entity is { IsNull: false } e && World.Current?.Interfaces.GetValueOrDefault(face) is { } list && list.Exists(c => c.Has(e));

    /// <summary>
    /// Позвать метод интерфейса у всех компонентов объекта, которые его реализуют: <c>target.Send("IInteractable", "Interact")</c>.
    /// Кто не реализует — ничего не случится (как интерфейс-сообщение в Blueprint). Сработает в конце кадра, как события.
    /// value — одно значение для метода: число, галочка, строка или объект.
    /// </summary>
    public void Send(string face, string method, object? value = null)
    {
        if (Entity is not { IsNull: false } e || World.Current is not { } world || world.Interfaces.GetValueOrDefault(face) is not { } list)
            return;
        var argument = Argument(value);
        foreach (var (component, has) in list)
            if (has(e)) world.Call(new EventCall(this, $"{component}.{method}", argument));
    }

    /// <summary>
    /// Сразу позвать открытый метод компонента этого объекта: <c>door.CallComponent("Door", "Open")</c>, с одним значением —
    /// <c>door.CallComponent("Door", "Hurt", 5f)</c>. Параметр метода <c>ObjectLink self</c> получает этот объект — как в событиях.
    /// </summary>
    public void CallComponent(string component, string method, object? value = null)
    {
        if (Entity is { IsNull: false } e && World.Current is { } world)
            world.CallNow(e, $"{component}.{method}", Argument(value));
    }

    private static EventArgument Argument(object? value) => new(value switch
    {
        null => default,
        ObjectLink link => System.Text.Json.JsonSerializer.SerializeToElement(link.Id),
        IAssetLink asset => System.Text.Json.JsonSerializer.SerializeToElement(asset.Path),
        _ => System.Text.Json.JsonSerializer.SerializeToElement(value),
    });

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(int, string), byte> waiting = new();

    /// <summary>
    /// Позвать открытый метод объекта через seconds секунд игрового времени: <c>self.CallLater("Door.Close", 2)</c>
    /// ("Компонент.Метод", как в событиях). Пока ждёт, повторный такой же вызов не ставит второй — как Delay в
    /// Blueprint: из Update его можно звать каждый кадр. Так устроен узел Delay «Логики».
    /// </summary>
    public void CallLater(string method, float seconds)
    {
        if (!Exists || !waiting.TryAdd((Entity.Id, method), 0)) return;
        if (StartCoroutine(Later(this, method, seconds)) is null)
            waiting.TryRemove((Entity.Id, method), out _);
    }

    private static System.Collections.IEnumerator Later(ObjectLink self, string method, float seconds)
    {
        try
        {
            yield return new WaitForSeconds(seconds);
            World.Current?.Call(new EventCall(self, method, default));
        }
        finally
        {
            waiting.TryRemove((self.Entity.Id, method), out _);
        }
    }

    internal string Id => id is { Length: > 0 } ? id : World.Current?.IdOf(Entity) ?? "";

    /// <summary>Тот же самый объект: <c>if (Pointer.Object.Is(self))</c>. Пустые ссылки ни с чем не совпадают.</summary>
    public bool Is(ObjectLink other) => Entity is { IsNull: false } mine && other.Entity is { IsNull: false } theirs && mine.Id == theirs.Id;

    /// <summary>SpriteRenderer объекта: <c>self.SpriteRenderer.SortingOrder = 10;</c>.</summary>
    public SpriteRendererLink SpriteRenderer => SpriteRendererLink.Of(this);

    /// <summary>Включить или выключить объект вместе с детьми: <c>panel.SetActive(true)</c>. Сработает в конце кадра.</summary>
    public void SetActive(bool on)
    {
        if (Id is { Length: > 0 } target) World.Current?.AskActive(target, on);
    }

    /// <summary>Включён ли: сам и все его родители. После SetActive — сразу новое, хоть сам объект переключится в конце кадра.</summary>
    public bool Active => World.Current?.Asked(Id) ?? Entity is { IsNull: false, Enabled: true };

    /// <summary>Не убирать при смене сцены: герой, музыка.</summary>
    public void DontDestroyOnLoad() => World.Current?.Keep(Entity);

    /// <summary>Убрать объект из игры вместе с детьми. Исчезнет в конце кадра; сцена в редакторе не меняется.</summary>
    public void Destroy() => World.Current?.Destroy(Entity);

    /// <summary>Корутина: метод с yield return. Идёт, пока объект жив и включён.</summary>
    public Coroutine? StartCoroutine(System.Collections.IEnumerator routine) => Exists && World.Current is { } world ? world.Coroutines.Start(Entity, routine) : null;

    public void StopCoroutine(Coroutine? coroutine)
    {
        if (coroutine is not null) World.Current?.Coroutines.Stop(coroutine);
    }

    public void StopAllCoroutines() => World.Current?.Coroutines.Stop(Entity);

    /// <summary>Рендерер объекта: <c>self.MeshRenderer.Material.Color = new Vector3(1, 0, 0);</c></summary>
    public MeshRendererLink MeshRenderer => MeshRendererLink.Of(this);

    /// <summary>Свет объекта: <c>self.Light.Intensity = 3;</c></summary>
    public LightLink Light => LightLink.Of(this);

    /// <summary>Интерфейс объекта, как UIDocument: <c>link.UIDocument.rootVisualElement.Q&lt;Button&gt;("play")</c>.</summary>
    public UIDocument UIDocument => new(this);

    /// <summary>Timeline объекта (компонент Director): <c>self.Director.Play();</c></summary>
    public DirectorLink Director => DirectorLink.Of(this);
}
