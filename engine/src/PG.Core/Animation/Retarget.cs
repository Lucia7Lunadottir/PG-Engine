using System.Numerics;

namespace PG.Core.Animation;

/// <summary>
/// Перенос клипа со скелета source на скелет target по карте цепочек (<see cref="RigMap"/>).
/// Каждая сопоставленная кость поворачивается в мире так же, как её пара отошла от своей исходной позы; бёдра ещё и
/// двигаются — с поправкой на рост. Поэтому исходные позы скелетов должны быть похожи (обе в T-позе или обе стоят на четырёх).
/// </summary>
public static class Retarget
{
    /// <summary>Узел скелета target → его повороты по кадрам; у бёдер ещё и места.</summary>
    public static List<(int Node, Quaternion[] Rotations, Vector3[]? Positions)> Bind(Rig source, Rig target, Clip clip)
    {
        var pairs = target.Map.PairsFrom(source.Map);
        if (pairs.Count == 0) return [];
        var (from, to) = (source.Nodes, target.Nodes);
        int frames = clip.Frames;
        var sourceRest = Worlds(from, source.RestPose());
        var targetRest = Worlds(to, target.RestPose());
        int hips = target.Map.Of.TryGetValue("Spine", out var spine) ? spine[0] : -1;
        int theirHips = hips >= 0 ? pairs[hips] : -1;
        float grow = hips >= 0 && MathF.Abs(sourceRest[theirHips].Translation.Y) > 1e-3f ? targetRest[hips].Translation.Y / sourceRest[theirHips].Translation.Y : 1;

        var result = pairs.Keys.Order().ToDictionary(n => n, _ => new Quaternion[frames]);
        var places = hips >= 0 ? new Vector3[frames] : null;
        var targetLocals = target.RestPose();
        for (int f = 0; f < frames; f++)
        {
            var moved = Worlds(from, source.PoseOf(clip, f));
            var turns = new Quaternion[to.Count];               // поворот каждой кости target в мире в этом кадре
            var worlds = new Matrix4x4[to.Count];
            for (int i = 0; i < to.Count; i++)
            {
                var parentTurn = to[i].Parent < 0 ? Quaternion.Identity : turns[to[i].Parent];
                var local = targetLocals[i];
                if (pairs.TryGetValue(i, out int s))
                {
                    // как пара отошла от исходной позы — в мире; так же отходит и эта кость
                    var delta = Quaternion.Concatenate(Quaternion.Inverse(Turn(sourceRest[s])), Turn(moved[s]));
                    var wanted = Quaternion.Concatenate(Turn(targetRest[i]), delta);
                    local.Rotation = Quaternion.Normalize(Quaternion.Concatenate(wanted, Quaternion.Inverse(parentTurn)));
                    result[i][f] = local.Rotation;
                }
                turns[i] = Quaternion.Normalize(Quaternion.Concatenate(local.Rotation, parentTurn));
                worlds[i] = Matrix4x4.CreateScale(local.Scale) * Matrix4x4.CreateFromQuaternion(local.Rotation) * Matrix4x4.CreateTranslation(local.Position)
                          * (to[i].Parent < 0 ? Matrix4x4.Identity : worlds[to[i].Parent]);
                if (i != hips || places is null) continue;
                var place = targetRest[hips].Translation + (moved[theirHips].Translation - sourceRest[theirHips].Translation) * grow;
                var parent = to[i].Parent < 0 ? Matrix4x4.Identity : worlds[to[i].Parent];
                places[f] = Matrix4x4.Invert(parent, out var back) ? Vector3.Transform(place, back) : local.Position;
                worlds[i] = Matrix4x4.CreateScale(local.Scale) * Matrix4x4.CreateFromQuaternion(local.Rotation) * Matrix4x4.CreateTranslation(places[f]) * parent;
            }
        }
        return [.. result.Select(p => (p.Key, p.Value, p.Key == hips ? places : null))];
    }

    private static Quaternion Turn(Matrix4x4 world)
    {
        Matrix4x4.Decompose(world, out _, out var turn, out _);
        return turn;
    }

    /// <summary>Мир каждого узла без поправки модели (масштаб, поворот при загрузке): так два разных файла сравнимы.</summary>
    private static Matrix4x4[] Worlds(IReadOnlyList<RigNode> nodes, (Vector3 Position, Quaternion Rotation, Vector3 Scale)[] locals)
    {
        var world = new Matrix4x4[nodes.Count];
        for (int i = 0; i < nodes.Count; i++)
            world[i] = Matrix4x4.CreateScale(locals[i].Scale) * Matrix4x4.CreateFromQuaternion(Quaternion.Normalize(locals[i].Rotation))
                     * Matrix4x4.CreateTranslation(locals[i].Position) * (nodes[i].Parent < 0 ? Matrix4x4.Identity : world[nodes[i].Parent]);
        return world;
    }
}
