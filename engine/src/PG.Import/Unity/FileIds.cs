using System.Text;
using System.Text.Json;

namespace PG.Import.Unity;

/// <summary>
/// Номера частей модели FBX, как их считает Unity (её деревья WWT 10.12: материалы листвы и ствола префаб назначает
/// по этим номерам, а таблицы «номер → имя» в .meta нет — Unity вычисляет их сама).
/// Номер = XXH64 (зерно 0) строки «Type:&lt;тип&gt;-&gt;&lt;путь&gt;0», прочитанный как знаковое 64-битное. Путь — от «//RootNode/root»:
/// у объекта — имена узлов через «/», у компонента — ещё и его тип: «//RootNode/root/Ветки_LOD0/MeshRenderer».
/// Если в файле один верхний узел, он и есть «root». Проверено на её Pine_Tree_2.fbx. Источник правила — разбор
/// awaken3d.dev («Computing Unity's fileIDs»). Python-предшественник: core/unity/unity_fileids.py.
/// </summary>
public static class FileIds
{
    private static readonly string[] Renderers = ["MeshRenderer", "SkinnedMeshRenderer"];

    /// <summary>Номер объекта Unity: kind — тип («GameObject», «MeshRenderer»), path — путь от «//RootNode/root».</summary>
    public static long FileId(string kind, string path) => unchecked((long)System.IO.Hashing.XxHash64.HashToUInt64(Encoding.UTF8.GetBytes($"Type:{kind}->{path}0")));

    /// <summary>{номер рисовальщика Unity: имя узла} для частей модели .glb (переведённой из того же FBX).</summary>
    public static Dictionary<long, string> RenderersOf(string glb)
    {
        var raw = File.ReadAllBytes(glb);
        int size = BitConverter.ToInt32(raw, 12);
        using var gltf = JsonDocument.Parse(raw.AsMemory(20, size));
        var root = gltf.RootElement;
        var nodes = root.TryGetProperty("nodes", out var n) ? n.EnumerateArray().ToList() : [];
        string Name(int i) => nodes[i].TryGetProperty("name", out var v) ? v.GetString() ?? "" : "";
        IEnumerable<int> Children(int i) => nodes[i].TryGetProperty("children", out var c) ? c.EnumerateArray().Select(x => x.GetInt32()) : [];
        List<int> tops;
        if (root.TryGetProperty("scenes", out var scenes) && scenes.GetArrayLength() > 0)
        {
            int which = root.TryGetProperty("scene", out var s) ? s.GetInt32() : 0;
            tops = scenes[which].TryGetProperty("nodes", out var t) ? [.. t.EnumerateArray().Select(x => x.GetInt32())] : [];
        }
        else tops = [.. Enumerable.Range(0, nodes.Count)];
        var result = new Dictionary<long, string>();
        void Walk(int index, string path)
        {
            var here = $"{path}/{Name(index)}";
            foreach (var kind in Renderers) result[FileId(kind, $"{here}/{kind}")] = Name(index);
            foreach (var child in Children(index)) Walk(child, here);
        }
        // один верхний узел сливается с корнем модели — его дети лежат прямо под «root»
        foreach (var top in tops.Count == 1 ? Children(tops[0]) : tops) Walk(top, "//RootNode/root");
        return result;
    }
}
