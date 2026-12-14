using System.Numerics;
using Friflo.Engine.ECS;
using PG.Core.Animation;

namespace PG.EditorHost;

/// <summary>
/// Клип двигает объект и его детей: место, поворот и размер из дорожек Position, Rotation, Scale. У ребёнка они свои,
/// как в его Transform (её 10.12: «анимация не готова» — в клипе родителя двигать детей, как в Unity и Blender).
/// </summary>
public static class ClipMotion
{
    /// <summary>frame — кадр клипа, можно дробный: между кадрами плавно.</summary>
    public static void Place(ClipTrack track, ref Transform t, float frame)
    {
        int count = track.Positions?.Length ?? track.Rotations?.Length ?? track.Scales?.Length ?? 0;
        if (count == 0) return;
        frame = Math.Clamp(frame, 0, count - 1);
        int low = (int)frame, high = Math.Min(low + 1, count - 1);
        float k = frame - low;
        if (track.Positions is { } p) t.Position = Vector3.Lerp(p[low], p[high], k);
        if (track.Rotations is { } r) t.Rotation = Quaternion.Slerp(r[low], r[high], k);
        if (track.Scales is { } s) t.Scale = Vector3.Lerp(s[low], s[high], k);
    }

    /// <summary>Дети из клипа: путь → их номер в сцене (childOf) → объект мира (find). moved — кого сдвинули (вернуть после просмотра).</summary>
    public static void Children(Clip clip, string id, float frame, Func<string, string, string?> childOf, Func<string, Entity?> find, ICollection<string>? moved = null)
    {
        foreach (var (path, track) in clip.Children)
        {
            if (childOf(id, path) is not { } child || find(child) is not { IsNull: false } entity || !entity.HasComponent<Transform>())
                continue;
            Place(track, ref entity.GetComponent<Transform>(), frame);
            moved?.Add(child);
        }
    }
}
