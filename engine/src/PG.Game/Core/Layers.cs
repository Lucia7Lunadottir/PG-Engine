namespace PG;

/// <summary>Слой объекта: кто с кем сталкивается и кого видит луч. Список — «Правка → Слои и теги», в коде — Layers.Enemy.</summary>
public readonly record struct Layer(string Name)
{
    public const string Usual = "Default";

    /// <summary>Все слои, кроме этих: <c>Physics.Raycast(from, way, out var hit, 10, Layer.AllExcept(Layers.Player))</c>.</summary>
    public static Layer[] AllExcept(params ReadOnlySpan<Layer> layers)
    {
        var skip = layers.ToArray();
        return (World.Current?.Layers.Names ?? [Usual]).Select(n => new Layer(n)).Where(l => !skip.Contains(l)).ToArray();
    }

    public override string ToString() => Name;
}

/// <summary>Метка объекта; у объекта их может быть сколько угодно. Список — там же, где слои, в коде — Tags.Player.</summary>
public readonly record struct Tag(string Name)
{
    /// <summary>Первый объект с этой меткой. Нет такого — Exists будет false.</summary>
    public ObjectLink Find() => FindAll().FirstOrDefault();

    public IReadOnlyList<ObjectLink> FindAll() => World.Current?.Tagged(Name) ?? [];

    public override string ToString() => Name;
}

/// <summary>Слои проекта: имена и кто с кем не сталкивается. Биты, нужные физике, остаются здесь.</summary>
public sealed class LayerSet
{
    private const int Most = 63;        // последний бит — для слоёв, которых нет в списке

    private readonly Dictionary<string, int> numbers = [];
    private readonly Dictionary<string, ulong> collides = [];

    public LayerSet(IEnumerable<string> names, IEnumerable<(string A, string B)> ignored)
    {
        foreach (var name in names.Prepend(Layer.Usual))
            if (numbers.Count < Most) numbers.TryAdd(name, numbers.Count);
        foreach (var name in numbers.Keys) collides[name] = ulong.MaxValue;
        foreach (var (a, b) in ignored)
        {
            if (!numbers.ContainsKey(a) || !numbers.ContainsKey(b)) continue;
            collides[a] &= ~Bit(b);
            collides[b] &= ~Bit(a);
        }
    }

    public IReadOnlyCollection<string> Names => numbers.Keys;

    public ulong Bit(string name) => 1UL << numbers.GetValueOrDefault(name, Most);

    /// <summary>С кем сталкивается этот слой.</summary>
    public ulong Mask(string name) => collides.GetValueOrDefault(name, ulong.MaxValue);

    public ulong Any(ReadOnlySpan<Layer> layers)
    {
        ulong bits = 0;
        foreach (var layer in layers) bits |= Bit(layer.Name);
        return bits;
    }
}
