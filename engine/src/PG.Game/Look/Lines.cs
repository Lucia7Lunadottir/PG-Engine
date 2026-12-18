using System.Numerics;
using PG.Core.Meshes;

namespace PG;

/// <summary>
/// Точки для компонента LineRenderer объекта, как LineRenderer.SetPositions в Unity.
/// <code>
/// Lines.Set(self, [transform.Position, hit.Point]);     // луч до того, во что попали
/// Lines.Set(self, path);                                // путь пони: массив или Span точек
/// Lines.Clear(self);                                    // спрятать
/// </code>
/// Звать можно каждый кадр и из любой системы: список точек переиспользуется, мусора нет.
/// В «Свойствах» у LineRenderer решают, мировые это точки (UseWorldSpace) или от самого объекта.
/// </summary>
public static class Lines
{
    public static void Set(ObjectLink who, ReadOnlySpan<Vector3> points)
    {
        if (who.Id is not { Length: > 0 } id) return;
        RuntimeLines.Of(id).Write(points);
    }

    public static void Set(ObjectLink who, Vector3[] points) => Set(who, (ReadOnlySpan<Vector3>)points);

    public static void Clear(ObjectLink who) => Set(who, ReadOnlySpan<Vector3>.Empty);
}
