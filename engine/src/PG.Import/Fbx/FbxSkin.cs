using System.Numerics;

namespace PG.Import.Fbx;

/// <summary>
/// Скин сетки FBX: Deformer «Skin» прицеплен к Geometry, к нему — Deformer «Cluster» на каждую кость. В кластере:
/// Indexes и Weights — какие точки сетки и насколько двигает кость; сама кость — Model, прицепленная к кластеру.
/// TransformLink — где была кость при привязке: туда, как Blender, ставится кость (FbxToGlb.BindPose). Transform (где сетка)
/// не берём: в её файлах он у каждой кости свой — экспортёр пишет туда уже относительную матрицу (сверено 16.12).
/// </summary>
public sealed class FbxSkin
{
    /// <summary>Кости по порядку (номера моделей FBX).</summary>
    public List<long> Bones { get; } = [];

    /// <summary>Где была каждая кость при привязке (TransformLink кластера).</summary>
    public List<Matrix4x4> Links { get; } = [];

    /// <summary>Какие кости двигают точку сетки: номер кости в <see cref="Bones"/> и вес.</summary>
    public Dictionary<int, List<(int Joint, float Weight)>> Influences { get; } = [];

    /// <summary>Скин сетки; null — сетка без скина.</summary>
    public static FbxSkin? Of(FbxScene scene, FbxNode geometry)
    {
        var skin = scene.Below(geometry.Long(0), "Deformer").Select(d => d.Node).FirstOrDefault(d => d.Text(2) == "Skin");
        if (skin is null) return null;
        var result = new FbxSkin();
        foreach (var (cluster, _) in scene.Below(skin.Long(0), "Deformer"))
        {
            if (cluster.Text(2) != "Cluster") continue;
            var bone = scene.Below(cluster.Long(0), "Model").Select(m => m.Node).FirstOrDefault();
            if (bone is null) continue;
            int joint = result.Bones.IndexOf(bone.Long(0));
            if (joint < 0)
            {
                joint = result.Bones.Count;
                result.Bones.Add(bone.Long(0));
                result.Links.Add(Matrix(cluster.Child("TransformLink")));
            }
            var indexes = cluster.Child("Indexes")?.Ints() ?? [];
            var weights = cluster.Child("Weights")?.Doubles() ?? [];
            for (int i = 0; i < Math.Min(indexes.Length, weights.Length); i++)
                (result.Influences.TryGetValue(indexes[i], out var list) ? list : result.Influences[indexes[i]] = []).Add((joint, (float)weights[i]));
        }
        return result.Bones.Count > 0 ? result : null;
    }

    /// <summary>Матрица FBX (16 чисел, сдвиг в 13–15-м) как Matrix4x4; нет — единичная.</summary>
    public static Matrix4x4 Matrix(FbxNode? node)
    {
        var m = node?.Doubles() ?? [];
        if (m.Length < 16) return Matrix4x4.Identity;
        return new Matrix4x4((float)m[0], (float)m[1], (float)m[2], (float)m[3], (float)m[4], (float)m[5], (float)m[6], (float)m[7],
                             (float)m[8], (float)m[9], (float)m[10], (float)m[11], (float)m[12], (float)m[13], (float)m[14], (float)m[15]);
    }
}
