using System.Numerics;

namespace PG.Import.Fbx;

/// <summary>Треугольники одной сетки под одним материалом: вершины уже раздельные (у угла свои нормаль и UV).</summary>
public sealed class MeshPart(int material)
{
    public int Material { get; } = material;
    public List<Vector3> Positions { get; } = [];
    public List<Vector3> Normals { get; } = [];
    public List<Vector2> Uvs { get; } = [];
    public List<int> Indices { get; } = [];

    /// <summary>Какие кости двигают вершину (до четырёх) и насколько — у сетки со скином; иначе пусто.</summary>
    public List<(Vector4 Joints, Vector4 Weights)> Skin { get; } = [];

    private readonly Dictionary<(int, Vector3, Vector3, Vector2), int> known = [];

    /// <summary>Вершина; одинаковые (точка сетки, место, нормаль, UV) — одна. weights — у сетки со скином.</summary>
    public int Add(int vertex, Vector3 position, Vector3 normal, Vector2 uv, (Vector4, Vector4)? weights = null)
    {
        if (known.TryGetValue((vertex, position, normal, uv), out var at)) return at;
        Positions.Add(position);
        Normals.Add(normal);
        Uvs.Add(uv);
        if (weights is { } w) Skin.Add(w);
        return known[(vertex, position, normal, uv)] = Positions.Count - 1;
    }
}

/// <summary>
/// Сетка FBX (Geometry) → треугольники по материалам. Многоугольник в FBX кончается отрицательным номером вершины (~номер).
/// Нормали, UV и материалы лежат слоями (LayerElement…): привязаны к углу многоугольника (ByPolygonVertex), к вершине
/// (ByVertice), к многоугольнику (ByPolygon) или одни на всех (AllSame); бывают прямо (Direct) или через номера (IndexToDirect).
/// </summary>
public static class FbxMesh
{
    /// <summary>influences — кости вершины (номер кости в скине, вес) по номеру точки сетки; null — сетка без скина.</summary>
    public static List<MeshPart> Parts(FbxNode geometry, Dictionary<int, List<(int Joint, float Weight)>>? influences = null)
    {
        var points = geometry.Child("Vertices")?.Doubles() ?? [];
        var corners = geometry.Child("PolygonVertexIndex")?.Ints() ?? [];
        var normals = Layer(geometry.Child("LayerElementNormal"), "Normals", "NormalsIndex", 3);
        var uvs = Layer(geometry.Child("LayerElementUV"), "UV", "UVIndex", 2);
        var materialLayer = geometry.Child("LayerElementMaterial");
        var materials = materialLayer?.Child("Materials")?.Ints() ?? [];
        bool oneMaterial = materialLayer is null || materialLayer.Child("MappingInformationType")?.Text() == "AllSame";
        var parts = new Dictionary<int, MeshPart>();
        var polygon = new List<int>();
        int polygonNumber = 0;
        for (int corner = 0; corner < corners.Length; corner++)
        {
            int index = corners[corner];
            bool last = index < 0;
            polygon.Add(corner);
            if (!last) continue;
            int material = oneMaterial || materials.Length == 0 ? (materials.Length > 0 ? materials[0] : 0) : materials[Math.Min(polygonNumber, materials.Length - 1)];
            if (!parts.TryGetValue(material, out var part)) parts[material] = part = new MeshPart(material);
            var made = polygon.Select(c =>
            {
                int vertex = corners[c] < 0 ? ~corners[c] : corners[c];
                var position = new Vector3((float)points[vertex * 3], (float)points[vertex * 3 + 1], (float)points[vertex * 3 + 2]);
                var n = normals.At(c, vertex, polygonNumber);
                var uv = uvs.At(c, vertex, polygonNumber);
                var weights = influences is null ? ((Vector4, Vector4)?)null : Strongest(influences.GetValueOrDefault(vertex));
                return part.Add(vertex, position, new Vector3((float)n[0], (float)n[1], (float)n[2]), new Vector2((float)uv[0], 1 - (float)uv[1]), weights);   // у glTF V сверху вниз
            }).ToList();
            for (int k = 1; k + 1 < made.Count; k++) part.Indices.AddRange([made[0], made[k], made[k + 1]]);          // веером
            polygon.Clear();
            polygonNumber++;
        }
        return [.. parts.Values.OrderBy(p => p.Material)];
    }

    /// <summary>Четыре самые сильные кости вершины, веса в сумме 1 (так требует glTF). Без костей — первая кость целиком.</summary>
    private static (Vector4, Vector4) Strongest(List<(int Joint, float Weight)>? all)
    {
        var top = (all ?? []).Where(i => i.Weight > 0).OrderByDescending(i => i.Weight).Take(4).ToList();
        if (top.Count == 0) return (Vector4.Zero, new Vector4(1, 0, 0, 0));
        float sum = top.Sum(i => i.Weight);
        while (top.Count < 4) top.Add((0, 0));
        return (new Vector4(top[0].Joint, top[1].Joint, top[2].Joint, top[3].Joint), new Vector4(top[0].Weight, top[1].Weight, top[2].Weight, top[3].Weight) / sum);
    }

    /// <summary>Слой: значения по 3 (нормали) или по 2 (UV) и как их найти для угла.</summary>
    private sealed record LayerData(double[] Values, int[]? Index, string Mapping, int Size)
    {
        public double[] At(int corner, int vertex, int polygon)
        {
            if (Values.Length < Size) return new double[Size];
            int at = Mapping switch
            {
                "ByVertice" or "ByVertex" or "ByControlPoint" => vertex,
                "ByPolygon" => polygon,
                "AllSame" => 0,
                _ => corner,
            };
            if (Index is not null) at = at < Index.Length ? Index[at] : 0;
            return at >= 0 && (at + 1) * Size <= Values.Length ? Values[(at * Size)..((at + 1) * Size)] : new double[Size];
        }
    }

    private static LayerData Layer(FbxNode? layer, string values, string index, int size)
    {
        if (layer is null) return new([], null, "AllSame", size);
        var mapping = layer.Child("MappingInformationType")?.Text() ?? "ByPolygonVertex";
        bool indexed = layer.Child("ReferenceInformationType")?.Text() is "IndexToDirect" or "Index";
        return new(layer.Child(values)?.Doubles() ?? [], indexed ? layer.Child(index)?.Ints() : null, mapping, size);
    }
}
