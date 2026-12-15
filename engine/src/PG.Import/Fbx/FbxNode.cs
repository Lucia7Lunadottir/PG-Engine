namespace PG.Import.Fbx;

/// <summary>
/// Узел файла FBX: имя, значения (числа, строки, массивы) и дети. Весь файл — дерево таких узлов:
/// Objects → Geometry, Model, Material, Texture, Deformer…; Connections — кто к кому прицеплен.
/// </summary>
public sealed class FbxNode(string name, IReadOnlyList<object> values, IReadOnlyList<FbxNode> children)
{
    public string Name { get; } = name;

    /// <summary>Значения: short, bool, int, float, double, long, string, byte[] (сырые данные) или массивы чисел.</summary>
    public IReadOnlyList<object> Values { get; } = values;

    public IReadOnlyList<FbxNode> Children { get; } = children;

    /// <summary>Первый ребёнок с таким именем; null — нет.</summary>
    public FbxNode? Child(string name) => Children.FirstOrDefault(c => c.Name == name);

    public IEnumerable<FbxNode> All(string name) => Children.Where(c => c.Name == name);

    /// <summary>Значение номер n как длинное целое (FBX хранит номера объектов в long).</summary>
    public long Long(int n = 0) => Values.Count > n ? Convert.ToInt64(Values[n], System.Globalization.CultureInfo.InvariantCulture) : 0;

    public double Double(int n = 0) => Values.Count > n ? Convert.ToDouble(Values[n], System.Globalization.CultureInfo.InvariantCulture) : 0;

    public string Text(int n = 0) => Values.Count > n && Values[n] is string s ? s : "";

    /// <summary>Массив чисел значения n как double[] (координаты, нормали, UV, веса).</summary>
    public double[] Doubles(int n = 0) => Values.Count > n ? Values[n] switch
    {
        double[] d => d,
        float[] f => [.. f.Select(v => (double)v)],
        int[] i => [.. i.Select(v => (double)v)],
        long[] l => [.. l.Select(v => (double)v)],
        _ => [],
    } : [];

    /// <summary>Массив целых значения n (индексы вершин).</summary>
    public int[] Ints(int n = 0) => Values.Count > n ? Values[n] switch
    {
        int[] i => i,
        long[] l => [.. l.Select(v => (int)v)],
        _ => [],
    } : [];

    public override string ToString() => $"{Name} ({Values.Count} values, {Children.Count} children)";
}
