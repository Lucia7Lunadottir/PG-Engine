using System.Collections.Concurrent;
using System.Numerics;

namespace PG.Core.Meshes;

/// <summary>Меш, собранный кодом игры: вершины, нормали, координаты картинки и треугольники (по три номера вершин).</summary>
public sealed record RuntimeMesh(Vector3[] Positions, Vector3[] Normals, Vector2[] Uvs, int[] Indices, Vector3 Min, Vector3 Max);

/// <summary>
/// Меши, которые сделал код игры (MeshData в PG.Game), — общее место для рисования и физики. У каждого объекта один свой меш;
/// новый меш того же объекта получает новый ключ («runtime:id#3»), поэтому рисование видит перемену, как любую правку поля.
/// Ключ лежит в поле Mesh компонента MeshRenderer — там же, где имя готовой формы («Cube»).
/// </summary>
public static class RuntimeMeshes
{
    public const string Prefix = "runtime:";

    private static readonly ConcurrentDictionary<string, RuntimeMesh> meshes = new();
    private static readonly ConcurrentDictionary<string, (string Key, int Version)> owners = new();

    public static bool Is(string name) => name.StartsWith(Prefix, StringComparison.Ordinal);

    /// <summary>Положить меш объекта owner; прежний меш этого объекта забывается. Возвращает ключ для поля Mesh.</summary>
    public static string Put(string owner, RuntimeMesh mesh)
    {
        var now = owners.AddOrUpdate(owner, _ => ($"{Prefix}{owner}#1", 1), (_, old) =>
        {
            meshes.TryRemove(old.Key, out RuntimeMesh? _);
            return ($"{Prefix}{owner}#{old.Version + 1}", old.Version + 1);
        });
        meshes[now.Key] = mesh;
        return now.Key;
    }

    public static RuntimeMesh? Get(string key) => meshes.GetValueOrDefault(key);

    /// <summary>Меш с таким ключом ещё нужен (объект не получил новый).</summary>
    public static bool Has(string key) => meshes.ContainsKey(key);

    /// <summary>Игра остановилась: меши прошлого запуска не нужны.</summary>
    public static void Clear()
    {
        meshes.Clear();
        owners.Clear();
    }
}
