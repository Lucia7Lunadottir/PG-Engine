using System.Numerics;
using PG.Core.Animation;
using SharpGLTF.Schema2;

namespace PG.Rendering.Assets;

/// <summary>Собирает скелет модели glTF. Деталь без костей становится «костью» сама: так движутся двери и колёса.</summary>
public sealed class RigReader
{
    private readonly List<RigNode> nodes = [];
    private readonly Dictionary<int, int> indexOf = [];
    private readonly List<RigBone> bones = [];
    private readonly Dictionary<(int Skin, int Node), int> boneOf = [];

    private RigReader(Scene scene)
    {
        var joints = scene.LogicalParent.LogicalSkins.SelectMany(s => Enumerable.Range(0, s.JointsCount).Select(i => s.GetJoint(i).Joint.LogicalIndex)).ToHashSet();
        foreach (var node in SharpGLTF.Schema2.Node.Flatten(scene).OrderBy(Depth))
        {
            var t = node.LocalTransform.GetDecomposed();
            indexOf[node.LogicalIndex] = nodes.Count;
            int parent = node.VisualParent is { } p ? indexOf[p.LogicalIndex] : -1;
            nodes.Add(new RigNode(node.Name ?? "", parent, t.Translation, t.Rotation, t.Scale, joints.Contains(node.LogicalIndex)));
        }
    }

    /// <summary>У неподвижной модели каждая деталь — своя «кость»: так деревья и камни тоже рисуются пачкой.</summary>
    public static RigReader For(Scene scene) => new(scene);

    /// <summary>Есть ли в файле кости или анимации.</summary>
    public static bool Moves(Scene scene) => scene.LogicalParent.LogicalSkins.Count + scene.LogicalParent.LogicalAnimations.Count > 0;

    /// <summary>Номера костей, на которые ссылаются вершины этой детали.</summary>
    public int[] BonesOf(SharpGLTF.Schema2.Node owner)
    {
        if (owner.Skin is not { } skin) return [Bone(-1, owner.LogicalIndex, Matrix4x4.Identity)];
        return Enumerable.Range(0, skin.JointsCount).Select(i => skin.GetJoint(i)).Select(j => Bone(skin.LogicalIndex, j.Joint.LogicalIndex, j.InverseBindMatrix)).ToArray();
    }

    public Rig Build(Matrix4x4 adjust) => new(nodes, bones, adjust);

    private int Bone(int skin, int node, Matrix4x4 bind)
    {
        if (boneOf.TryGetValue((skin, node), out int known)) return known;
        bones.Add(new RigBone(indexOf.TryGetValue(node, out int index) ? index : 0, bind));
        return boneOf[(skin, node)] = bones.Count - 1;
    }

    private static int Depth(SharpGLTF.Schema2.Node node)
    {
        int depth = 0;
        for (var p = node.VisualParent; p is not null; p = p.VisualParent) depth++;
        return depth;
    }
}
