using System.Numerics;

namespace PG.Core.Animation;

/// <summary>Как смешивать клипы: по одному параметру, по двум числам или по направлению и скорости.</summary>
public enum TreeKind { Line, Cartesian, Directional }

/// <summary>Доли клипов в Blend Tree. Сумма долей — единица.</summary>
public static class BlendTree
{
    private const float AngleWeight = 2;        // насколько направление важнее скорости

    /// <summary>Между двумя соседними порогами — плавно. Клипы идут по возрастанию порога.</summary>
    public static float Line(IReadOnlyList<MotionChild> all, int i, float v)
    {
        int high = 0;
        while (high < all.Count && all[high].Threshold < v) high++;
        if (high == 0) return i == 0 ? 1 : 0;
        if (high == all.Count) return i == all.Count - 1 ? 1 : 0;
        float span = all[high].Threshold - all[high - 1].Threshold, t = span > 1e-6f ? (v - all[high - 1].Threshold) / span : 1;
        return i == high ? t : i == high - 1 ? 1 - t : 0;
    }

    /// <summary>Доля клипа i, когда параметры показывают на точку at.</summary>
    public static float Plane(IReadOnlyList<MotionChild> all, int i, Vector2 at, bool directional)
    {
        float own = 0, sum = 0;
        int nearest = 0;
        for (int n = 0; n < all.Count; n++)
        {
            float influence = Influence(all, n, at, directional);
            if (n == i) own = influence;
            sum += influence;
            if (Vector2.DistanceSquared(all[n].Place, at) < Vector2.DistanceSquared(all[nearest].Place, at))
                nearest = n;
        }
        return sum > 1e-5f ? own / sum : i == nearest ? 1 : 0;
    }

    /// <summary>Gradient Band: у своей точки — единица, у любой чужой — ноль.</summary>
    private static float Influence(IReadOnlyList<MotionChild> all, int i, Vector2 at, bool directional)
    {
        float result = 1;
        for (int j = 0; j < all.Count && result > 0; j++)
        {
            if (j == i || all[j].Place == all[i].Place) continue;
            float mean = (all[i].Place.Length() + all[j].Place.Length()) / 2;
            var way = directional ? Polar(all[i].Place, all[j].Place, mean) : all[j].Place - all[i].Place;
            var mine = directional ? Polar(all[i].Place, at, mean) : at - all[i].Place;
            // у клипа в центре направления нет: сравнивается только скорость
            if (directional && (all[i].Place == Vector2.Zero || all[j].Place == Vector2.Zero))
                (way.Y, mine.Y) = (0, 0);
            float size = way.LengthSquared();
            if (size > 1e-9f) result = Math.Min(result, 1 - Vector2.Dot(mine, way) / size);
        }
        return Math.Max(0, result);
    }

    private static Vector2 Polar(Vector2 from, Vector2 to, float mean)
    {
        float angle = from == Vector2.Zero || to == Vector2.Zero ? 0 : MathF.Atan2(from.X * to.Y - from.Y * to.X, Vector2.Dot(from, to));
        return new Vector2((to.Length() - from.Length()) / Math.Max(mean, 1e-6f), angle * AngleWeight);
    }
}
