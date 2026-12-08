namespace PG;

/// <summary>
/// Тысячи копий модели одним списком, без объектов сцены: лес, камни, стая. Список лежит в памяти видеокарты; она сама не рисует тех,
/// кто за кадром или за стеной, и сама берёт модели попроще вдали. Пока список не меняется, процессор не тратит ничего.
/// <code>
/// var trees = new MeshInstances("Models/Tree.glb");
/// trees.Set(places);
/// </code>
/// </summary>
public sealed class MeshInstances : IDisposable
{
    private readonly object gate = new();
    private MeshInstance[] items = [];
    private int count;

    /// <summary>material — чем покрасить; пусто — как в самой модели.</summary>
    public MeshInstances(string model, string material = "", bool shadows = true)
    {
        (Model, Material, Shadows) = (model, material, shadows);
        World.Current?.Show(this);
    }

    public string Model { get; }
    public string Material { get; }
    public bool Shadows { get; }
    public int Count => count;

    /// <summary>Больше не рисуется.</summary>
    public bool Gone { get; private set; }

    /// <summary>Меняется вместе со списком.</summary>
    public int Version { get; private set; }

    /// <summary>Заменить весь список. Звать можно из любого потока.</summary>
    public void Set(ReadOnlySpan<MeshInstance> all)
    {
        lock (gate)
        {
            if (items.Length < all.Length) items = new MeshInstance[Math.Max(all.Length, items.Length * 2)];
            all.CopyTo(items);
            count = all.Length;
            Version++;
        }
    }

    /// <summary>Движок забирает список.</summary>
    public void Read(Action<MeshInstance[], int> use)
    {
        lock (gate) use(items, count);
    }

    public void Dispose() => Gone = true;
}
