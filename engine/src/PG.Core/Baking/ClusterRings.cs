using System.Numerics;

namespace PG.Core.Baking;

/// <summary>
/// Кольца вокруг камеры (её 22.12: «кластеры не делятся на дальних и близких»): вблизи кластеры мелкие, в каждом следующем
/// кольце — в <see cref="Grow"/> раз крупнее. Дальше свет читают редкие точки дальних слоёв, мелкие кластеры там ничего не дают,
/// а таблица и её пересборка растут с их числом. Кольцо — коробка вокруг Eye с полуразмером Reaches[k]; снаружи последней —
/// ещё одно, самое крупное.
/// </summary>
public sealed class ClusterRings
{
    /// <summary>Во столько раз кластеры каждого кольца крупнее, чем у предыдущего: так же редеют слои точек (Cascades).</summary>
    public const int Grow = 3;

    /// <summary>Сторон у кластера; номер кольца хранится в ключе клетки вместе со стороной: сторона + Faces × кольцо.</summary>
    public const int Faces = 6;

    private readonly Vector3[] reaches;

    public ClusterRings(Vector3 eye, float size, params Vector3[] reaches)
    {
        Eye = eye;
        Size = size;
        this.reaches = reaches;
    }

    /// <summary>Одно кольцо на всё: кластеры везде одного размера (комната, небольшой уровень).</summary>
    public static ClusterRings Single(float size) => new(Vector3.Zero, size);

    /// <summary>
    /// Кольца по слоям точек: ближнее накрывает два ближних слоя, следующие — по слою, снаружи — ещё крупнее. Размер кластера
    /// так совпадает с шагом слоя. travel — запас каждого кольца на путь камеры, пока таблицу не построили заново.
    /// Слой один (комната, небольшой уровень) — кластеры везде одного размера.
    /// </summary>
    public static ClusterRings Around(Cascade[] plan, Vector3 eye, float size, Vector3 travel)
    {
        if (plan.Length < 2) return Single(size);
        var reaches = new Vector3[plan.Length - 1];
        reaches[0] = Vector3.Max(Reach(plan[0], eye), Reach(plan[1], eye)) + travel;
        for (int layer = 2; layer < plan.Length; layer++)
            reaches[layer - 1] = Reach(plan[layer], eye) + travel;
        return new ClusterRings(eye, size, reaches);
    }

    /// <summary>Как далеко от глаза слой тянется по каждой оси.</summary>
    private static Vector3 Reach(Cascade layer, Vector3 eye)
    {
        var low = Vector3.Abs(layer.Start - eye);
        var high = Vector3.Abs(layer.Start + layer.Size - eye);
        return Vector3.Max(low, high);
    }

    public Vector3 Eye { get; }

    /// <summary>Сторона кластера в ближнем кольце.</summary>
    public float Size { get; }

    public IReadOnlyList<Vector3> Reaches => reaches;

    /// <summary>Сторона кластера в кольце ring.</summary>
    public float SizeOf(int ring) => Size * MathF.Pow(Grow, ring);

    /// <summary>Кольцо, в котором лежит точка.</summary>
    public int Of(Vector3 at)
    {
        var away = Vector3.Abs(at - Eye);
        for (int ring = 0; ring < reaches.Length; ring++)
            if (away.X <= reaches[ring].X && away.Y <= reaches[ring].Y && away.Z <= reaches[ring].Z)
                return ring;
        return reaches.Length;
    }

    /// <summary>Самое мелкое кольцо, которого касается коробка: треугольник дробится по нему.</summary>
    public int Of(Vector3 low, Vector3 high) => Of(Vector3.Clamp(Eye, low, high));

    /// <summary>Ключ клетки: вдоль поверхности — размер кластера кольца, поперёк — Slab; в последнем числе сторона и кольцо.</summary>
    public (int, int, int, int) Key(Vector3 at, int side, int ring, float size)
    {
        int axis = side / 2;
        int Cell(float value, int along) => (int)MathF.Floor(value / (along == axis ? Builder.Slab : size));
        return (Cell(at.X, 0), Cell(at.Y, 1), Cell(at.Z, 2), side + Faces * ring);
    }

    /// <summary>Ось стороны по последнему числу ключа.</summary>
    public static int Axis(int sideAndRing) => sideAndRing % Faces / 2;

    /// <summary>Для отпечатка таблицы на диске: всё, от чего зависят кластеры.</summary>
    public float[] Numbers() => [Eye.X, Eye.Y, Eye.Z, Size, .. reaches.SelectMany(r => new[] { r.X, r.Y, r.Z })];

    internal void Write(BinaryWriter w)
    {
        foreach (float number in Numbers().Take(4)) w.Write(number);
        ClusterCache.Put(w, reaches);
    }

    internal static ClusterRings Read(BinaryReader r)
    {
        var eye = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
        float size = r.ReadSingle();
        return new ClusterRings(eye, size, ClusterCache.Take<Vector3>(r));
    }
}
